using System.Net;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Google;

namespace Sunmeat.Synapse.ProviderContractTests;

public sealed class GoogleContractTests
{
    private static GoogleGenAIOptions Options(HttpClient client, string? embeddingModel = null, int? dimensions = null) => new()
    {
        Endpoint = new Uri("http://localhost:8080"),
        Transport = client,
        EmbeddingModel = embeddingModel,
        EmbeddingDimensions = dimensions,
        Price = new TokenPrice(1m, 2m),
        EmbeddingPrice = new TokenPrice(0.5m, 0m)
    };

    private const string ChatResponseJson = """
    {"candidates":[{"content":{"role":"model","parts":[{"text":"Привіт, світ!"}]},"finishReason":"STOP","index":0}],"usageMetadata":{"promptTokenCount":5,"candidatesTokenCount":2,"totalTokenCount":7},"modelVersion":"gemini-test-2026"}
    """;

    [Fact]
    public async Task GeminiChat_MapsContentsSystemInstructionAndUsage()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json(ChatResponseJson)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseGemini("gemini", "test-key", "gemini-test", Options(http)).Default("gemini").Build();

        var result = await ai.GenerateAsync([
            new ChatMessage(ChatRole.System, "Be concise."),
            new ChatMessage(ChatRole.User, "Привіт")
        ]);

