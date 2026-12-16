using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class ClientCoverageTests
{
    [Fact]
    public async Task RequestValidation_CoversNullSizeEmptyContentAndOptions()
    {
        using var fake = new ScriptedChatClient().Respond("unused");
        await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary")
            .WithCache(4, TimeSpan.FromMinutes(1)).Build();
        await Assert.ThrowsAsync<ArgumentNullException>(() => ai.AskAsync((string)null!));
        await Assert.ThrowsAsync<ArgumentException>(() => ai.AskAsync(new string('x', 2_000_001)));
        await Assert.ThrowsAsync<ArgumentNullException>(() => ai.GenerateAsync((IEnumerable<ChatMessage>)null!));
        await Assert.ThrowsAsync<ArgumentException>(() => ai.GenerateAsync(Array.Empty<ChatMessage>()));
        await Assert.ThrowsAsync<ArgumentException>(() => ai.GenerateAsync(new ChatMessage[] { null! }));
        await Assert.ThrowsAsync<ArgumentException>(() => ai.GenerateAsync([new ChatMessage(ChatRole.User, new string('x', 2_000_001))]));
        await Assert.ThrowsAsync<ArgumentException>(() => ai.GenerateAsync([new ChatMessage(ChatRole.User, [])]));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ai.GenerateAsync("x", chatOptions: new ChatOptions { MaxOutputTokens = 0 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ai.GenerateAsync("x", chatOptions: new ChatOptions { Temperature = float.NaN }));
        Assert.Equal(0, fake.CallCount);

        var cacheOptions = new SynapseRequestOptions { CacheMode = CacheMode.Use, CachePartition = "tenant" };
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", cacheOptions,
            new ChatOptions { ConversationId = "conversation" }), FailureKind.InvalidRequest);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", cacheOptions,
            new ChatOptions { ResponseFormat = ChatResponseFormat.Text }), FailureKind.InvalidRequest);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", cacheOptions,
            new ChatOptions { Tools = [AIFunctionFactory.Create((Func<string>)(() => "x"), "x")] }), FailureKind.InvalidRequest);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", cacheOptions,
            new ChatOptions { AdditionalProperties = new AdditionalPropertiesDictionary { ["x"] = 1 } }), FailureKind.InvalidRequest);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", cacheOptions,
            new ChatOptions { AllowBackgroundResponses = true }), FailureKind.InvalidRequest);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", cacheOptions with
        {
            Tools = [AIFunctionFactory.Create((Func<string>)(() => "x"), "x")]
        }), FailureKind.InvalidRequest);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", cacheOptions with { TransientRetries = 1 }), FailureKind.InvalidRequest);
        await Assert.ThrowsAsync<ArgumentException>(() => ai.GenerateAsync("x", new SynapseRequestOptions
        {
            RateLimitPartition = " "
        }));
    }

    [Fact]
    public async Task ContextWindow_ToolsLimit_AndSessionArgumentsAreValidatedBeforeProviderCall()
    {
        using var fake = new ScriptedChatClient().Respond("unused");
        var descriptor = new ModelDescriptor("small", "fixture", "small-model", ModelDestination.Local, TestSupport.Full)
        {
            ContextWindowTokens = 10,
            MaxOutputTokens = 5
        };
        await using var ai = Synapse.Create().UseChatClient(descriptor, fake).Default("small").Build();
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("this input is far longer than ten bytes"), FailureKind.InvalidRequest);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", chatOptions: new ChatOptions { MaxOutputTokens = 20 }),
            FailureKind.InvalidRequest);
        Assert.Equal(0, fake.CallCount);

        using var large = new ScriptedChatClient().Respond("unused");
        await using var normal = Synapse.Create().AddModel("primary", large).Default("primary").Build();
        var tools = Enumerable.Range(0, 33).Select(index =>
            AIFunctionFactory.Create((string value) => value, "tool" + index, "description")).ToArray();
        await Assert.ThrowsAsync<ArgumentException>(() => normal.GenerateAsync("x", new SynapseRequestOptions { Tools = tools }));
        Assert.Equal(0, large.CallCount);

        await using var session = normal.CreateSession(model: "primary");
        await Assert.ThrowsAsync<ArgumentException>(() => session.GenerateAsync(""));
        await session.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => session.AskAsync("x"));
    }

    [Fact]
    public async Task GeneratedMissingToolCallIdsReceiveLocalIdentifiersAndMarker()
    {
        var fake = new ScriptedChatClient((_, _, _) =>
        {
            var message = new ChatMessage(ChatRole.Assistant, [
                new FunctionCallContent("", "lookup", new Dictionary<string, object?> { ["id"] = 7 })
                {
                    InformationalOnly = true,
                    Exception = null
                }
            ]);
            return Task.FromResult(new ChatResponse(message) { FinishReason = ChatFinishReason.ToolCalls });
        });
        await using var ai = Synapse.FromChatClient(fake);
        var result = await ai.GenerateAsync("lookup");
        var call = Assert.IsType<FunctionCallContent>(Assert.Single(result.Response.Messages[0].Contents));
        Assert.StartsWith("synapse_call_", call.CallId, StringComparison.Ordinal);
        Assert.True(call.InformationalOnly);
        Assert.Equal(true, result.AdditionalProperties?["synapse.localCallIds"]);
        Assert.Null(result.ProviderRequestId);
    }

    [Fact]
    public async Task AsChatClient_ServiceDispatchReturnsViewAndOwnerAndDisposesViewOnly()
    {
        using var fake = new ScriptedChatClient().Respond("answer");
        await using var ai = Synapse.FromChatClient(fake, ownsClient: true);
        var view = ai.AsChatClient();
        Assert.Same(view, view.GetService(typeof(IChatClient)));
        Assert.Same(ai, view.GetService(typeof(SynapseClient)));
        Assert.Null(view.GetService(typeof(IChatClient), "key"));
        Assert.Null(view.GetService(typeof(string)));
        Assert.Throws<ArgumentNullException>(() => view.GetService(null!));
        Assert.Equal("answer", (await view.GetResponseAsync([new ChatMessage(ChatRole.User, "x")])).Text);
        view.Dispose();
        Assert.False(fake.IsDisposed);
    }

    [Fact]
    public async Task SyncAndAsyncDisposalReleaseOwnedEventsAndAsyncResourcesOnce()
    {
        var owned = new AsyncDisposableChatClient();
        var ai = Synapse.Create().UseChatClient(new ModelDescriptor("default", "fixture", "m", ModelDestination.Local,
            ModelCapabilities.Chat), owned, ownsClient: true).Default("default").Build();
        ai.Dispose();
        ai.Dispose();
        Assert.Equal(1, owned.DisposeCount);

        var asyncOwned = new AsyncDisposableChatClient();
        var asyncAi = Synapse.Create().UseChatClient(new ModelDescriptor("default", "fixture", "m", ModelDestination.Local,
            ModelCapabilities.Chat), asyncOwned, ownsClient: true).Default("default").Build();
        await asyncAi.DisposeAsync();
        await asyncAi.DisposeAsync();
        Assert.Equal(1, asyncOwned.DisposeAsyncCount);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => asyncAi.AskAsync("x"));
        Assert.Equal(0, asyncOwned.DisposeCount);
    }

    [Fact]
    public async Task EmbeddingReservationsCoverManualUnknownPriceAndOverflow()
    {
        var embeddings = new Sunmeat.Synapse.Testing.ScriptedEmbeddingGenerator()
            .Embed(new[] { 1f, 0f }).Embed(new[] { 1f, 0f }).Embed(new[] { 1f, 0f });
        var missingPrice = new ModelDescriptor("embed", "fixture", "embed-model", ModelDestination.Local,
            TestSupport.Full | ModelCapabilities.Embeddings)
        {
            EmbeddingPrice = null
        };
        await using (var noPrice = Synapse.Create().UseChatClient(missingPrice, new ScriptedChatClient(), embeddings: embeddings,
                         ownsEmbeddings: false).Default("embed")
                         .Budget(budget => budget.MaxPerRequest(1m).RejectUnknownCost(true)).Build())
        {
            await Assertions.ThrowsSynapseAsync(() => noPrice.EmbedAsync(["x"]), FailureKind.BudgetExceeded);
        }

        var priced = missingPrice with { EmbeddingPrice = new TokenPrice(1m, 0m) };
        await using (var manual = Synapse.Create().UseChatClient(priced, new ScriptedChatClient(), embeddings: embeddings)
                         .Default("embed").Budget(budget => budget.MaxPerRequest(1m).RejectUnknownCost(true)).Build())
        {
            await manual.EmbedAsync(["x"], new SynapseRequestOptions { CostReservation = 0.01m });
            Assert.Equal(0.01m, manual.Usage.GetSnapshot().SpentThisMonth);
        }

        var overflow = missingPrice with { EmbeddingPrice = new TokenPrice(decimal.MaxValue, 0m) };
        await using (var budget = Synapse.Create().UseChatClient(overflow, new ScriptedChatClient(), embeddings: embeddings)
                         .Default("embed").Budget(budget => budget.MaxPerRequest(1m).RejectUnknownCost(true)).Build())
        {
            await Assertions.ThrowsSynapseAsync(() => budget.EmbedAsync(["x"]), FailureKind.BudgetExceeded);
        }
    }

    private sealed class AsyncDisposableChatClient : IChatClient, IAsyncDisposable, IDisposable
    {
        public int DisposeCount { get; private set; }
        public int DisposeAsyncCount { get; private set; }
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "answer")));
        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            yield break;
        }
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() => DisposeCount++;
        public ValueTask DisposeAsync()
        {
            DisposeAsyncCount++;
            return ValueTask.CompletedTask;
        }
    }
}
