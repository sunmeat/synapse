using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class StreamingCoverageTests
{
    [Fact]
    public async Task SuccessfulStream_DeliversDeltasUsageAndFinalStatus()
    {
        using var fake = new ScriptedChatClient().RespondStream(["hel", "lo"], inputTokens: 3, outputTokens: 2);
        await using var ai = Synapse.FromChatClient(fake);
        var updates = await Collect(ai.StreamAsync("prompt"));
        Assert.Equal("hello", string.Concat(updates.Select(update => update.TextDelta)));
        var final = Assert.Single(updates, update => update.IsFinal);
        Assert.Equal(SynapseStatus.Success, final.Status);
        Assert.Equal(3, final.Usage?.InputTokens);
        Assert.Equal(2, final.Usage?.OutputTokens);
        Assert.NotNull(final.TimeToFirstUpdate);
        Assert.All(updates, update => Assert.Equal("default", update.Alias));
    }

    [Fact]
    public async Task Stream_UsesFinishReasonsAndAccumulatesUsageWithoutFabricating()
    {
        using (var fake = ScriptedClient((_, _, _) => Updates(
                   new ChatResponseUpdate(ChatRole.Assistant, "part") { FinishReason = ChatFinishReason.Length })))
        {
            await using var ai = Synapse.FromChatClient(fake);
            var updates = await Collect(ai.StreamAsync("p"));
            Assert.Equal(SynapseStatus.Incomplete, updates[^1].Status);
            Assert.Equal(UsageSource.Unavailable, updates[^1].Usage?.Source);
        }

        using (var fake = ScriptedClient((_, _, _) => Updates(
                   new ChatResponseUpdate(ChatRole.Assistant, "part") { FinishReason = ChatFinishReason.ContentFilter })))
        {
            await using var ai = Synapse.FromChatClient(fake);
            var updates = await Collect(ai.StreamAsync("p"));
            Assert.Equal(SynapseStatus.Blocked, updates[^1].Status);
        }

        using (var fake = ScriptedClient((_, _, _) => Updates(
                   new ChatResponseUpdate(ChatRole.Assistant, "part"),
                   new ChatResponseUpdate(ChatRole.Assistant, [new UsageContent(new UsageDetails { InputTokenCount = 2, OutputTokenCount = 1 })]) { FinishReason = ChatFinishReason.Stop },
                   new ChatResponseUpdate(ChatRole.Assistant, [new UsageContent(new UsageDetails { InputTokenCount = 3, OutputTokenCount = 2 })]))))
        {
            await using var ai = Synapse.FromChatClient(fake);
            var updates = await Collect(ai.StreamAsync("p"));
            Assert.Equal(5, updates[^1].Usage?.InputTokens);
            Assert.Equal(3, updates[^1].Usage?.OutputTokens);
            Assert.Equal(SynapseStatus.Success, updates[^1].Status);
        }

        using (var fake = ScriptedClient((_, _, _) => Updates(
                   new ChatResponseUpdate(ChatRole.Assistant, [new UsageContent(new UsageDetails { InputTokenCount = 1 })]))))
        {
            await using var ai = Synapse.FromChatClient(fake);
            var updates = await Collect(ai.StreamAsync("p"));
            Assert.Equal(SynapseStatus.Incomplete, updates[^1].Status);
            Assert.Null(updates[^1].TimeToFirstUpdate);
            Assert.Equal(1, updates[^1].Usage?.InputTokens);
        }
    }

    [Fact]
    public async Task Stream_FaultsBeforeAndAfterVisibleOutputAreClassified()
    {
        using (var fake = new ScriptedChatClient().RespondStreamThenError(["visible"], new SynapseException(FailureKind.ProviderUnavailable, "down")))
        {
            await using var ai = Synapse.FromChatClient(fake);
            var error = await Assertions.ThrowsSynapseAsync(() => Collect(ai.StreamAsync("p")), FailureKind.PartialStream);
            Assert.Single(error.Attempts);
            Assert.True(error.Attempts[0].Retryable);
        }

        using (var fake = new ScriptedChatClient().RespondStreamThenError([], new SynapseException(FailureKind.Authentication, "bad")))
        {
            await using var ai = Synapse.FromChatClient(fake);
            var error = await Assertions.ThrowsSynapseAsync(() => Collect(ai.StreamAsync("p")), FailureKind.Authentication);
            Assert.Single(error.Attempts);
            Assert.False(error.Attempts[0].Retryable);
        }

        using (var fake = ScriptedClient((_, _, _) => ThrowAfterYield(new InvalidOperationException("mystery"))))
        {
            await using var ai = Synapse.FromChatClient(fake);
            var error = await Assertions.ThrowsSynapseAsync(() => Collect(ai.StreamAsync("p")), FailureKind.Unknown);
            Assert.False(error.Attempts[0].Retryable);
        }

        using (var fake = ScriptedClient((_, _, _) => ThrowAfterYield(new SynapseException(FailureKind.Cancelled, "cancelled"))))
        {
            await using var ai = Synapse.FromChatClient(fake);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Collect(ai.StreamAsync("p")));
        }
    }

    [Fact]
    public async Task Stream_HonorsCallerCancellationAndTimeouts()
    {
        using (var fake = ScriptedClient((_, _, token) => WaitForever(token)))
        {
            await using var ai = Synapse.FromChatClient(fake);
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Collect(ai.StreamAsync("p", cancellationToken: cts.Token)));
        }

        using (var fake = ScriptedClient((_, _, token) => WaitForever(token)))
        {
            await using var ai = Synapse.FromChatClient(fake);
            var error = await Assertions.ThrowsSynapseAsync(() => Collect(ai.StreamAsync("p",
                new SynapseRequestOptions { Timeout = TimeSpan.FromMilliseconds(40) })), FailureKind.Timeout);
            Assert.Single(error.Attempts);
        }
    }

    [Fact]
    public async Task Stream_RejectsToolsCacheAndNoEligibleRoute()
    {
        var tool = AIFunctionFactory.Create((string value) => value, "echo", "Echo");
        var fake = new ScriptedChatClient().RespondStream("unused").RespondStream("unused");
        await using var ai = Synapse.Create().AddModel("primary", fake, destination: ModelDestination.Remote).Default("primary")
            .WithCache(8, TimeSpan.FromMinutes(1)).Build();
        await Assertions.ThrowsSynapseAsync(() => Collect(ai.StreamAsync("p", new SynapseRequestOptions
        {
            ToolExecution = ToolExecutionMode.Auto,
            Tools = [tool],
            ApproveToolCall = (_, _) => ValueTask.FromResult(true)
        })), FailureKind.CapabilityUnsupported);
        await Assertions.ThrowsSynapseAsync(() => Collect(ai.StreamAsync("p", new SynapseRequestOptions { CacheMode = CacheMode.Use, CachePartition = "t" })),
            FailureKind.InvalidRequest);
        await Assertions.ThrowsSynapseAsync(() => Collect(ai.StreamAsync("p", new SynapseRequestOptions { DataPolicy = DataPolicy.LocalOnly })),
            FailureKind.DataPolicyDenied);
        Assert.Equal(0, fake.CallCount);
    }

    [Fact]
    public async Task RoutedChatClient_StreamingAndServiceDispatchAndDisposeAreNonOwning()
    {
        using var fake = new ScriptedChatClient().RespondStream("raw").Respond("unary").Respond("again");
        await using var ai = Synapse.FromChatClient(fake, ownsClient: true);
        var view = ai.AsChatClient(new SynapseRequestOptions { Model = "default" });
        var updates = new List<ChatResponseUpdate>();
        await foreach (var update in view.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "p")]))
        {
            updates.Add(update);
        }

        Assert.Equal("raw", string.Concat(updates.Select(update => update.Text)));
        Assert.True(view.GetService(typeof(IChatClient)) is not null);
        Assert.Null(view.GetService(typeof(IChatClient), "key"));
        Assert.Null(view.GetService(typeof(string)));
        Assert.Throws<ArgumentNullException>(() => view.GetService(null!));
        var response = await view.GetResponseAsync([new ChatMessage(ChatRole.User, "p")]);
        Assert.Equal("unary", response.Text);
        view.Dispose();
        Assert.False(fake.IsDisposed);
        Assert.Equal("again", await ai.AskAsync("again"));
    }

    private static ScriptedChatClient ScriptedClient(
        Func<IReadOnlyList<ChatMessage>, ChatOptions?, CancellationToken, IAsyncEnumerable<ChatResponseUpdate>> stream) =>
        new((_, _, _) => Task.FromException<ChatResponse>(new InvalidOperationException("Unary not scripted.")), stream);

    private static async IAsyncEnumerable<ChatResponseUpdate> Updates(params ChatResponseUpdate[] updates)
    {
        foreach (var update in updates)
        {
            await Task.Yield();
            yield return update;
        }
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> ThrowAfterYield(Exception exception)
    {
        await Task.Yield();
        if (exception is null)
        {
            yield break;
        }

        throw exception;
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> WaitForever([EnumeratorCancellation] CancellationToken token)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, token);
        yield break;
    }

    private static async Task<List<SynapseStreamUpdate>> Collect(IAsyncEnumerable<SynapseStreamUpdate> stream)
    {
        var result = new List<SynapseStreamUpdate>();
        await foreach (var update in stream)
        {
            result.Add(update);
        }

        return result;
    }
}