        Assert.Equal("Привіт, світ!", result.Text);
        Assert.Equal(5, result.Usage.InputTokens);
        Assert.Equal(2, result.Usage.OutputTokens);
        Assert.Equal(7, result.Usage.TotalTokens);
        Assert.Equal(ChatFinishReason.Stop, result.Response.FinishReason);
        var request = Assert.Single(handler.Requests);
        Assert.Contains("/gemini-test:generateContent", request.Uri.AbsolutePath);
        Assert.DoesNotContain("models/models", request.Uri.AbsolutePath);
        var body = FixtureTransport.ParseBody(request);
        Assert.Equal("Be concise.", body.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.Equal("user", body.GetProperty("contents")[0].GetProperty("role").GetString());
        Assert.Equal("Привіт", body.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.Equal(ModelDestination.Local, ai.Models.Get("gemini").Destination);
        Assert.Equal("gemini", ai.Models.Get("gemini").Provider);

        Assert.True(request.Headers.TryGetValue("x-goog-api-key", out var key) && key == "test-key"
            || request.Uri.Query.Contains("key=test-key", StringComparison.Ordinal),
            string.Join(";", request.Headers.Select(pair => pair.Key + "=" + pair.Value)) + " URL=" + request.Uri);
    }

    [Fact]
    public async Task GeminiStream_MapsDeltasAndFinalUsage()
    {
        const string sse =
            "data: {\"candidates\":[{\"content\":{\"role\":\"model\",\"parts\":[{\"text\":\"one\"}]},\"index\":0}],\"modelVersion\":\"gemini-test\"}\r\n\r\n" +
            "data: {\"candidates\":[{\"content\":{\"role\":\"model\",\"parts\":[{\"text\":\" two\"}]},\"finishReason\":\"STOP\",\"index\":0}],\"usageMetadata\":{\"promptTokenCount\":4,\"candidatesTokenCount\":2,\"totalTokenCount\":6},\"modelVersion\":\"gemini-test\"}\r\n\r\n";
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Sse(sse)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseGemini("gemini", "test-key", "gemini-test", Options(http)).Default("gemini").Build();

        var updates = await ProviderTestSupport.CollectAsync(new(), () => Task.FromResult(ai.StreamAsync("Hello")));

        Assert.Equal("one two", string.Concat(updates.Where(update => !update.IsFinal).Select(update => update.TextDelta)));
        var final = updates[^1];
        Assert.True(final.IsFinal);
        Assert.Equal(SynapseStatus.Success, final.Status);
        Assert.Equal(ChatFinishReason.Stop, final.FinishReason);
        Assert.Equal(4, final.Usage?.InputTokens);
        Assert.Equal(2, final.Usage?.OutputTokens);
        var request = Assert.Single(handler.Requests);
        Assert.Contains(":streamGenerateContent", request.Uri.AbsolutePath);
        Assert.Contains("alt=sse", request.Uri.Query);
    }

    [Fact]
    public async Task GeminiTools_MapFunctionDeclarationsAndFunctionCalls()
    {
        const string toolResponse = """
        {"candidates":[{"content":{"role":"model","parts":[{"functionCall":{"name":"echo","args":{"value":"hi"}}}]},"finishReason":"STOP","index":0}],"usageMetadata":{"promptTokenCount":8,"candidatesTokenCount":3,"totalTokenCount":11},"modelVersion":"gemini-test"}
        """;
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json(toolResponse)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseGemini("gemini", "test-key", "gemini-test", Options(http)).Default("gemini").Build();
        var function = AIFunctionFactory.Create((string value) => value, "echo");

        var result = await ai.GenerateAsync("Call echo.", new SynapseRequestOptions { Tools = [function] });

        var call = Assert.Single(result.Response.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>());
        Assert.Equal("echo", call.Name);
        Assert.Equal("hi", call.Arguments!["value"]?.ToString());
        Assert.False(string.IsNullOrWhiteSpace(call.CallId));
        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        var declaration = body.GetProperty("tools")[0].GetProperty("functionDeclarations")[0];
        Assert.Equal("echo", declaration.GetProperty("name").GetString());
        Assert.True(declaration.TryGetProperty("parameters", out _) || declaration.TryGetProperty("parametersJsonSchema", out _),
            declaration.GetRawText());
    }

    [Fact]
    public async Task GeminiStructuredOutput_MapsSchemaWhenFilenameUsesNativeConfig()
    {
        const string jsonResponse = """
        {"candidates":[{"content":{"role":"model","parts":[{"text":"{\"name\":\"Notebook\",\"price\":12.5,\"currency\":\"EUR\"}"}]},"finishReason":"STOP","index":0}],"usageMetadata":{"promptTokenCount":20,"candidatesTokenCount":10,"totalTokenCount":30},"modelVersion":"gemini-test"}
        """;
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json(jsonResponse)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseGemini("gemini", "test-key", "gemini-test", Options(http)).Default("gemini").Build();

        var product = await ai.AskAsync<Product>("Extract.");

        Assert.Equal("Notebook", product.Name);
        var config = FixtureTransport.ParseBody(Assert.Single(handler.Requests)).GetProperty("generationConfig");
        Assert.Equal("application/json", config.GetProperty("responseMimeType").GetString());
        Assert.True(config.TryGetProperty("responseSchema", out _) || config.TryGetProperty("responseJsonSchema", out _));
    }

    [Fact]
    public async Task GeminiEmbeddings_MapBatchAndPreserveOrderAndUsage()
    {
        using var handler = new FixtureTransport((request, _, _) =>
        {
            if (request.RequestUri!.AbsolutePath.Contains(":embedContent", StringComparison.Ordinal))
            {
                return Task.FromResult(FixtureTransport.Json("""
                {"embedding":{"values":[1.0,2.0]},"usageMetadata":{"promptTokenCount":1,"totalTokenCount":1}}
                """));
            }

            return Task.FromResult(FixtureTransport.Json("""
            {"embeddings":[{"values":[1.0,2.0]},{"values":[3.0,4.0]}],"usageMetadata":{"promptTokenCount":3,"totalTokenCount":3}}
            """));
        });
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseGemini("gemini", "test-key", "gemini-test", Options(http, "embed-model", 64)).Default("gemini").Build();

        var result = await ai.EmbedAsync(["first", "second"]);

        Assert.Equal(new[] { 1f, 2f }, result[0].Vector.ToArray());
        Assert.Equal(new[] { 3f, 4f }, result[1].Vector.ToArray());
        Assert.True(handler.Requests.Count >= 1);
        var body = FixtureTransport.ParseBody(handler.Requests[0]);
        Assert.Contains("embed-model", body.GetRawText());
        Assert.Contains("64", body.GetRawText());
    }

    [Fact]
    public async Task GeminiHttpError_IsClassifiedWithoutExposingBodyOrKey()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"error":{"code":401,"message":"secret key and prompt leaked","status":"UNAUTHENTICATED"}}
        """, HttpStatusCode.Unauthorized)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseGemini("gemini", "super-secret-key", "gemini-test", Options(http)).Default("gemini").Build();

        var error = await Assert.ThrowsAsync<SynapseException>(() => ai.AskAsync("confidential prompt"));

        Assert.Equal(FailureKind.Authentication, error.Kind);
        Assert.Equal(401, error.StatusCode);
        Assert.DoesNotContain("super-secret-key", error.ToString());
        Assert.DoesNotContain("confidential prompt", error.ToString());
        Assert.DoesNotContain("leaked", error.ToString());
        Assert.Single(handler.Requests);
    }
}
