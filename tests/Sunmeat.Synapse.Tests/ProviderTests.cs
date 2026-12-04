using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse.Tests;

public sealed class ProviderTests
{
    [Theory]
    [InlineData("openai", "/v1/chat/completions", """{"choices":[{"message":{"content":"Привіт"},"finish_reason":"stop"}],"usage":{"prompt_tokens":5,"completion_tokens":2}}""")]
    [InlineData("anthropic", "/v1/messages", """{"content":[{"type":"text","text":"Привіт"}],"stop_reason":"end_turn","usage":{"input_tokens":5,"output_tokens":2}}""")]
    [InlineData("gemini", "/v1beta/models/test-model:generateContent", """{"candidates":[{"content":{"parts":[{"text":"Привіт"}]},"finishReason":"STOP"}],"usageMetadata":{"promptTokenCount":5,"candidatesTokenCount":2}}""")]
    [InlineData("ollama", "/api/chat", """{"message":{"content":"Привіт"},"done":true,"done_reason":"stop","prompt_eval_count":5,"eval_count":2}""")]
    [InlineData("compatible", "/compat/v1/chat/completions", """{"choices":[{"message":{"content":"Привіт"},"finish_reason":"stop"}],"usage":{"prompt_tokens":5,"completion_tokens":2}}""")]
    public async Task TextProvidersPreserveTextAndUsage(string protocol, string path, string responseJson)
    {
        using var transport = Fixture(async (request, token) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(path, request.RequestUri!.AbsolutePath);
            Assert.Contains("Вітаю", await ReadUserText(request, token));
            if (protocol is "openai" or "compatible")
            {
                Assert.Equal("test-key", request.Headers.Authorization?.Parameter);
            }
            else if (protocol is "anthropic" or "gemini")
            {
                Assert.Equal("test-key", request.Headers.GetValues(protocol == "anthropic" ? "x-api-key" : "x-goog-api-key").Single());
                Assert.Equal("", request.RequestUri.Query);
            }
            else
            {
                Assert.Null(request.Headers.Authorization);
            }

            return Response(responseJson);
        });
        using var ai = Configure(protocol, transport);
        var result = await ai.ChatAsync([new(ChatRole.User, "Вітаю")]);
        Assert.Equal("Привіт", result.Response.Text);
        Assert.Equal(ChatFinishReason.Stop, result.Response.FinishReason);
        Assert.Equal(5, result.Response.Usage?.InputTokenCount);
        Assert.Equal(2, result.Response.Usage?.OutputTokenCount);
    }

    [Theory]
    [InlineData("openai", "data: {\"choices\":[{\"delta\":{\"content\":\"one\"}}]}\r\n\r\ndata: [DONE]\r\n\r\n")]
    [InlineData("anthropic", "event: content_block_delta\ndata: {\"type\":\"content_block_delta\",\ndata: \"delta\":{\"text\":\"one\"}}\n\ndata: {\"type\":\"message_stop\"}\n\n")]
    [InlineData("gemini", "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"one\"}]},\"finishReason\":\"STOP\"}]}\n\n")]
    [InlineData("ollama", "{\"message\":{\"content\":\"one\"},\"done\":false}\n{\"done\":true,\"done_reason\":\"stop\"}\n")]
    public async Task StreamingPreservesText(string protocol, string response)
    {
        using var transport = Fixture((_, _) => Task.FromResult(Response(response)));
        using var ai = Configure(protocol, transport);
        var output = new StringBuilder();
        await foreach (var update in ai.StreamAsync([new(ChatRole.User, "hello")]))
        {
            output.Append(update.Text);
        }

        Assert.Equal("one", output.ToString());
    }

    [Theory]
    [InlineData("openai", "/v1/embeddings", """{"data":[{"index":1,"embedding":[3,4]},{"index":0,"embedding":[1,2]}],"usage":{"prompt_tokens":3,"total_tokens":3}}""")]
    [InlineData("ollama", "/api/embed", """{"embeddings":[[1,2],[3,4]],"prompt_eval_count":3}""")]
    public async Task EmbeddingsStayInInputOrder(string protocol, string path, string payload)
    {
        using var transport = Fixture((request, _) =>
        {
            Assert.Equal(path, request.RequestUri!.AbsolutePath);
            return Task.FromResult(Response(payload));
        });
        using var ai = Configure(protocol, transport);
        var output = await ai.EmbedAsync(["first", "second"]);
        Assert.Equal(new[] { 1f, 2f }, output[0].Vector.ToArray());
        Assert.Equal(new[] { 3f, 4f }, output[1].Vector.ToArray());
        Assert.Equal(3, output.Usage?.InputTokenCount);
    }

    [Fact]
    public async Task ErrorDoesNotEchoProviderBodyOrCredential()
    {
        using var transport = Fixture((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("test-key confidential prompt")
        }));
        using var ai = Configure("openai", transport);
        var exception = await Assert.ThrowsAsync<SynapseException>(() => ai.AskAsync("confidential prompt"));
        Assert.Equal(FailureKind.Authentication, exception.Kind);
        Assert.Equal(401, exception.StatusCode);
        Assert.DoesNotContain("test-key", exception.ToString());
        Assert.DoesNotContain("confidential prompt", exception.ToString());
        Assert.Throws<ArgumentException>(() => Synapse.Create().UseOpenAICompatible("remote", new("http://example.org/v1"), "model"));
        Assert.Throws<ArgumentException>(() => Synapse.Create().UseOpenAICompatible("remote", new("https://user:pass@example.org/v1"), "model"));
    }

    [Fact]
    public async Task PartialStreamNeverFallsBack()
    {
        int fallbackCalls = 0;
        using var primary = Fixture((_, _) => Task.FromResult(Response("data: {\"choices\":[{\"delta\":{\"content\":\"fragment\"}}]}\n\n")));
        using var fallback = Fixture((_, _) =>
        {
            Interlocked.Increment(ref fallbackCalls);
            return Task.FromResult(Response("data: [DONE]\n\n"));
        });
        using var ai = Synapse.Create().UseOpenAI("first", "test-key", "model", transport: primary)
            .UseOpenAI("second", "test-key", "model", transport: fallback).Default("first").Build();
        await using var stream = ai.StreamAsync([new(ChatRole.User, "input")], new() { FallbackModels = ["second"] }).GetAsyncEnumerator();
        Assert.True(await stream.MoveNextAsync());
        Assert.Equal("fragment", stream.Current.Text);
        var exception = await Assert.ThrowsAsync<SynapseException>(() => stream.MoveNextAsync().AsTask());
        Assert.Equal(FailureKind.InvalidResponse, exception.Kind);
        Assert.Equal(0, fallbackCalls);
    }

    private static async Task<string> ReadUserText(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        var root = body.RootElement;
        return root.TryGetProperty("messages", out var array) ? array[0].GetProperty("content").GetString()!
            : root.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString()!;
    }

    private static SynapseClient Configure(string protocol, HttpClient transport)
    {
        var builder = Synapse.Create();
        return (protocol switch
        {
            "openai" => builder.UseOpenAI("model", "test-key", "test-model", "embed-model", transport: transport),
            "anthropic" => builder.UseAnthropic("model", "test-key", "test-model", transport: transport),
            "gemini" => builder.UseGemini("model", "test-key", "test-model", transport: transport),
            "ollama" => builder.UseOllama("model", new("http://localhost:11434"), "test-model", "embed-model", transport),
            _ => builder.UseOpenAICompatible("model", new("https://example.invalid/compat/v1"), "test-model", "test-key", transport: transport)
        }).Build();
    }

    private static HttpClient Fixture(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> execute) =>
        new(new FixtureHandler(execute));

    private static HttpResponseMessage Response(string content) =>
        new(HttpStatusCode.OK) { Content = new StringContent(content) };

    private sealed class FixtureHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> execute) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            execute(request, cancellationToken);
    }
}
