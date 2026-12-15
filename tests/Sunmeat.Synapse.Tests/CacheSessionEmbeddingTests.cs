using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class CacheSessionEmbeddingTests
{
    [Fact]
    public async Task Cache_IsExactTenantPartitionedAndKeyedByChatOptions()
    {
        var calls = 0;
        var fake = new ScriptedChatClient((_, _, _) =>
        {
            var current = Interlocked.Increment(ref calls);
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "answer-" + current))
            {
                FinishReason = ChatFinishReason.Stop,
                Usage = new UsageDetails { InputTokenCount = 10, OutputTokenCount = 2 }
            });
        });
        await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary")
            .WithCache(8, TimeSpan.FromMinutes(1)).Build();

        Assert.Equal("answer-1", await ai.AskCachedAsync("tenant-a", "Hello"));
        Assert.Equal("answer-1", await ai.AskCachedAsync("tenant-a", "Hello"));
        Assert.Equal(1, fake.CallCount);
        Assert.Equal("answer-2", await ai.AskCachedAsync("tenant-b", "Hello"));
        Assert.Equal(2, fake.CallCount);

        var options = new SynapseRequestOptions { CacheMode = CacheMode.Use, CachePartition = "tenant-a" };
        var first = await ai.GenerateAsync("Hello", options, new ChatOptions { Temperature = 0.1f });
        var second = await ai.GenerateAsync("Hello", options, new ChatOptions { Temperature = 0.1f });
        Assert.Equal("answer-3", first.Text);
        Assert.True(second.CacheHit);
        Assert.Equal("answer-3", second.Text);
        Assert.Empty(second.Attempts);
        Assert.Equal(UsageSource.Unavailable, second.Usage.Source);
        Assert.Equal(3, fake.CallCount);

        var warmer = await ai.GenerateAsync("Hello", options, new ChatOptions { Temperature = 0.2f });
        Assert.Equal("answer-4", warmer.Text);
        Assert.Equal(4, fake.CallCount);
        Assert.Equal("answer-5", await ai.AskCachedAsync("tenant-a", "HELLO"));
    }

    [Fact]
    public async Task Cache_RejectsUnsafeCombinationsAndRefusalsAreNotStored()
    {
        var fake = new ScriptedChatClient()
            .Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, "blocked")) { FinishReason = ChatFinishReason.ContentFilter })
            .Respond("allowed");
        await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary")
            .WithCache(4, TimeSpan.FromMinutes(1)).Build();
        var options = new SynapseRequestOptions { CacheMode = CacheMode.Use, CachePartition = "tenant" };
        var first = await ai.GenerateAsync("Hello", options);
        Assert.Equal(SynapseStatus.Blocked, first.Status);
        var second = await ai.GenerateAsync("Hello", options);
        Assert.Equal(SynapseStatus.Success, second.Status);
        Assert.False(second.CacheHit);
        Assert.Equal(2, fake.CallCount);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("Hello", options with
        {
            Tools = [AIFunctionFactory.Create((Func<string>)(() => "x"), "x")]
        }), FailureKind.InvalidRequest);
        await Assertions.ThrowsSynapseAsync(() => ai.StreamAsync("Hello", options).GetAsyncEnumerator().MoveNextAsync().AsTask(),
            FailureKind.InvalidRequest);
    }

    [Fact]
    public async Task Cache_RequiresExplicitBuilderOptInAndPartition()
    {
        using var fake = new ScriptedChatClient();
        await using var ai = TestSupport.Single("primary", fake).Build();
        await Assertions.ThrowsSynapseAsync(() => ai.AskCachedAsync("tenant", "Hello"), FailureKind.Configuration);
        await Assert.ThrowsAsync<ArgumentException>(
            () => ai.GenerateAsync("Hello", new SynapseRequestOptions { CacheMode = CacheMode.Use }));
    }

    [Fact]
    public async Task Sessions_AreIsolatedIsolatedPerInstanceAndAppendOnlySuccessfulTurns()
    {
        var observed = new List<string>();
        var fake = new ScriptedChatClient((messages, _, _) =>
        {
            lock (observed)
            {
                observed.Add(string.Join("|", messages.Select(message => message.Text)));
            }

            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "re:" + messages.Last().Text)));
        });
        await using var ai = TestSupport.Single("primary", fake).Build();
        await using var first = ai.CreateSession();
        await using var second = ai.CreateSession();

        Assert.Equal("re:a", await first.AskAsync("a"));
        Assert.Equal("re:b", await second.AskAsync("b"));
        Assert.Equal("re:c", await first.AskAsync("c"));
        Assert.Equal("a|re:a|c", observed[^1]);
        Assert.Equal("b", observed[1]);
        Assert.Equal(4, first.HistoryCount);
        await first.ClearAsync();
        Assert.Equal(0, first.HistoryCount);
        await first.DisposeAsync();
        Assert.Equal("re:still-alive", await ai.AskAsync("still-alive"));
    }

    [Fact]
    public async Task Sessions_DoNotRetainBlockedTurnsOrToolOptions()
    {
        var fake = new ScriptedChatClient()
            .RecordContent()
            .Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, "no")) { FinishReason = ChatFinishReason.ContentFilter })
            .Respond("ok");
        await using var ai = TestSupport.Single("primary", fake).Build();
        await using var session = ai.CreateSession(options: new SynapseRequestOptions
        {
            Tools = [AIFunctionFactory.Create((Func<string>)(() => "x"), "x")],
            ToolExecution = ToolExecutionMode.Manual
        });

        await Assertions.ThrowsSynapseAsync(() => session.AskAsync("blocked"), FailureKind.ContentBlocked);
        Assert.Equal(0, session.HistoryCount);
        Assert.Equal("ok", await session.AskAsync("second"));
        Assert.Equal(2, session.HistoryCount);
        Assert.All(fake.Requests, request => Assert.Null(request.Options?.Tools));
    }

    [Fact]
    public async Task Embeddings_UseSeparatePriceAndPreserveOrderAndUsage()
    {
        var embeddingGenerator = new ScriptedEmbeddingGenerator().WithInputTokens(2).Embed([1f, 2f], [3f, 4f]);
        var chat = new ScriptedChatClient();
        var embeddingPrice = new TokenPrice(1m, 0m);
        var descriptor = new ModelDescriptor("embed", "fixture", "embedding-model", ModelDestination.Local,
            ModelCapabilities.Chat | ModelCapabilities.Embeddings)
        { EmbeddingPrice = embeddingPrice };
        await using var ai = Synapse.Create().UseChatClient(descriptor, chat, embeddings: embeddingGenerator).Default("embed")
            .Budget(budget => budget.MaxPerRequest(1m)).Build();

        var result = await ai.EmbedAsync(["first", "second"]);

        Assert.Equal(new[] { 1f, 2f }, result[0].Vector.ToArray());
        Assert.Equal(new[] { 3f, 4f }, result[1].Vector.ToArray());
        Assert.Equal(2, result.Usage?.InputTokenCount);
        Assert.Equal(new[] { "first", "second" }, embeddingGenerator.Requests.Single());
        Assert.Equal(2m * 1m / 1_000_000m, ai.Usage.GetSnapshot().SpentToday);
        Assert.Throws<ArgumentException>(() => ai.EmbedAsync([]).GetAwaiter().GetResult());
    }

    [Fact]
    public async Task Embeddings_RequireExplicitCapabilityAndRejectMismatchedSpaces()
    {
        using var chat = new ScriptedChatClient();
        using var embeddingGenerator = new ScriptedEmbeddingGenerator().Embed([1f, 0f]);
        await using var ai = TestSupport.Single("no-embeddings", chat).Build();
        await Assertions.ThrowsSynapseAsync(() => ai.EmbedAsync(["text"]), FailureKind.CapabilityUnsupported);

        var descriptor = new ModelDescriptor("embed", "fixture", "embedding-model", ModelDestination.Local,
            ModelCapabilities.Chat | ModelCapabilities.Embeddings);
        await using var embed = Synapse.Create().UseChatClient(descriptor, chat, embeddings: embeddingGenerator).Default("embed").Build();
        Assert.Equal(1f, EmbeddingMath.CosineSimilarity([1f, 0f], [1f, 0f]), 4);
        Assert.Throws<ArgumentException>(() => EmbeddingMath.CosineSimilarity([1f, 0f], [1f, 0f, 0f]));
        Assert.Throws<ArgumentException>(() => EmbeddingMath.CosineSimilarity([0f, 0f], [1f, 0f]));
        Assert.Throws<ArgumentException>(() => EmbeddingMath.CosineSimilarity([float.NaN, 0f], [1f, 0f]));
    }

    [Fact]
    public async Task Compare_ReportsIndependentFailuresAndPreflightsPrivacy()
    {
        var authFailure = new ScriptedChatClient().RespondError(new SynapseException(FailureKind.Authentication, "bad key", 401));
        var healthy = new ScriptedChatClient().Respond("healthy answer", 4, 2);
        await using var ai = Synapse.Create().AddModel("broken", authFailure).AddModel("healthy", healthy).Default("broken").Build();

        var items = await ai.CompareAsync("Explain tests.", ["broken", "healthy"], maxParallelism: 2);
        Assert.Equal(new[] { "broken", "healthy" }, items.Select(item => item.Alias));
        Assert.False(items[0].Succeeded);
        Assert.Equal(FailureKind.Authentication, items[0].Error?.Kind);
        Assert.True(items[1].Succeeded);
        Assert.Equal("healthy answer", items[1].Response?.Text);
        Assert.Equal(1, authFailure.CallCount);
        Assert.Equal(1, healthy.CallCount);

        using var local = new ScriptedChatClient().Respond("local");
        using var remote = new ScriptedChatClient().Respond("remote");
        await using var scoped = Synapse.Create().AddModel("local", local).AddModel("remote", remote, destination: ModelDestination.Remote)
            .Default("local").Build();
        await Assertions.ThrowsSynapseAsync(
            () => scoped.CompareAsync("test", ["local", "remote"], new SynapseRequestOptions { DataPolicy = DataPolicy.LocalOnly }),
            FailureKind.DataPolicyDenied);
        Assert.Equal(0, local.CallCount);
        Assert.Equal(0, remote.CallCount);
    }
}
