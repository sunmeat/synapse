using System.Net;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Ollama;

namespace Sunmeat.Synapse.ProviderContractTests;

public sealed class OllamaContractTests
{
    private static OllamaOptions Options(HttpClient client, string? embeddingModel = null) => new()
    {
        Transport = client,
        EmbeddingModel = embeddingModel,
        Price = new TokenPrice(1m, 2m),
        EmbeddingPrice = new TokenPrice(0.5m, 0m)
    };

    [Fact]
    public async Task OllamaChat_PostsNativeShapePreservesUnicodeUsageAndLocalClassification()
    {
        using var handler = new FixtureTransport((request, _, _) =>
        {
            Assert.Equal("/api/chat", request.RequestUri!.AbsolutePath);
            return Task.FromResult(FixtureTransport.Json("""
            {"model":"test-model","created_at":"2026-12-15T10:00:00Z","message":{"role":"assistant","content":"Привіт, світ!"},"done":true,"done_reason":"stop","prompt_eval_count":5,"eval_count":2}
            """));
        });
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOllama("local", new Uri("http://localhost:11434"), "test-model", Options(http))
            .Default("local").Build();

        var result = await ai.GenerateAsync([new ChatMessage(ChatRole.System, "Be concise."), new ChatMessage(ChatRole.User, "Привіт")]);

        Assert.Equal("Привіт, світ!", result.Text);
        Assert.Equal(5, result.Usage.InputTokens);
        Assert.Equal(2, result.Usage.OutputTokens);
        Assert.Null(result.Usage.TotalTokens);
        Assert.Equal(ChatFinishReason.Stop, result.Response.FinishReason);
        Assert.Equal(ModelDestination.Local, ai.Models.Get("local").Destination);
        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        Assert.Equal("test-model", body.GetProperty("model").GetString());
        Assert.False(body.GetProperty("stream").GetBoolean());
        Assert.Equal("system", body.GetProperty("messages")[0].GetProperty("role").GetString());
        Assert.Equal("Привіт", body.GetProperty("messages")[1].GetProperty("content").GetString());
    }

    [Fact]
    public async Task OllamaStream_ParsesNdjsonAndFinalUsage()
    {
        const string ndjson =
            "{\"model\":\"test-model\",\"message\":{\"role\":\"assistant\",\"content\":\"При\"},\"done\":false}\n" +
            "{\"model\":\"test-model\",\"message\":{\"role\":\"assistant\",\"content\":\"віт\"},\"done\":false}\n" +
            "{\"model\":\"test-model\",\"message\":{\"role\":\"assistant\",\"content\":\"\"},\"done\":true,\"done_reason\":\"stop\",\"prompt_eval_count\":4,\"eval_count\":2}\n";
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Ndjson(ndjson)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOllama("local", new Uri("http://localhost:11434"), "test-model", Options(http))
            .Default("local").Build();

        var updates = await ProviderTestSupport.CollectAsync(new(), () => Task.FromResult(ai.StreamAsync("Привіт")));

        Assert.Equal("Привіт", string.Concat(updates.Where(update => !update.IsFinal).Select(update => update.TextDelta)));
        var final = updates[^1];
        Assert.True(final.IsFinal);
        Assert.Equal(SynapseStatus.Success, final.Status);
        Assert.Equal(4, final.Usage?.InputTokens);
        Assert.Equal(2, final.Usage?.OutputTokens);
        Assert.Equal(UsageSource.Reported, final.Usage?.Source);
        Assert.True(FixtureTransport.ParseBody(Assert.Single(handler.Requests)).GetProperty("stream").GetBoolean());
    }

