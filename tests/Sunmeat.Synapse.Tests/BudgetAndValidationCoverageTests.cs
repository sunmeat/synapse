using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class BudgetAndValidationCoverageTests
{
    [Fact]
    public async Task BuilderValidations_CoverRemainingGuards()
    {
        using var fake = new ScriptedChatClient().Respond("ok");
        var descriptor = new ModelDescriptor("primary", "fixture", "model", ModelDestination.Local, TestSupport.Full);
        var builder = Synapse.Create();
        Assert.Throws<ArgumentNullException>(() => builder.UseChatClient(null!, fake));
        Assert.Throws<ArgumentNullException>(() => builder.UseChatClient(descriptor, null!));
        Assert.Throws<ArgumentException>(() => builder.UseChatClient(descriptor with { Alias = " " }, fake));
        Assert.Throws<ArgumentException>(() => builder.UseChatClient(descriptor with { Provider = "" }, fake));
        Assert.Throws<ArgumentException>(() => builder.UseChatClient(descriptor with { ModelId = " " }, fake));
        Assert.Throws<ArgumentException>(() => builder.UseChatClient(descriptor with { ContextWindowTokens = 0 }, fake));
        Assert.Throws<ArgumentException>(() => builder.UseChatClient(descriptor with { MaxOutputTokens = 0 }, fake));
        var withEmbeddingFlag = descriptor with { Capabilities = TestSupport.Full | ModelCapabilities.Embeddings };
        Assert.Throws<ArgumentException>(() => builder.UseChatClient(withEmbeddingFlag, fake));
        Assert.Throws<ArgumentException>(() => builder.UseChatClient(descriptor, fake, embeddings: new Sunmeat.Synapse.Testing.ScriptedEmbeddingGenerator()));
        builder.UseChatClient(descriptor, fake);
        Assert.Throws<ArgumentException>(() => builder.UseChatClient(descriptor, fake));
        Assert.Throws<ArgumentException>(() => builder.Default(" "));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithConcurrency(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithConcurrency(1025));
        Assert.Throws<ArgumentNullException>(() => builder.Budget(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithBudget(-1m));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithCache(0, TimeSpan.FromMinutes(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithCache(1025, TimeSpan.FromMinutes(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithCache(1, TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithCache(1, TimeSpan.FromDays(2)));
        Assert.Throws<ArgumentNullException>(() => builder.Routing(null!));
        Assert.Throws<ArgumentNullException>(() => builder.Fallback(null!));
        Assert.Throws<ArgumentNullException>(() => builder.Retry(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Retry(r => r.BaseDelay(TimeSpan.FromSeconds(-1))));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Retry(r => r.BaseDelay(TimeSpan.FromSeconds(11))));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Retry(r => r.MaxDelay(TimeSpan.FromSeconds(-1))));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Retry(r => r.MaxDelay(TimeSpan.FromSeconds(31))));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Retry(r => r.Jitter(-0.1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Retry(r => r.Jitter(1.1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Retry(r => r.Jitter(double.NaN)));
        Assert.Throws<InvalidOperationException>(() => builder.Retry(r => r.BaseDelay(TimeSpan.FromSeconds(2)).MaxDelay(TimeSpan.FromSeconds(1))));
        Assert.Throws<ArgumentNullException>(() => builder.WithTimeProvider(null!));
        await using var built = builder.Build();
    }

    [Fact]
    public async Task BuilderBuild_FailuresAndBuilderMutationAfterBuild()
    {
        Assert.Throws<InvalidOperationException>(() => Synapse.Create().Build());
        using var fake = new ScriptedChatClient().Respond("ok");
        Assert.Throws<InvalidOperationException>(() => Synapse.Create().AddModel("a", fake).AddModel("b", fake).Build());
        var builder = Synapse.Create().AddModel("a", fake).Default("a");
        await using var built = builder.Build();
        Assert.Throws<InvalidOperationException>(() => builder.Default("a"));
        Assert.Throws<InvalidOperationException>(() => builder.Build());
    }

    [Fact]
    public async Task BuilderBuild_ValidatesRoutingFallbackAndRateLimitReferences()
    {
        using var fake = new ScriptedChatClient().Respond("ok");
        Assert.Throws<InvalidOperationException>(() => Synapse.Create().AddModel("a", fake).Default("a")
            .Routing(r => r.Prefer("missing")).Build());
        Assert.Throws<InvalidOperationException>(() => Synapse.Create().AddModel("a", fake).Default("a")
            .Fallback(f => f.Allow("missing")).Build());
        Assert.Throws<InvalidOperationException>(() => Synapse.Create().AddModel("a", fake).Default("a")
            .RateLimit(r => r.Provider("missing", p => p.MaxConcurrent(1))).Build());
        Assert.Throws<InvalidOperationException>(() => Synapse.Create().AddModel("a", fake).Default("a")
            .RateLimit(r => r.Model("missing", p => p.MaxConcurrent(1))).Build());
        await using var built = Synapse.Create().AddModel("a", fake).Default("a").Build();
    }

    [Fact]
    public void TokenPriceAndRequestValidation_CoverBoundaryBranches()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TokenPrice(-1m, 0m));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TokenPrice(0m, -1m));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TokenPrice(0m, 0m, -1m));
        Assert.Throws<ArgumentException>(() => new TokenPrice(0m, 0m, currency: "usd"));
        Assert.Throws<ArgumentException>(() => new TokenPrice(0m, 0m, currency: "US"));
        Assert.Throws<ArgumentException>(() => new TokenPrice(0m, 0m, source: new Uri("http://example.test")));
        Assert.Throws<ArgumentException>(() => new TokenPrice(0m, 0m, source: new Uri("/relative", UriKind.Relative)));
        var price = new TokenPrice(0m, 0m, 0m, "USD", new Uri("https://example.test/pricing"), new DateOnly(2026, 1, 1));
        Assert.Equal("USD", price.Currency);

        var invalidOptions = new SynapseRequestOptions[]
        {
            new() { Timeout = TimeSpan.Zero }, new() { AttemptTimeout = TimeSpan.Zero },
            new() { TransientRetries = -1 }, new() { TransientRetries = 3 },
            new() { CostReservation = 0m }, new() { CostReservation = -1m },
            new() { MaxToolRounds = 0 }, new() { MaxToolRounds = 9 },
            new() { MaxToolCalls = 0 }, new() { MaxToolCalls = 33 },
            new() { MaxToolResultBytes = 0 }, new() { MaxToolResultBytes = 1024 * 1024 + 1 },
            new() { StructuredOutput = new StructuredOutputOptions { Mode = (StructuredOutputMode)999 } },
            new() { StructuredOutput = new StructuredOutputOptions { RepairAttempts = -1 } },
            new() { StructuredOutput = new StructuredOutputOptions { RepairAttempts = 3 } },
            new() { StructuredOutput = new StructuredOutputOptions { SchemaName = new string('x', 65) } },
            new() { StructuredOutput = new StructuredOutputOptions { SchemaDescription = new string('x', 1025) } },
            new() { CacheMode = CacheMode.Use, CachePartition = " " },
            new() { CacheMode = CacheMode.Use, CachePartition = new string('x', 257) },
            new() { RateLimitPartition = " " }, new() { RateLimitPartition = new string('x', 129) }
        };
        foreach (var options in invalidOptions)
        {
            Assert.ThrowsAny<ArgumentException>(() => RequestValidation.Validate(options));
        }
    }

    [Fact]
    public void BudgetBuilder_AndLedger_ValidationAndReservationLifecycle()
    {
        Assert.NotNull(new BudgetBuilder().Build());
        var builder = new BudgetBuilder();
        Assert.Equal("USD", builder.Currency("USD").Build().Currency);
        Assert.Throws<ArgumentException>(() => builder.Currency(" "));
        Assert.Throws<NotSupportedException>(() => builder.Currency("EUR"));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.MaxPerRequest(-1m));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.MaxPerDay(-1m));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.MaxPerMonth(-1m));
        var policy = new BudgetPolicy { MaxPerRequest = 1m, MaxPerDay = 2m, MaxPerMonth = 3m, RejectUnknownCost = true };
        Assert.Throws<NotSupportedException>(() => new BudgetLedger(policy with { Currency = "EUR" }, new ManualTimeProvider(DateTimeOffset.UtcNow)));
        var ledger = new BudgetLedger(policy, new ManualTimeProvider(new DateTimeOffset(2026, 12, 15, 1, 0, 0, TimeSpan.Zero)));
        Assert.Equal(policy, ledger.Policy);
        Assert.Throws<SynapseException>(() => ledger.Reserve(0m, 1m));
        Assert.Throws<SynapseException>(() => ledger.Reserve(2m, 3m));
        Assert.Throws<SynapseException>(() => ledger.Reserve(1m, 0m));
        var first = ledger.Reserve(0.5m, 1m);
        Assert.Throws<SynapseException>(() => ledger.Reserve(0.4m, 0.1m));
        Assert.Throws<InvalidOperationException>(() => ledger.Reset("busy"));
        first.Complete(0.25m);
        first.Complete(0.25m);
        first.Release();
        Assert.Equal(0.25m, first.ChargedAmount);
        Assert.Equal(0.25m, ledger.Snapshot().SpentToday);
        Assert.Equal(0m, ledger.Snapshot().ReservedToday);
        ledger.Reset("clear");
        var second = ledger.Reserve(0.5m, 1m);
        second.Release();
        Assert.Equal(0m, second.ChargedAmount);
        second.Release();
        var third = ledger.Reserve(0.5m, 1m);
        third.Dispose();
        Assert.True(third.ChargedConservatively);
        var fourth = ledger.Reserve(0.5m, 1m);
        fourth.Complete(-1m);
        Assert.True(fourth.ChargedConservatively);
        var tracker = new SynapseUsageTracker(null);
        Assert.False(tracker.GetSnapshot().Configured);
        Assert.False(tracker.Reset("none").Configured);
        Assert.Throws<ArgumentException>(() => tracker.Reset(" "));
    }

    [Fact]
    public void BudgetLedger_RejectsDailyMonthlyAndRollsOver()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 15, 23, 59, 0, TimeSpan.Zero));
        var ledger = new BudgetLedger(new BudgetPolicy { MaxPerDay = 1m, MaxPerMonth = 2m }, clock);
        var first = ledger.Reserve(0.6m, 1m);
        first.Complete(0.6m);
        Assert.Throws<SynapseException>(() => ledger.Reserve(0.5m, 1m));
        clock.Advance(TimeSpan.FromMinutes(2));
        var next = ledger.Reserve(0.5m, 1m);
        next.Complete(0.5m);
        clock.Advance(TimeSpan.FromDays(20));
        var month = ledger.Reserve(0.5m, 1m);
        month.Complete(0.5m);
        Assert.Equal(0.5m, ledger.Snapshot().SpentThisMonth);
    }

    [Fact]
    public async Task ResponseCache_ExpiryEvictionReplacementAndHit()
    {
        using var fake = new ScriptedChatClient().Respond("one").Respond("two");
        await using var ai = TestSupport.Single("primary", fake).WithCache(1, TimeSpan.FromMinutes(1)).Build();
        var cache = new ExactResponseCache(1, TimeSpan.FromMinutes(1), TimeProvider.System);
        var response = await ai.GenerateAsync("hello");
        var key = "key";
        cache.Add(key, response);
        cache.Add(key, response);
        Assert.NotNull(cache.Get(key));
        var otherKey = "other";
        cache.Add(otherKey, response);
        Assert.Null(cache.Get(key));
        Assert.NotNull(cache.Get(otherKey));
        var fast = new ExactResponseCache(2, TimeSpan.FromMilliseconds(20), TimeProvider.System);
        fast.Add("expire", response);
        await Task.Delay(50);
        Assert.Null(fast.Get("expire"));
        Assert.Null(fast.Get("missing"));
    }

    [Fact]
    public void PromptTemplate_AndEmbeddingMath_RemainingValidation()
    {
        Assert.Throws<ArgumentNullException>(() => JsonSchemaValidator.Validate((string)null!, default));
        Assert.Throws<ArgumentException>(() => PromptTemplate.Parse("hello {{x}}", " "));
        Assert.Throws<ArgumentException>(() => PromptTemplate.Parse(new string('x', 300_000), "large"));
        var template = PromptTemplate.Parse("{{a}}", "simple");
        Assert.Throws<ArgumentException>(() => template.Render(new Dictionary<string, string>()));
        Assert.Throws<ArgumentException>(() => template.Render(new Dictionary<string, string> { ["a"] = "x", ["b"] = "y" }));
        Assert.Throws<ArgumentException>(() => PromptTemplate.Parse("hello {{unclosed", "bad"));
        Assert.Throws<ArgumentException>(() => PromptTemplate.Parse("{{}}", "bad"));
        Assert.Throws<ArgumentNullException>(() => template.Render(new Dictionary<string, string> { ["a"] = null! }));
        Assert.Throws<ArgumentException>(() => EmbeddingMath.CosineSimilarity(ReadOnlySpan<float>.Empty, ReadOnlySpan<float>.Empty));
        Assert.Throws<ArgumentException>(() => EmbeddingMath.CosineSimilarity(new float[] { 1f }, ReadOnlySpan<float>.Empty));
        Assert.Throws<ArgumentException>(() => EmbeddingMath.CosineSimilarity(new float[] { 1f }, new float[] { 1f, 0f }));
        Assert.Throws<ArgumentException>(() => EmbeddingMath.CosineSimilarity(new float[] { 0f, 0f }, new float[] { 1f, 0f }));
        Assert.Throws<ArgumentException>(() => EmbeddingMath.CosineSimilarity(new float[] { float.NaN }, new float[] { 1f }));
        var longTemplate = PromptTemplate.Parse("{{a}}", "output");
        Assert.Throws<ArgumentException>(() => longTemplate.Render(new Dictionary<string, string> { ["a"] = new string('x', 1_000_001) }));
    }
}
