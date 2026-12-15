using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse.OpenAI;
using Sunmeat.Synapse.OpenAICompatible;
using Sunmeat.Synapse.XAI;

namespace Sunmeat.Synapse.ProviderContractTests;

public sealed class OpenAIContractTests
{
    private static OpenAIOptions Options(HttpClient client, string? embeddingModel = null) => new()
    {
        Endpoint = new Uri("http://localhost:5055/v1"),
        Transport = client,
        EmbeddingModel = embeddingModel,
        Price = new TokenPrice(1m, 2m),
        EmbeddingPrice = new TokenPrice(0.5m, 0m)
    };

    [Fact]
    public async Task OpenAIChat_MapsUnicodeRolesModelUsageAndEndpoint()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"id":"chatcmpl-1","object":"chat.completion","created":1700000000,"model":"test-model-2026","choices":[{"index":0,"message":{"role":"assistant","content":"Привіт, світ!"},"finish_reason":"stop"}],"usage":{"prompt_tokens":5,"completion_tokens":2,"total_tokens":7}}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOpenAI("primary", "test-key", "test-model", Options(http)).Default("primary").Build();

        var result = await ai.GenerateAsync([
            new ChatMessage(ChatRole.System, "Be concise."),
            new ChatMessage(ChatRole.User, "Привіт")
        ]);

        Assert.Equal("Привіт, світ!", result.Text);
        Assert.Equal("test-model-2026", result.ActualModelId);
        Assert.Equal(5, result.Usage.InputTokens);
        Assert.Equal(2, result.Usage.OutputTokens);
        Assert.Equal(7, result.Usage.TotalTokens);
        Assert.Equal(0.000009m, result.Cost.Amount);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("POST", request.Method);
        Assert.Equal("/v1/chat/completions", request.Uri.AbsolutePath);
        Assert.Equal("Bearer test-key", request.Authorization);
        var body = FixtureTransport.ParseBody(request);
        Assert.Equal("test-model", body.GetProperty("model").GetString());
        var messages = body.GetProperty("messages");
        Assert.Equal("system", messages[0].GetProperty("role").GetString());
        Assert.Equal("Привіт", messages[1].GetProperty("content").GetString());
        Assert.Equal("openai", ai.Models.Get("primary").Provider);
        Assert.Equal(ModelDestination.Local, ai.Models.Get("primary").Destination);
        await using var official = Synapse.Create().UseOpenAI("cloud", "test-key", "test-model", new OpenAIOptions { Transport = http }).Default("cloud").Build();
        Assert.Equal(ModelDestination.Remote, official.Models.Get("cloud").Destination);
    }

    [Fact]
    public async Task OpenAIStream_MapsDeltasUsageFinishAndDisposesResponse()
    {
        const string sse = "data: {\"id\":\"chatcmpl-1\",\"object\":\"chat.completion.chunk\",\"created\":1700000000,\"model\":\"test-model\",\"choices\":[{\"index\":0,\"delta\":{\"role\":\"assistant\",\"content\":\"При\"},\"finish_reason\":null}]}\n\n" +
                           "data: {\"id\":\"chatcmpl-1\",\"object\":\"chat.completion.chunk\",\"created\":1700000000,\"model\":\"test-model\",\"choices\":[{\"index\":0,\"delta\":{\"content\":\"віт\"},\"finish_reason\":\"stop\"}]}\n\n" +
                           "data: {\"id\":\"chatcmpl-1\",\"object\":\"chat.completion.chunk\",\"created\":1700000000,\"model\":\"test-model\",\"choices\":[],\"usage\":{\"prompt_tokens\":4,\"completion_tokens\":2,\"total_tokens\":6}}\n\n" +
                           "data: [DONE]\n\n";
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Sse(sse)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOpenAI("primary", "test-key", "test-model", Options(http)).Default("primary").Build();

        var updates = await ProviderTestSupport.CollectAsync(new(), () => Task.FromResult(ai.StreamAsync("Привіт")));

        Assert.Equal("Привіт", string.Concat(updates.Where(update => !update.IsFinal).Select(update => update.TextDelta)));
        var final = updates.Last();
        Assert.True(final.IsFinal);
        Assert.Equal(SynapseStatus.Success, final.Status);
        Assert.Equal(4, final.Usage?.InputTokens);
        Assert.Equal(2, final.Usage?.OutputTokens);
        Assert.Equal(ChatFinishReason.Stop, final.FinishReason);
        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        Assert.True(body.GetProperty("stream").GetBoolean());
        Assert.True(body.GetProperty("stream_options").GetProperty("include_usage").GetBoolean());
    }

    [Fact]
    public async Task OpenAITools_MapDeclarationsAndToolCalls()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"id":"chatcmpl-tool","object":"chat.completion","created":1700000000,"model":"test-model","choices":[{"index":0,"message":{"role":"assistant","content":null,"tool_calls":[{"id":"call_abc","type":"function","function":{"name":"echo","arguments":"{\"value\":\"hi\"}"}}]},"finish_reason":"tool_calls"}],"usage":{"prompt_tokens":8,"completion_tokens":3,"total_tokens":11}}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOpenAI("primary", "test-key", "test-model", Options(http)).Default("primary").Build();
        var function = AIFunctionFactory.Create((string value) => value, "echo");

        var result = await ai.GenerateAsync("Call echo.", new SynapseRequestOptions
        {
            Tools = [function],
            ToolExecution = ToolExecutionMode.Manual
        });

        var call = Assert.Single(result.Response.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>());
        Assert.Equal("call_abc", call.CallId);
        Assert.Equal("echo", call.Name);
        Assert.Equal("hi", call.Arguments!["value"]?.ToString());
        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        var tool = body.GetProperty("tools")[0];
        Assert.Equal("function", tool.GetProperty("type").GetString());
        Assert.Equal("echo", tool.GetProperty("function").GetProperty("name").GetString());
        Assert.Equal("object", tool.GetProperty("function").GetProperty("parameters").GetProperty("type").GetString());
    }

    [Fact]
    public async Task OpenAIStructuredOutput_RequestsNativeJsonSchemaAndValidatesLocally()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"id":"chatcmpl-json","object":"chat.completion","created":1700000000,"model":"test-model","choices":[{"index":0,"message":{"role":"assistant","content":"{\"name\":\"Notebook\",\"price\":12.5,\"currency\":\"EUR\"}"},"finish_reason":"stop"}],"usage":{"prompt_tokens":20,"completion_tokens":10,"total_tokens":30}}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOpenAI("primary", "test-key", "test-model", Options(http)).Default("primary").Build();

        var product = await ai.AskAsync<Product>("Extract the product.");

        Assert.Equal("Notebook", product.Name);
        Assert.Equal(12.5m, product.Price);
        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        var format = body.GetProperty("response_format");
        Assert.Equal("json_schema", format.GetProperty("type").GetString());
        Assert.Equal("Product", format.GetProperty("json_schema").GetProperty("name").GetString());
        Assert.True(format.GetProperty("json_schema").TryGetProperty("strict", out var strict) && strict.GetBoolean(), handler.Requests[0].Body);
        Assert.Contains("price", format.GetProperty("json_schema").GetProperty("schema").GetRawText());
    }

    [Fact]
    public async Task OpenAIEmbeddings_PreserveIndicesUsageAndConfiguredModel()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"object":"list","data":[{"object":"embedding","index":1,"embedding":[3.0,4.0]},{"object":"embedding","index":0,"embedding":[1.0,2.0]}],"model":"embed-model","usage":{"prompt_tokens":3,"total_tokens":3}}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOpenAI("primary", "test-key", "test-model", Options(http, "embed-model")).Default("primary").Build();

        var embeddings = await ai.EmbedAsync(["first", "second"]);

        Assert.Equal(new[] { 1f, 2f }, embeddings[0].Vector.ToArray());
        Assert.Equal(new[] { 3f, 4f }, embeddings[1].Vector.ToArray());
        Assert.Equal(3, embeddings.Usage?.InputTokenCount);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("/v1/embeddings", request.Uri.AbsolutePath);
        var body = FixtureTransport.ParseBody(request);
        Assert.Equal("embed-model", body.GetProperty("model").GetString());
        Assert.Equal(2, body.GetProperty("input").GetArrayLength());
        Assert.Equal(ModelCapabilities.Embeddings, ai.Models.Get("primary").Capabilities & ModelCapabilities.Embeddings);
    }

    [Fact]
    public async Task OpenAIHttpErrors_AreSanitizedWithoutBodyOrKey()
    {
        using var handler = new FixtureTransport((_, _, _) =>
        {
            var response = FixtureTransport.Json("{\"error\":{\"message\":\"test-key and secret prompt leaked\"}}", HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(2));
            return Task.FromResult(response);
        });
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOpenAI("primary", "super-secret-key", "test-model", Options(http)).Default("primary").Build();

        var error = await Assert.ThrowsAsync<SynapseException>(() => ai.AskAsync("confidential prompt"));

        Assert.Equal(FailureKind.RateLimited, error.Kind);
        Assert.Equal(429, error.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(2), error.RetryAfter);
        Assert.DoesNotContain("super-secret-key", error.ToString());
        Assert.DoesNotContain("confidential prompt", error.ToString());
        Assert.DoesNotContain("leaked", error.ToString());
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task OpenAICompatible_ConservativeCapabilitiesAndCustomHeadersDoNotLeakAcrossHosts()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"id":"chatcmpl-compat","object":"chat.completion","created":1700000000,"model":"local-model","choices":[{"index":0,"message":{"role":"assistant","content":"local answer"},"finish_reason":"stop"}],"usage":{"prompt_tokens":2,"completion_tokens":2,"total_tokens":4}}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOpenAICompatible("local", new Uri("http://localhost:1234/v1"), "local-model",
            new OpenAICompatibleOptions { Transport = http, Price = new TokenPrice(0m, 0m) }).Default("local").Build();

        var response = await ai.GenerateAsync("Hello");
        Assert.Equal("local answer", response.Text);
        Assert.Equal(ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.UsageReporting,
            ai.Models.Get("local").Capabilities);
        Assert.Equal(ModelDestination.Local, ai.Models.Get("local").Destination);
        Assert.Equal("/v1/chat/completions", Assert.Single(handler.Requests).Uri.AbsolutePath);

        // Capabilities default conservatively: structured output is rejected locally before any request.
        var before = handler.Requests.Count;
        var structuredError = await Assert.ThrowsAsync<SynapseException>(() => ai.AskAsync<Product>("Extract."));
        Assert.Equal(FailureKind.CapabilityUnsupported, structuredError.Kind);
        Assert.Equal(before, handler.Requests.Count);
    }

    [Fact]
    public async Task XAIProfile_ReusesCompatibleTransportAndUsesExplicitEndpoint()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"id":"chatcmpl-x","object":"chat.completion","created":1700000000,"model":"grok-test","choices":[{"index":0,"message":{"role":"assistant","content":"xai fixture answer"},"finish_reason":"stop"}],"usage":{"prompt_tokens":3,"completion_tokens":2,"total_tokens":5}}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseXAI("grok", "xai-test-key", "grok-test", new XAIOptions
        {
            Endpoint = new Uri("http://localhost:6060/v1"),
            Transport = http
        }).Default("grok").Build();

        var response = await ai.GenerateAsync("Hello");

        Assert.Equal("xai fixture answer", response.Text);
        var descriptor = ai.Models.Get("grok");
        Assert.Equal("xai", descriptor.Provider);
        Assert.Equal(ModelDestination.Local, descriptor.Destination);
        Assert.Equal(ModelCapabilities.Tools, descriptor.Capabilities & ModelCapabilities.Tools);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("/v1/chat/completions", request.Uri.AbsolutePath);
        Assert.Equal("Bearer xai-test-key", request.Authorization);
    }

    [Fact]
    public async Task OpenAICompatible_AuthIsOptionalButNeverSentToAnotherEndpoint()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"id":"chatcmpl-noauth","object":"chat.completion","created":1700000000,"model":"local-model","choices":[{"index":0,"message":{"role":"assistant","content":"ok"},"finish_reason":"stop"}]}
        """)));
        using var http = handler.CreateClient();
        await using var local = Synapse.Create().UseOpenAICompatible("local", new Uri("http://localhost:1235/v1"), "local-model",
            new OpenAICompatibleOptions { Transport = http }).Default("local").Build();
        _ = await local.AskAsync("Hello");
        Assert.Contains("Bearer", Assert.Single(handler.Requests).Authorization);
        Assert.DoesNotContain("test-key", Assert.Single(handler.Requests).Authorization);

        var keyedClient = new HttpClient(new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("{}"))));
        var other = Synapse.Create().UseOpenAICompatible("other", new Uri("https://api.example.invalid/v1"), "model",
            new OpenAICompatibleOptions { ApiKey = "only-for-other", Transport = keyedClient });
        _ = other.Default("other").Build();
        Assert.Empty(handler.Requests.Skip(1));
        keyedClient.Dispose();
    }
}