    [Fact]
    public async Task OllamaTools_RequestsDeclarationsAndMapsNativeToolCalls()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"model":"test-model","message":{"role":"assistant","content":"","tool_calls":[{"id":"native-call-1","function":{"name":"echo","arguments":{"value":"hi"}}}]},"done":true,"done_reason":"stop","prompt_eval_count":8,"eval_count":3}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOllama("local", new Uri("http://localhost:11434"), "test-model", Options(http))
            .Default("local").Build();
        var function = AIFunctionFactory.Create((string value) => value, "echo");

        var result = await ai.GenerateAsync("Call echo.", new SynapseRequestOptions { Tools = [function] });

        var call = Assert.Single(result.Response.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>());
        Assert.Equal("native-call-1", call.CallId);
        Assert.Equal("echo", call.Name);
        Assert.Equal("hi", call.Arguments!["value"]?.ToString());
        Assert.Equal(ChatFinishReason.ToolCalls, result.Response.FinishReason);
        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        var tool = body.GetProperty("tools")[0];
        Assert.Equal("function", tool.GetProperty("type").GetString());
        Assert.Equal("echo", tool.GetProperty("function").GetProperty("name").GetString());
        Assert.Equal("object", tool.GetProperty("function").GetProperty("parameters").GetProperty("type").GetString());
    }

    [Fact]
    public async Task OllamaStructuredOutput_UsesNativeFormatSchemaAndValidatesLocally()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"model":"test-model","message":{"role":"assistant","content":"{\"name\":\"Notebook\",\"price\":12.5,\"currency\":\"EUR\"}"},"done":true,"done_reason":"stop","prompt_eval_count":20,"eval_count":10}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOllama("local", new Uri("http://localhost:11434"), "test-model", Options(http))
            .Default("local").Build();

        var product = await ai.AskAsync<Product>("Extract the product.");

        Assert.Equal("Notebook", product.Name);
        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        Assert.True(body.TryGetProperty("format", out var format));
        Assert.Equal(JsonValueKind.Object, format.ValueKind);
        Assert.Contains("price", format.GetRawText());
    }

    [Fact]
    public async Task OllamaEmbeddings_UseConfiguredModelAndPreserveBatchOrder()
    {
        using var handler = new FixtureTransport((request, _, _) =>
        {
            Assert.Equal("/api/embed", request.RequestUri!.AbsolutePath);
            return Task.FromResult(FixtureTransport.Json("""
            {"model":"embed-model","embeddings":[[1.0,2.0],[3.0,4.0]],"prompt_eval_count":3}
            """));
        });
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOllama("local", new Uri("http://localhost:11434"), "test-model", Options(http, "embed-model"))
            .Default("local").Build();

        var result = await ai.EmbedAsync(["first", "second"]);

        Assert.Equal(new[] { 1f, 2f }, result[0].Vector.ToArray());
        Assert.Equal(new[] { 3f, 4f }, result[1].Vector.ToArray());
        Assert.Equal(3, result.Usage?.InputTokenCount);
        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        Assert.Equal("embed-model", body.GetProperty("model").GetString());
        Assert.Equal(2, body.GetProperty("input").GetArrayLength());
    }

    [Fact]
    public async Task OllamaHttpError_IsSanitizedAndDoesNotExposeEndpointBody()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json(
            "secret prompt and api key material", HttpStatusCode.Unauthorized)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOllama("local", new Uri("http://localhost:11434"), "test-model", Options(http))
            .Default("local").Build();

        var error = await Assert.ThrowsAsync<SynapseException>(() => ai.AskAsync("confidential prompt"));

        Assert.Equal(FailureKind.Authentication, error.Kind);
        Assert.Equal(401, error.StatusCode);
        Assert.DoesNotContain("secret prompt", error.ToString());
        Assert.DoesNotContain("confidential prompt", error.ToString());
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task OllamaPrematureStreamEnd_BecomesPartialStreamAfterVisibleOutput()
    {
        const string ndjson = "{\"model\":\"test-model\",\"message\":{\"role\":\"assistant\",\"content\":\"partial\"},\"done\":false}\n";
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Ndjson(ndjson)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOllama("local", new Uri("http://localhost:11434"), "test-model", Options(http))
            .Default("local").Build();
        await using var enumerator = ai.StreamAsync("Hello").GetAsyncEnumerator();

        Assert.True(await enumerator.MoveNextAsync());
        Assert.Equal("partial", enumerator.Current.TextDelta);
        var error = await Assert.ThrowsAsync<SynapseException>(() => enumerator.MoveNextAsync().AsTask());
        Assert.Equal(FailureKind.PartialStream, error.Kind);
    }

    [Theory]
    [InlineData("http://example.com:11434", false)]
    [InlineData("https://example.com:11434", true)]
    [InlineData("http://user:pass@localhost:11434", false)]
    public async Task OllamaEndpointValidation_AllowsHttpsOrExplicitLoopbackHttp(string endpoint, bool accepted)
    {
        using var http = new HttpClient(new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("{}"))));
        if (accepted)
        {
            await using var ai = Synapse.Create().UseOllama("remote", new Uri(endpoint), "model", Options(http)).Default("remote").Build();
            Assert.Equal("ollama", ai.Models.Get("remote").Provider);
            Assert.Equal("remote", ai.Models.Get("remote").Alias);
            Assert.Equal(endpoint.StartsWith("https", StringComparison.Ordinal) ? ModelDestination.Remote : ModelDestination.Local,
                ai.Models.Get("remote").Destination);
        }
        else
        {
            Assert.Throws<ArgumentException>(() => Synapse.Create().UseOllama("bad", new Uri(endpoint), "model", Options(http)));
        }
    }
}
