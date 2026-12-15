using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.ConcurrencyTests;

public sealed class ConcurrencyTests
{
    [Fact]
    public async Task ConcurrencyLimit_BoundsParallelProviderCallsAndReleasesAllPermits()
    {
        var active = 0;
        var maxActive = 0;
        var fake = new ScriptedChatClient(async (_, _, token) =>
        {
            var current = Interlocked.Increment(ref active);
            int observed;
            do
            {
                observed = maxActive;
            }
            while (current > observed && Interlocked.CompareExchange(ref maxActive, current, observed) != observed);
            await Task.Delay(8, token);
            Interlocked.Decrement(ref active);
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok"));
        });
        await using var ai = Synapse.Create().UseChatClient(new ModelDescriptor("default", "fixture", "model",
            ModelDestination.Local, ModelCapabilities.Chat), fake).Default("default").WithConcurrency(4).Build();

        var results = await Task.WhenAll(Enumerable.Range(0, 60).Select(_ => ai.AskAsync("Hello")));

        Assert.Equal(60, results.Length);
        Assert.InRange(maxActive, 1, 4);
        Assert.Equal(0, active);
        Assert.Equal(60, fake.CallCount);
        Assert.Equal("ok", await ai.AskAsync("Hello"));
    }

    [Fact]
    public async Task WaitingCallerCancellation_DoesNotConsumeOrLeakPermit()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var fake = new ScriptedChatClient(async (_, _, _) =>
        {
            var call = Interlocked.Increment(ref calls);
            if (call == 1)
            {
                entered.TrySetResult();
                await release.Task;
            }

            return new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok"));
        });
        await using var ai = Synapse.Create().UseChatClient(new ModelDescriptor("default", "fixture", "model",
            ModelDestination.Local, ModelCapabilities.Chat), fake).Default("default").WithConcurrency(1).Build();

        var first = ai.AskAsync("first");
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        using var cancellation = new CancellationTokenSource();
        var waiting = ai.AskAsync("second", cancellationToken: cancellation.Token);
        await Task.Delay(25);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        release.SetResult();
        Assert.Equal("ok", await first);
        Assert.Equal("ok", await ai.AskAsync("third"));
        Assert.Equal(2, fake.CallCount);
    }

    [Fact]
    public async Task EarlyStreamBreak_ReleasesConcurrencyPermitAndAllowsNextCall()
    {
        var deltas = Enumerable.Range(0, 200).Select(index => "x" + index).ToArray();
        var fake = new ScriptedChatClient().RespondStream(deltas).Respond("next call");
        await using var ai = Synapse.Create().UseChatClient(new ModelDescriptor("default", "fixture", "model",
            ModelDestination.Local, ModelCapabilities.Chat | ModelCapabilities.Streaming), fake).Default("default")
            .WithConcurrency(1).Build();

        await using (var enumerator = ai.StreamAsync("stream").GetAsyncEnumerator())
        {
            Assert.True(await enumerator.MoveNextAsync());
            Assert.Equal("x0", enumerator.Current.TextDelta);
        }

        Assert.Equal("next call", await ai.AskAsync("after break"));
    }

    [Fact]
    public async Task DoubleDispose_SyncAndAsync_DisposesOwnedClientExactlyOnce_AndBlocksFurtherCalls()
    {
        var owned = new CountingClient();
        var ai = Synapse.Create().UseChatClient(new ModelDescriptor("default", "fixture", "model",
            ModelDestination.Local, ModelCapabilities.Chat), owned, ownsClient: true).Default("default").Build();
        await ai.DisposeAsync();
        ai.Dispose();
        await ai.DisposeAsync();

        Assert.Equal(1, owned.DisposeCount);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => ai.AskAsync("after dispose"));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => ai.GenerateAsync("after dispose"));
    }

    private sealed class CountingClient : IChatClient
    {
        private int disposeCount;
        public int DisposeCount => Volatile.Read(ref disposeCount);

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default) => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok")));

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            yield return new ChatResponseUpdate(ChatRole.Assistant, "ok");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() => Interlocked.Increment(ref disposeCount);
    }
}
