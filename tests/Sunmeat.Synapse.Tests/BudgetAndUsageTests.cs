using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class BudgetAndUsageTests
{
    [Fact]
    public async Task Budget_PreflightDenialMakesNoProviderCall()
    {
        var fake = new ScriptedChatClient();
        var price = new TokenPrice(1m, 1m);
        await using var ai = Synapse.Create().AddModel("primary", fake, price: price, maxOutputTokens: 1000).Default("primary")
            .Budget(budget => budget.MaxPerRequest(0.0001m)).Build();

        await Assertions.ThrowsSynapseAsync(
            () => ai.GenerateAsync("Hello", chatOptions: new ChatOptions { MaxOutputTokens = 1000 }),
            FailureKind.BudgetExceeded);
        Assert.Equal(0, fake.CallCount);
        Assert.Equal(0m, ai.Usage.GetSnapshot().SpentToday);
        Assert.Equal(0m, ai.Usage.GetSnapshot().ReservedToday);
    }

    [Fact]
    public async Task Budget_ReconcilesReservationWithReportedUsage()
    {
        var fake = new ScriptedChatClient().Respond("ok", inputTokens: 1000, outputTokens: 100);
        await using var ai = Synapse.Create().AddModel("primary", fake, price: new TokenPrice(1m, 2m)).Default("primary")
            .Budget(budget => budget.MaxPerRequest(1m).MaxPerDay(1m)).Build();

        var result = await ai.GenerateAsync("Hello", chatOptions: new ChatOptions { MaxOutputTokens = 1000 });

        Assert.Equal(0.0012m, result.Cost.Amount);
        Assert.Equal(UsageSource.Reported, result.Usage.Source);
        Assert.Equal(1000, result.Usage.InputTokens);
        var snapshot = ai.Usage.GetSnapshot();
        Assert.Equal(0.0012m, snapshot.SpentToday);
        Assert.Equal(0m, snapshot.ReservedToday);
        Assert.Equal(0, snapshot.ActiveReservations);
    }

    [Fact]
    public async Task Budget_MissingUsageChargesConservativelyInsteadOfZero()
    {
        var fake = new ScriptedChatClient().Respond("ok");
        await using var ai = Synapse.Create().AddModel("primary", fake, price: new TokenPrice(0m, 1m)).Default("primary")
            .Budget(budget => budget.MaxPerRequest(1m)).Build();

        var result = await ai.GenerateAsync("Hello", chatOptions: new ChatOptions { MaxOutputTokens = 1000 });

        Assert.False(result.Cost.IsKnown);
        Assert.True(result.Cost.BillingUnknown);
        Assert.Contains(result.Warnings, warning => warning.Contains("charged the reservation", StringComparison.Ordinal));
        var snapshot = ai.Usage.GetSnapshot();
        Assert.Equal(0.001m, snapshot.SpentToday);
        Assert.Equal(0m, snapshot.ReservedToday);
        Assert.Equal(0, snapshot.ActiveReservations);
    }

    [Fact]
    public async Task Budget_RequiresBoundedOutputWhenOutputPriceIsPositive()
    {
        var fake = new ScriptedChatClient();
        await using var ai = Synapse.Create().AddModel("primary", fake, price: new TokenPrice(0m, 1m)).Default("primary")
            .Budget(budget => budget.MaxPerRequest(1m)).Build();

        var error = await Assertions.ThrowsSynapseAsync(() => ai.AskAsync("Hello"), FailureKind.BudgetExceeded);
        Assert.Contains("maximum output", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, fake.CallCount);
    }

    [Fact]
    public async Task Budget_ManualReservationCanBoundUnpricedLocalCosts()
    {
        var fake = new ScriptedChatClient().Respond("ok");
        await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary")
            .Budget(budget => budget.MaxPerRequest(1m).MaxPerDay(1m)).Build();

        var result = await ai.GenerateAsync("Hello", new SynapseRequestOptions { CostReservation = 0.25m });

        Assert.False(result.Cost.IsKnown);
        Assert.Equal(0.25m, ai.Usage.GetSnapshot().SpentToday);
        Assert.Equal(0m, ai.Usage.GetSnapshot().ReservedToday);
    }

    [Fact]
    public async Task Budget_SoftUnknownCostModeAllowsCallWithWarning()
    {
        var fake = new ScriptedChatClient().Respond("ok");
        await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary")
            .Budget(budget => budget.RejectUnknownCost(false).MaxPerDay(1m)).Build();

        var result = await ai.GenerateAsync("Hello");

        Assert.Equal("ok", result.Text);
        Assert.Contains(result.Warnings, warning => warning.Contains("no local budget reservation", StringComparison.Ordinal));
        Assert.False(result.Cost.IsKnown);
        Assert.Equal(0m, ai.Usage.GetSnapshot().SpentToday);
        Assert.True(ai.Usage.GetSnapshot().Configured);
    }

    [Fact]
    public async Task Budget_ConcurrentAdmissionNeverOverspends()
    {
        var fake = new ScriptedChatClient((_, _, _) => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok"))
        {
            FinishReason = ChatFinishReason.Stop,
            Usage = new UsageDetails { InputTokenCount = 0, OutputTokenCount = 1000 }
        }));
        await using var ai = Synapse.Create().AddModel("primary", fake, price: new TokenPrice(0m, 1m)).Default("primary")
            .WithConcurrency(16)
            .Budget(budget => budget.MaxPerDay(0.01m).MaxPerRequest(0.001m)).Build();

        var tasks = Enumerable.Range(0, 40)
            .Select(_ => Capture(() => ai.GenerateAsync("Hello", chatOptions: new ChatOptions { MaxOutputTokens = 1000 })))
            .ToArray();
        var outcomes = await Task.WhenAll(tasks);
        Assert.Equal(10, outcomes.Count(success => success));
        Assert.Equal(30, outcomes.Count(success => !success));
        var snapshot = ai.Usage.GetSnapshot();
        Assert.Equal(0.01m, snapshot.SpentToday);
        Assert.Equal(0m, snapshot.ReservedToday);
        Assert.Equal(0, snapshot.ActiveReservations);
        Assert.Equal(10, fake.CallCount);

        static async Task<bool> Capture(Func<Task<SynapseResponse>> action)
        {
            try
            {
                _ = await action();
                return true;
            }
            catch (SynapseException error) when (error.Kind == FailureKind.BudgetExceeded)
            {
                return false;
            }
        }
    }

    [Fact]
    public async Task Budget_RollsOverAtUtcMidnightWithInjectedClock()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 31, 23, 59, 50, TimeSpan.Zero));
        var fake = new ScriptedChatClient((_, _, _) => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok"))
        {
            FinishReason = ChatFinishReason.Stop,
            Usage = new UsageDetails { InputTokenCount = 0, OutputTokenCount = 1000 }
        }));
        await using var ai = Synapse.Create().AddModel("primary", fake, price: new TokenPrice(0m, 1m)).Default("primary")
            .WithTimeProvider(clock)
            .Budget(budget => budget.MaxPerDay(0.001m).MaxPerRequest(0.001m)).Build();

        _ = await ai.GenerateAsync("first", chatOptions: new ChatOptions { MaxOutputTokens = 1000 });
        await Assertions.ThrowsSynapseAsync(
            () => ai.GenerateAsync("second", chatOptions: new ChatOptions { MaxOutputTokens = 1000 }), FailureKind.BudgetExceeded);
        Assert.Equal(0.001m, ai.Usage.GetSnapshot().SpentToday);
        clock.Advance(TimeSpan.FromSeconds(11));
        _ = await ai.GenerateAsync("third", chatOptions: new ChatOptions { MaxOutputTokens = 1000 });
        Assert.Equal(0.001m, ai.Usage.GetSnapshot().SpentToday);
        Assert.Equal(2, fake.CallCount);
    }

    [Fact]
    public async Task Budget_ExplicitResetRequiresNoActiveReservations()
    {
        var fake = new ScriptedChatClient().Respond("ok");
        await using var ai = Synapse.Create().AddModel("primary", fake, price: new TokenPrice(1m, 1m)).Default("primary")
            .Budget(budget => budget.MaxPerDay(1m)).Build();
        _ = await ai.GenerateAsync("hello", chatOptions: new ChatOptions { MaxOutputTokens = 1000 });
        Assert.True(ai.Usage.GetSnapshot().SpentToday > 0);
        var reset = ai.Usage.Reset("test reconciliation");
        Assert.Equal(0m, reset.SpentToday);
        await Assert.ThrowsAsync<ArgumentException>(() => Task.FromResult(ai.Usage.Reset(" ")));
    }

    [Fact]
    public async Task Usage_NormalizesNullableCountsAndDoesNotTreatMissingAsZero()
    {
        var fake = new ScriptedChatClient()
            .Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, "one"))
            {
                Usage = new UsageDetails
                {
                    InputTokenCount = 10,
                    OutputTokenCount = 5,
                    TotalTokenCount = 15,
                    CachedInputTokenCount = 3,
                    ReasoningTokenCount = 2
                }
            })
            .Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, "two")) { Usage = new UsageDetails { InputTokenCount = -1, OutputTokenCount = 4 } })
            .Respond("three");
        await using var ai = TestSupport.Single("primary", fake).Build();

        var first = await ai.GenerateAsync("one");
        Assert.Equal(new(10, 5, 15, 3, 2, UsageSource.Reported), first.Usage);
        var second = await ai.GenerateAsync("two");
        Assert.Equal(new(null, 4, null, null, null, UsageSource.Reported), second.Usage);
        var third = await ai.GenerateAsync("three");
        Assert.Equal(SynapseUsage.Unavailable, third.Usage);
    }

    [Fact]
    public async Task Usage_CostDoesNotDoubleCountCachedOrReasoningTokens()
    {
        var usage = new UsageDetails
        {
            InputTokenCount = 1_000_000,
            OutputTokenCount = 1_000_000,
            TotalTokenCount = 2_000_000,
            CachedInputTokenCount = 200_000,
            ReasoningTokenCount = 100_000
        };
        var priced = new ScriptedChatClient().Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, "x")) { Usage = usage });
        await using var ai = TestSupport.Single("primary", priced, price: new TokenPrice(1m, 2m, cachedInput: 0.25m)).Build();
        var result = await ai.GenerateAsync("Hello");
        Assert.Equal(800_000 * 1m / 1_000_000m + 200_000 * 0.25m / 1_000_000m + 1_000_000 * 2m / 1_000_000m, result.Cost.Amount);

        var missingCachedPrice = new ScriptedChatClient().Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, "x")) { Usage = usage });
        await using var unknown = TestSupport.Single("primary", missingCachedPrice, price: new TokenPrice(1m, 2m)).Build();
        Assert.False((await unknown.GenerateAsync("Hello")).Cost.IsKnown);
    }

    [Fact]
    public async Task Budget_CurrencyIsUsdOnlyAndNeverImplicitlyConverted()
    {
        using var fake = new ScriptedChatClient();
        await using var ai = Synapse.Create().AddModel("primary", fake, price: new TokenPrice(1m, 1m, currency: "EUR")).Default("primary")
            .Budget(budget => budget.MaxPerDay(1m)).Build();
        await Assertions.ThrowsSynapseAsync(
            () => ai.GenerateAsync("Hello", chatOptions: new ChatOptions { MaxOutputTokens = 1000 }), FailureKind.BudgetExceeded);
        Assert.Throws<NotSupportedException>(() => Synapse.Create().Budget(budget => budget.Currency("EUR")));
        Assert.Throws<ArgumentException>(() => new TokenPrice(1m, 1m, currency: "US"));
    }
}
