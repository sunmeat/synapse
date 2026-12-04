using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class RoutingTests
{
    [Fact]
    public async Task ExplicitFallbackAndLocalPolicyDetermineRoute()
    {
        int remoteCalls = 0;
        using var failure = new ScriptedChatClient((_, _, _) =>
        {
            Interlocked.Increment(ref remoteCalls);
            throw new SynapseException(FailureKind.Unavailable, "Offline fixture.");
        });
        using var local = Fixed("local");
        using var ai = Synapse.Create().UseChatClient(Model("remote"), failure)
            .UseChatClient(Model("local", ModelDestination.Local), local).Default("remote").Build();
        var route = new SynapseRequestOptions { FallbackModels = ["local"] };
        var result = await ai.ChatAsync([new(ChatRole.User, "hello")], route);
        Assert.Equal("local", result.Model.Alias);
        Assert.Equal(FailureKind.Unavailable, result.Attempts[0].Failure);
        Assert.Equal(1, remoteCalls);

        Assert.False(ai.Explain(route with { LocalOnly = true })[0].Eligible);
        Assert.Equal("local", await ai.AskAsync("hello", route with { LocalOnly = true }));
        Assert.Equal(1, remoteCalls);
    }

    [Fact]
    public async Task ToolConversationDoesNotReplayEvenWhenFallbackIsAvailable()
    {
        int otherCalls = 0;
        using var first = new ScriptedChatClient((_, _, _) => throw new SynapseException(FailureKind.Unavailable, "Offline fixture."));
        using var second = new ScriptedChatClient((_, _, _) =>
        {
            Interlocked.Increment(ref otherCalls);
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "second")));
        });
        using var ai = Synapse.Create().UseChatClient(Model("one"), first).UseChatClient(Model("two"), second)
            .Default("one").Build();
        await Assert.ThrowsAsync<SynapseException>(() => ai.ChatAsync([new(ChatRole.User, "test")],
            new() { FallbackModels = ["two"], TransientRetries = 2 }, new ChatOptions { ConversationId = "stateful" }));
        Assert.Equal(0, otherCalls);
    }

    [Fact]
    public async Task BudgetAdmissionIsAtomicAndCancellationReleasesCapacity()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var proceed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var budget = new UsdBudget(1m);
        using var script = new ScriptedChatClient(async (_, _, token) =>
        {
            entered.TrySetResult();
            await proceed.Task.WaitAsync(token);
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok"))
            {
                Usage = new UsageDetails { InputTokenCount = 100_000, OutputTokenCount = 100_000 }
            };
        });
        using var ai = Synapse.Create().UseChatClient(Model("budget") with { Price = new(1m, 2m) }, script)
            .WithConcurrency(2).WithBudget(budget).Build();
        var options = new SynapseRequestOptions { CostReservation = 0.75m };
        var first = ai.ChatAsync([new(ChatRole.User, "first")], options);
        await entered.Task;
        var denied = await Assert.ThrowsAsync<SynapseException>(() => ai.AskAsync("denied", options));
        Assert.Equal(FailureKind.BudgetDenied, denied.Kind);
        Assert.Equal((0m, .75m), budget.Snapshot);
        proceed.SetResult();
        Assert.Equal(.3m, (await first).EstimatedCost);
        Assert.Equal((.3m, 0m), budget.Snapshot);
    }

    [Fact]
    public async Task BudgetChargesTheReservationWhenUsageIsUnknown()
    {
        var budget = new UsdBudget(1m);
        using var script = Fixed("answer");
        using var ai = Synapse.Create().UseChatClient(Model("budget"), script).WithBudget(budget).Build();
        var answer = await ai.ChatAsync([new(ChatRole.User, "test")], new() { CostReservation = 0.25m });
        Assert.Null(answer.EstimatedCost);
        Assert.Equal((.25m, 0m), budget.Snapshot);
    }

    [Fact]
    public async Task CancellationAndDisposalPreserveExplicitOwnership()
    {
        using var token = new CancellationTokenSource();
        token.Cancel();
        var tracked = new TrackingClient();
        await using (var ai = Synapse.Create().UseChatClient(Model("one"), tracked, ownsClient: true)
            .UseChatClient(Model("two"), tracked, ownsClient: true).Default("one").Build())
        {
            using var facade = ai.AsChatClient();
            Assert.Same(facade, facade.GetService(typeof(IChatClient)));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ai.AskAsync("test", cancellationToken: token.Token));
            Assert.Equal("ok", (await facade.GetResponseAsync([new(ChatRole.User, "test")])).Text);
            Assert.Equal(0, tracked.Disposals);
        }

        Assert.Equal(1, tracked.Disposals);
    }

    [Fact]
    public async Task DependencyInjectionAndJsonValidationWorkOffline()
    {
        using var script = Fixed("""{"ok":true}""");
        var services = new ServiceCollection().AddSynapse(builder => builder.UseChatClient(Model("json"), script));
        await using var provider = services.BuildServiceProvider();
        var ai = provider.GetRequiredService<SynapseClient>();
        Assert.True((await ai.AskJsonAsync("test", json => json.GetProperty("ok").GetBoolean())).GetProperty("ok").GetBoolean());
        var error = await Assert.ThrowsAsync<SynapseException>(() => ai.AskJsonAsync("test", _ => false));
        Assert.Equal(FailureKind.InvalidResponse, error.Kind);
    }

    [Fact]
    public async Task SessionsAreIsolatedAndBounded()
    {
        using var script = new ScriptedChatClient((messages, _, _) =>
            Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, messages.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)))));
        using var ai = Synapse.FromChatClient(script);
        var first = new ConversationSession(ai, 1);
        var second = new ConversationSession(ai, 1);
        Assert.Equal("1", await first.AskAsync("one"));
        Assert.Equal("3", await first.AskAsync("two"));
        Assert.Equal("3", await first.AskAsync("three"));
        Assert.Equal("1", await second.AskAsync("new"));
        await first.ClearAsync();
        Assert.Equal("1", await first.AskAsync("cleared"));
        Assert.Equal("Hello {{b}}", new PromptTemplate("greeting", "1", "Hello {{a}}").Render(new Dictionary<string, string> { ["a"] = "{{b}}" }));
    }

    private static ModelDescriptor Model(string alias, ModelDestination destination = ModelDestination.Remote) =>
        new(alias, "fixture", "local-test", destination, ModelCapabilities.Chat | ModelCapabilities.Streaming);

    private static ScriptedChatClient Fixed(string text) =>
        new((_, _, _) => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, text))));

    private sealed class TrackingClient : IChatClient
    {
        public int Disposals { get; private set; }

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok")));

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() => Disposals++;
    }
}
