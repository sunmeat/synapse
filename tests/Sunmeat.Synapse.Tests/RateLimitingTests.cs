using System.Diagnostics;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class RateLimitingTests
{
    [Fact]
    public void Builder_ValidatesShapeAndReferences()
    {
        Assert.Throws<ArgumentNullException>(() => Synapse.Create().RateLimit(null!));
        using var fake = new ScriptedChatClient().Respond("ok");
        var ai = Synapse.Create().AddModel("primary", fake);
        Assert.Throws<InvalidOperationException>(() => ai.RateLimit(_ => { }));
        Assert.Throws<InvalidOperationException>(() => ai.RateLimit(r => r.Provider("fixture", _ => { })));
        Assert.Throws<ArgumentOutOfRangeException>(() => ai.RateLimit(r => r.Requests(0, TimeSpan.FromSeconds(1))));
        Assert.Throws<ArgumentOutOfRangeException>(() => ai.RateLimit(r => r.Requests(1, TimeSpan.Zero)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ai.RateLimit(r => r.MaxConcurrent(0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ai.RateLimit(r => r.MaxConcurrent(1025)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ai.RateLimit(r => r.PerTenant(0)));
        Assert.Throws<ArgumentException>(() => ai.RateLimit(r => r.Provider(" ", _ => { })));
        Assert.Throws<ArgumentException>(() => ai.RateLimit(r => r.Provider("fixture", p => p.MaxConcurrent(1))
            .Provider("fixture", p => p.MaxConcurrent(1))).Build());
        Assert.Throws<ArgumentException>(() => ai.RateLimit(r => r.Model("primary", p => p.MaxConcurrent(1))
            .Model("primary", p => p.MaxConcurrent(1))).Build());
        Assert.Throws<InvalidOperationException>(() => ai.RateLimit(r => r.Provider("missing", p => p.MaxConcurrent(1))).Build());
        Assert.Throws<InvalidOperationException>(() => ai.RateLimit(r => r.Model("missing", p => p.MaxConcurrent(1))).Build());
        Assert.Throws<ArgumentNullException>(() => ai.RateLimit(r => r.Provider("fixture", null!)));
        Assert.Throws<ArgumentNullException>(() => ai.RateLimit(r => r.Model("primary", null!)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ai.RateLimit(r => r.Model("primary", p => p.Requests(1, TimeSpan.FromDays(2)))));
        Assert.Throws<ArgumentOutOfRangeException>(() => ai.RateLimit(r => r.Model("primary", p => p.MaxConcurrent(1025))));
    }

    [Fact]
    public async Task RequestWindow_WaitsForNextPermitAndRecovers()
    {
        using var fake = new ScriptedChatClient().Respond("one").Respond("two");
        await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary")
            .RateLimit(r => r.Requests(1, TimeSpan.FromMilliseconds(120))).Build();
        Assert.Equal("one", await ai.AskAsync("first"));
        var started = Stopwatch.GetTimestamp();
        Assert.Equal("two", await ai.AskAsync("second"));
        Assert.True(Stopwatch.GetElapsedTime(started) >= TimeSpan.FromMilliseconds(70));
    }

    [Fact]
    public async Task RequestWindow_WaitHonorsDeadlineAndCallerCancellation()
    {
        using var fake = new ScriptedChatClient().Respond("one").Respond("two").Respond("three");
        await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary")
            .RateLimit(r => r.Requests(1, TimeSpan.FromSeconds(5))).Build();
        await ai.AskAsync("first");
        var timeout = await Assert.ThrowsAsync<SynapseException>(() => ai.AskAsync("second",
            new SynapseRequestOptions { Timeout = TimeSpan.FromMilliseconds(40) }));
        Assert.Equal(FailureKind.Timeout, timeout.Kind);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(40));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ai.AskAsync("third", cancellationToken: cancellation.Token));
        Assert.Equal(1, fake.CallCount);
    }

    [Fact]
    public async Task ConcurrencyLimit_BoundsParallelCallsWithoutRaces()
    {
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var active = 0;
        var maxActive = 0;
        var started = 0;
        using var fake = new ScriptedChatClient(async (_, _, token) =>
        {
            Interlocked.Increment(ref started);
            var current = Interlocked.Increment(ref active);
            UpdateMax(ref maxActive, current);
            try
            {
                await gate.Task.WaitAsync(token);
                return new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok"));
            }
            finally
            {
                Interlocked.Decrement(ref active);
            }
        });
        await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary")
            .RateLimit(r => r.MaxConcurrent(2)).Build();
        var calls = Enumerable.Range(0, 5).Select(_ => ai.AskAsync("hello")).ToArray();
        await WaitUntilAsync(() => Volatile.Read(ref started) == 2);
        await Task.Delay(80);
        Assert.Equal(2, Volatile.Read(ref started));
        Assert.Equal(2, Volatile.Read(ref maxActive));
        gate.SetResult(true);
        var answers = await Task.WhenAll(calls);
        Assert.All(answers, answer => Assert.Equal("ok", answer));
        Assert.Equal(5, fake.CallCount);
        Assert.Equal(2, Volatile.Read(ref maxActive));
    }

    [Fact]
    public async Task ConcurrencyLimit_WaitHonorsTimeoutAndCancellation()
    {
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var fake = new ScriptedChatClient(async (_, _, token) =>
        {
            entered.TrySetResult(true);
            await gate.Task.WaitAsync(token);
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok"));
        });
        await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary")
            .RateLimit(r => r.MaxConcurrent(1)).Build();
        var first = ai.AskAsync("first");
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var timeout = await Assert.ThrowsAsync<SynapseException>(() => ai.AskAsync("second",
            new SynapseRequestOptions { Timeout = TimeSpan.FromMilliseconds(40) }));
        Assert.Equal(FailureKind.Timeout, timeout.Kind);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(40));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ai.AskAsync("third", cancellationToken: cancellation.Token));
        gate.SetResult(true);
        Assert.Equal("ok", await first);
    }

    [Fact]
    public async Task ProviderAndModelLimits_AreIndependentScopes()
    {
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var slowStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var fake = new ScriptedChatClient(async (messages, _, token) =>
        {
            if (messages[^1].Text == "block")
            {
                slowStarted.TrySetResult(true);
                await gate.Task.WaitAsync(token);
            }

            return new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok"));
        });
        var sharedProvider = new ModelDescriptor("slow", "provider-a", "model-slow", ModelDestination.Local, TestSupport.Full);
        var sharedProviderSecond = new ModelDescriptor("fast", "provider-a", "model-fast", ModelDestination.Local, TestSupport.Full);
        var otherProvider = new ModelDescriptor("other", "provider-b", "model-other", ModelDestination.Local, TestSupport.Full);
        await using var ai = Synapse.Create().UseChatClient(sharedProvider, fake).UseChatClient(sharedProviderSecond, fake)
            .UseChatClient(otherProvider, fake).Default("slow")
            .RateLimit(r => r.Provider("provider-a", p => p.MaxConcurrent(1))).Build();
        var blocked = ai.AskAsync("block", new SynapseRequestOptions { Model = "slow" });
        await slowStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var sameProvider = ai.AskAsync("fast", new SynapseRequestOptions { Model = "fast" });
        await Task.Delay(80);
        Assert.False(sameProvider.IsCompleted);
        Assert.Equal("ok", await ai.AskAsync("other", new SynapseRequestOptions { Model = "other" }));
        gate.SetResult(true);
        Assert.Equal("ok", await blocked);
        Assert.Equal("ok", await sameProvider);
    }

    [Fact]
    public async Task ModelLimit_DoesNotBlockAnotherAliasOfSameProvider()
    {
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var slowStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var fake = new ScriptedChatClient(async (messages, _, token) =>
        {
            if (messages[^1].Text == "block")
            {
                slowStarted.TrySetResult(true);
                await gate.Task.WaitAsync(token);
            }

            return new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok"));
        });
        var slowDescriptor = new ModelDescriptor("slow", "provider-a", "model-slow", ModelDestination.Local, TestSupport.Full);
        var fastDescriptor = new ModelDescriptor("fast", "provider-a", "model-fast", ModelDestination.Local, TestSupport.Full);
        await using var ai = Synapse.Create().UseChatClient(slowDescriptor, fake).UseChatClient(fastDescriptor, fake)
            .Default("slow").RateLimit(r => r.Model("slow", m => m.MaxConcurrent(1))).Build();
        var blocked = ai.AskAsync("block", new SynapseRequestOptions { Model = "slow" });
        await slowStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal("ok", await ai.AskAsync("go", new SynapseRequestOptions { Model = "fast", Timeout = TimeSpan.FromSeconds(2) }));
        Assert.False(blocked.IsCompleted);
        gate.SetResult(true);
        Assert.Equal("ok", await blocked);
    }

    [Fact]
    public async Task TenantPartition_RequiresValueAndSeparatesBuckets()
    {
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var fake = new ScriptedChatClient(async (messages, _, token) =>
        {
            if (messages[^1].Text == "block")
            {
                entered.TrySetResult(true);
                await gate.Task.WaitAsync(token);
                return new ChatResponse(new ChatMessage(ChatRole.Assistant, "blocked-ok"));
            }

            return new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok"));
        });
        await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary")
            .RateLimit(r => r.MaxConcurrent(1).PerTenant()).Build();
        var missing = await Assert.ThrowsAsync<SynapseException>(() => ai.AskAsync("no-tenant"));
        Assert.Equal(FailureKind.InvalidRequest, missing.Kind);
        var blocked = ai.AskAsync("block", new SynapseRequestOptions { RateLimitPartition = "tenant-a" });
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal("ok", await ai.AskAsync("other", new SynapseRequestOptions { RateLimitPartition = "tenant-b" }));
        gate.SetResult(true);
        Assert.Equal("blocked-ok", await blocked);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            ai.AskAsync("x", new SynapseRequestOptions { RateLimitPartition = new string('x', 129) }));
    }

    [Fact]
    public async Task TenantPartition_RequestWindowIsIndependentAndCapacityIsBounded()
    {
        using var fake = new ScriptedChatClient().Respond("a").Respond("b").Respond("c");
        await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary")
            .RateLimit(r => r.Requests(1, TimeSpan.FromSeconds(5)).PerTenant(maxTenantPartitions: 1)).Build();
        Assert.Equal("a", await ai.AskAsync("one", new SynapseRequestOptions { RateLimitPartition = "tenant-a" }));
        var bounded = await Assert.ThrowsAsync<SynapseException>(() =>
            ai.AskAsync("two", new SynapseRequestOptions { RateLimitPartition = "tenant-b" }));
        Assert.Equal(FailureKind.Configuration, bounded.Kind);
        Assert.Equal(1, fake.CallCount);
    }

    [Fact]
    public async Task RetryAndFallback_ConsumeRatePermitsPerProviderAttempt()
    {
        using var retryFake = new ScriptedChatClient()
            .RespondError(new SynapseException(FailureKind.RateLimited, "busy")).Respond("recovered");
        await using var retryAi = Synapse.Create().AddModel("primary", retryFake).Default("primary")
            .Retry(r => r.BaseDelay(TimeSpan.Zero).MaxDelay(TimeSpan.Zero).Jitter(0))
            .RateLimit(r => r.Requests(1, TimeSpan.FromMilliseconds(100))).Build();
        var started = Stopwatch.GetTimestamp();
        var retried = await retryAi.GenerateAsync("hello", new SynapseRequestOptions { TransientRetries = 1 });
        Assert.Equal("recovered", retried.Text);
        Assert.Equal(2, retried.Attempts.Count);
        Assert.True(Stopwatch.GetElapsedTime(started) >= TimeSpan.FromMilliseconds(60));

        using var primaryFake = new ScriptedChatClient().RespondError(new SynapseException(FailureKind.RateLimited, "busy"));
        using var secondaryFake = new ScriptedChatClient().Respond("secondary");
        var primary = new ModelDescriptor("primary", "provider-a", "m", ModelDestination.Local, TestSupport.Full);
        var secondary = new ModelDescriptor("secondary", "provider-b", "m", ModelDestination.Local, TestSupport.Full);
        await using var fallbackAi = Synapse.Create().UseChatClient(primary, primaryFake).UseChatClient(secondary, secondaryFake)
            .Default("primary").Fallback(f => f.Allow("primary", "secondary").MaxAttempts(2))
            .RateLimit(r => r.Provider("provider-a", p => p.MaxConcurrent(1)).Provider("provider-b", p => p.MaxConcurrent(1))).Build();
        var fallback = await fallbackAi.GenerateAsync("hello");
        Assert.Equal("secondary", fallback.Alias);
        Assert.Equal(2, fallback.Attempts.Count);
    }

    [Fact]
    public async Task StreamingHoldsRateConcurrencyUntilEnumeratorIsDisposed()
    {
        using var fake = new ScriptedChatClient().RespondStream("chunk").Respond("after");
        await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary")
            .RateLimit(r => r.MaxConcurrent(1)).Build();
        await using (var enumerator = ai.StreamAsync("first").GetAsyncEnumerator())
        {
            Assert.True(await enumerator.MoveNextAsync());
            var timeout = await Assert.ThrowsAsync<SynapseException>(() => ai.AskAsync("second",
                new SynapseRequestOptions { Timeout = TimeSpan.FromMilliseconds(50) }));
            Assert.Equal(FailureKind.Timeout, timeout.Kind);
        }

        Assert.Equal("after", await ai.AskAsync("after release"));
    }

    [Fact]
    public async Task EmbeddingsShareRateLimiterAndCancellation()
    {
        using var fake = new ScriptedChatClient().Respond("unused");
        var embeddings = new ScriptedEmbeddingGenerator().Embed(new[] { 1f, 0f }).Embed(new[] { 0f, 1f });
        await using var ai = Synapse.Create().AddModel("primary", fake, capabilities: TestSupport.Full | ModelCapabilities.Embeddings,
            embeddings: embeddings).Default("primary").RateLimit(r => r.Requests(1, TimeSpan.FromSeconds(5))).Build();
        await ai.EmbedAsync(["one"]);
        var timeout = await Assert.ThrowsAsync<SynapseException>(() => ai.EmbedAsync(["two"],
            new SynapseRequestOptions { Timeout = TimeSpan.FromMilliseconds(40) }));
        Assert.Equal(FailureKind.Timeout, timeout.Kind);
    }

    private static void UpdateMax(ref int location, int candidate)
    {
        var current = Volatile.Read(ref location);
        while (candidate > current && Interlocked.CompareExchange(ref location, candidate, current) != current)
        {
            current = Volatile.Read(ref location);
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var started = Stopwatch.GetTimestamp();
        while (!condition())
        {
            if (Stopwatch.GetElapsedTime(started) > TimeSpan.FromSeconds(3))
            {
                throw new Xunit.Sdk.XunitException("Condition was not reached within three seconds.");
            }

            await Task.Delay(10);
        }
    }
}
