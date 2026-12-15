using System.Net;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Anthropic;

namespace Sunmeat.Synapse.ProviderContractTests;

public sealed class AnthropicContractTests
{
    private static AnthropicOptions Options(HttpClient client) => new()
    {
        Endpoint = new Uri("http://localhost:7070"),
        Transport = client,
        Price = new TokenPrice(1m, 2m)
    };

    [Fact]
    public async Task AnthropicChat_MapsSystemMessagesAndUnicode()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"id":"msg_1","type":"message","role":"assistant","model":"claude-test-2026","content":[{"type":"text","text":"Привіт, світ!"}],"stop_reason":"end_turn","stop_sequence":null,"usage":{"input_tokens":5,"output_tokens":2}}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseAnthropic("claude", "test-key", "claude-test", Options(http)).Default("claude").Build();

        var result = await ai.GenerateAsync([
            new ChatMessage(ChatRole.System, "Be concise."),
            new ChatMessage(ChatRole.User, "Привіт")
        ]);

        Assert.Equal("Привіт, світ!", result.Text);
        Assert.Equal("claude-test-2026", result.ActualModelId);
        Assert.Equal(5, result.Usage.InputTokens);
        Assert.Equal(2, result.Usage.OutputTokens);
        Assert.Equal(ChatFinishReason.Stop, result.Response.FinishReason);
        var request = Assert.Single(handler.Requests);
        Assert.EndsWith("/v1/messages", request.Uri.AbsolutePath, StringComparison.Ordinal);
        Assert.True(request.Headers.ContainsKey("x-api-key") || request.Authorization?.Contains("test-key", StringComparison.Ordinal) == true,
            string.Join(";", request.Headers.Select(pair => pair.Key + "=" + pair.Value)) + " AUTH=" + request.Authorization);
        Assert.NotNull(request.Headers.GetValueOrDefault("anthropic-version"));
        var body = FixtureTransport.ParseBody(request);
        Assert.Equal("claude-test", body.GetProperty("model").GetString());
        Assert.Equal("Be concise.", ReadSystemText(body));
        Assert.Single(body.GetProperty("messages").EnumerateArray());
        Assert.Equal("Привіт", body.GetProperty("messages")[0].GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Equal(ModelDestination.Local, ai.Models.Get("claude").Destination);
        Assert.Equal(ModelCapabilities.None, ai.Models.Get("claude").Capabilities & ModelCapabilities.Embeddings);
    }

    [Fact]
    public async Task AnthropicStream_MapsTextDeltasStopReasonAndUsage()
    {
        const string sse =
            "event: message_start\n" +
            "data: {\"type\":\"message_start\",\"message\":{\"id\":\"msg_1\",\"type\":\"message\",\"role\":\"assistant\",\"model\":\"claude-test\",\"content\":[],\"stop_reason\":null,\"stop_sequence\":null,\"usage\":{\"input_tokens\":5,\"output_tokens\":0}}}\n\n" +
            "event: content_block_start\n" +
            "data: {\"type\":\"content_block_start\",\"index\":0,\"content_block\":{\"type\":\"text\",\"text\":\"\"}}\n\n" +
            "event: content_block_delta\n" +
            "data: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"one\"}}\n\n" +
            "event: content_block_delta\n" +
            "data: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\" two\"}}\n\n" +
            "event: content_block_stop\n" +
            "data: {\"type\":\"content_block_stop\",\"index\":0}\n\n" +
            "event: message_delta\n" +
            "data: {\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"end_turn\",\"stop_sequence\":null},\"usage\":{\"output_tokens\":2}}\n\n" +
            "event: message_stop\n" +
            "data: {\"type\":\"message_stop\"}\n\n";
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Sse(sse)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseAnthropic("claude", "test-key", "claude-test", Options(http)).Default("claude").Build();

        var updates = await ProviderTestSupport.CollectAsync(new(), () => Task.FromResult(ai.StreamAsync("Hello")));

        Assert.Equal("one two", string.Concat(updates.Where(update => !update.IsFinal).Select(update => update.TextDelta)));
        var final = updates[^1];
        Assert.True(final.IsFinal);
        Assert.Equal(SynapseStatus.Success, final.Status);
        Assert.Equal(ChatFinishReason.Stop, final.FinishReason);
        Assert.Equal(5, final.Usage?.InputTokens);
        Assert.Equal(2, final.Usage?.OutputTokens);
        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        Assert.True(body.GetProperty("stream").GetBoolean());
    }

    [Fact]
    public async Task AnthropicTools_MapInputSchemaAndToolUseBlocks()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"id":"msg_tool","type":"message","role":"assistant","model":"claude-test","content":[{"type":"text","text":"Checking."},{"type":"tool_use","id":"toolu_abc","name":"echo","input":{"value":"hi"}}],"stop_reason":"tool_use","stop_sequence":null,"usage":{"input_tokens":8,"output_tokens":3}}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseAnthropic("claude", "test-key", "claude-test", Options(http)).Default("claude").Build();
        var function = AIFunctionFactory.Create((string value) => value, "echo");

        var result = await ai.GenerateAsync("Call echo.", new SynapseRequestOptions { Tools = [function] });

        Assert.Equal("Checking.", result.Text);
        var call = Assert.Single(result.Response.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>());
        Assert.Equal("toolu_abc", call.CallId);
        Assert.Equal("echo", call.Name);
        Assert.Equal("hi", call.Arguments!["value"]?.ToString());
        Assert.Equal(ChatFinishReason.ToolCalls, result.Response.FinishReason);
        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        var tool = body.GetProperty("tools")[0];
        Assert.Equal("echo", tool.GetProperty("name").GetString());
        Assert.Equal("object", tool.GetProperty("input_schema").GetProperty("type").GetString());
    }

    [Fact]
    public async Task AnthropicStructuredOutput_RequiresExplicitNonNativeMode()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"id":"msg_json","type":"message","role":"assistant","model":"claude-test","content":[{"type":"text","text":"{\"name\":\"Notebook\",\"price\":12.5,\"currency\":\"EUR\"}"}],"stop_reason":"end_turn","stop_sequence":null,"usage":{"input_tokens":20,"output_tokens":10}}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseAnthropic("claude", "test-key", "claude-test", Options(http)).Default("claude").Build();

        var strict = await Assert.ThrowsAsync<SynapseException>(() => ai.AskAsync<Product>("Extract."));
        Assert.Equal(FailureKind.CapabilityUnsupported, strict.Kind);
        Assert.Empty(handler.Requests);

        var result = await ai.GenerateStructuredAsync<Product>("Extract.", new SynapseRequestOptions
        {
            StructuredOutput = new StructuredOutputOptions { Mode = StructuredOutputMode.PromptOnly }
        });
        Assert.Equal("Notebook", result.Value.Name);
        Assert.Equal(StructuredOutputMode.PromptOnly, result.Mode);
        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        Assert.Contains("JSON Schema", ReadSystemText(body));
    }

    private static string ReadSystemText(JsonElement body)
    {
        var system = body.GetProperty("system");
        return system.ValueKind == JsonValueKind.String
            ? system.GetString()!
            : string.Concat(system.EnumerateArray().Select(block => block.GetProperty("text").GetString()));
    }

    [Fact]
    public async Task AnthropicHttpError_IsClassifiedWithoutLeakingProviderBody()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"type":"error","error":{"type":"authentication_error","message":"secret key and prompt leaked"}}
        """, HttpStatusCode.Unauthorized)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseAnthropic("claude", "super-secret", "claude-test", Options(http)).Default("claude").Build();

        var error = await Assert.ThrowsAsync<SynapseException>(() => ai.AskAsync("confidential prompt"));

        Assert.Equal(FailureKind.Authentication, error.Kind);
        Assert.Equal(401, error.StatusCode);
        Assert.DoesNotContain("super-secret", error.ToString());
        Assert.DoesNotContain("confidential prompt", error.ToString());
        Assert.DoesNotContain("leaked", error.ToString());
        Assert.Single(handler.Requests);
    }
}
