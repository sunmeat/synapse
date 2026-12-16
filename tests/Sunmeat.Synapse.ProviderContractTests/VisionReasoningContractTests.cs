using System.Net;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Anthropic;
using Sunmeat.Synapse.Google;
using Sunmeat.Synapse.Ollama;
using Sunmeat.Synapse.OpenAI;
using Sunmeat.Synapse.XAI;

namespace Sunmeat.Synapse.ProviderContractTests;

public sealed class VisionReasoningContractTests
{
    private static readonly byte[] TinyPng = [137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3, 4];

    private static ChatMessage ImageMessage(string prompt) =>
        new(ChatRole.User, [new TextContent(prompt), new DataContent(TinyPng, "image/png")]);

    [Fact]
    public async Task OpenAI_VisionImageAndReasoningEffortAreForwardedAndReasoningIsNormalized()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"id":"chatcmpl-r","object":"chat.completion","created":1700000000,"model":"test-model","choices":[{"index":0,"message":{"role":"assistant","content":"I see it","reasoning_content":"step by step"},"finish_reason":"stop"}],"usage":{"prompt_tokens":5,"completion_tokens":2,"total_tokens":7,"completion_tokens_details":{"reasoning_tokens":1}}}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOpenAI("primary", "test-key", "test-model", new OpenAIOptions
        {
            Endpoint = new Uri("http://localhost:5055/v1"),
            Transport = http
        }).Default("primary").Build();
        Assert.True(ai.Models.Get("primary").Capabilities.HasFlag(ModelCapabilities.Vision));
        Assert.True(ai.Models.Get("primary").Capabilities.HasFlag(ModelCapabilities.Reasoning));

        var result = await ai.GenerateAsync([ImageMessage("Describe this image")], chatOptions: new ChatOptions
        {
            Reasoning = new ReasoningOptions { Effort = ReasoningEffort.High }
        });

        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        var content = body.GetProperty("messages")[0].GetProperty("content");
        Assert.Contains(content.EnumerateArray(), part =>
            part.GetProperty("type").GetString() == "image_url"
            && part.GetProperty("image_url").GetProperty("url").GetString()!.StartsWith("data:image/png;base64,", StringComparison.Ordinal));
        Assert.Contains(content.EnumerateArray(), part => part.GetProperty("type").GetString() == "text");
        Assert.Equal("high", body.GetProperty("reasoning_effort").GetString());
        Assert.Contains(result.Response.Messages.SelectMany(message => message.Contents), part => part is TextReasoningContent);
        Assert.Equal("I see it", result.Text);
        Assert.Equal(1, result.Usage.ReasoningTokens);
    }

    [Fact]
    public async Task Anthropic_VisionImageBlockAndThinkingAreMapped()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"id":"msg_r","type":"message","role":"assistant","model":"claude-test","content":[{"type":"thinking","thinking":"reasoning text","signature":"sig"},{"type":"text","text":"I see it"}],"stop_reason":"end_turn","stop_sequence":null,"usage":{"input_tokens":5,"output_tokens":2,"cache_read_input_tokens":1}}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseAnthropic("claude", "test-key", "claude-test", new AnthropicOptions
        {
            Endpoint = new Uri("http://localhost:7070"),
            Transport = http
        }).Default("claude").Build();
        Assert.True(ai.Models.Get("claude").Capabilities.HasFlag(ModelCapabilities.Vision));
        Assert.True(ai.Models.Get("claude").Capabilities.HasFlag(ModelCapabilities.Reasoning));

        var result = await ai.GenerateAsync([ImageMessage("Describe this image")]);
        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        var blocks = body.GetProperty("messages")[0].GetProperty("content").EnumerateArray().ToArray();
        Assert.Contains(blocks, block => block.GetProperty("type").GetString() == "image"
            && block.GetProperty("source").GetProperty("type").GetString() == "base64"
            && block.GetProperty("source").GetProperty("media_type").GetString() == "image/png"
            && block.GetProperty("source").GetProperty("data").GetString() == Convert.ToBase64String(TinyPng));
        Assert.Contains(blocks, block => block.GetProperty("type").GetString() == "text");
        Assert.Contains(result.Response.Messages.SelectMany(message => message.Contents), part => part is TextReasoningContent);
        Assert.Equal("I see it", result.Text);
        Assert.Equal(1, result.Usage.CachedInputTokens);
    }

    [Fact]
    public async Task Gemini_VisionInlineDataAndThoughtAreMapped()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"candidates":[{"content":{"role":"model","parts":[{"text":"reasoning text","thought":true},{"text":"I see it"}]},"finishReason":"STOP","index":0}],"usageMetadata":{"promptTokenCount":5,"candidatesTokenCount":2,"totalTokenCount":7,"cachedContentTokenCount":1,"thoughtsTokenCount":1},"modelVersion":"gemini-test"}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseGemini("gemini", "test-key", "gemini-test", new GoogleGenAIOptions
        {
            Endpoint = new Uri("http://localhost:8080"),
            Transport = http
        }).Default("gemini").Build();
        Assert.True(ai.Models.Get("gemini").Capabilities.HasFlag(ModelCapabilities.Vision));
        Assert.True(ai.Models.Get("gemini").Capabilities.HasFlag(ModelCapabilities.Reasoning));

        var result = await ai.GenerateAsync([ImageMessage("Describe this image")], chatOptions: new ChatOptions
        {
            Reasoning = new ReasoningOptions { Effort = ReasoningEffort.Medium }
        });
        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        var parts = body.GetProperty("contents")[0].GetProperty("parts").EnumerateArray().ToArray();
        Assert.Contains(parts, part => part.TryGetProperty("inlineData", out var inline)
            && inline.GetProperty("mimeType").GetString() == "image/png"
            && inline.GetProperty("data").GetString() == Convert.ToBase64String(TinyPng));
        Assert.Contains(result.Response.Messages.SelectMany(message => message.Contents), part => part is TextReasoningContent);
        Assert.Equal("I see it", result.Text);
        Assert.Equal(1, result.Usage.ReasoningTokens);
        Assert.Equal(1, result.Usage.CachedInputTokens);
    }

    [Fact]
    public async Task Ollama_VisionImagesAndThinkingResponseAreMapped()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"model":"test-model","created_at":"2026-12-15T10:00:00Z","message":{"role":"assistant","content":"I see it","thinking":"reasoning text"},"done":true,"done_reason":"stop","prompt_eval_count":5,"eval_count":2}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOllama("local", new Uri("http://localhost:11434"), "test-model",
            new OllamaOptions { Transport = http }).Default("local").Build();
        Assert.True(ai.Models.Get("local").Capabilities.HasFlag(ModelCapabilities.Vision));
        Assert.False(ai.Models.Get("local").Capabilities.HasFlag(ModelCapabilities.Reasoning));

        var result = await ai.GenerateAsync([ImageMessage("Describe this image")]);
        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        Assert.Equal(Convert.ToBase64String(TinyPng), body.GetProperty("messages")[0].GetProperty("images")[0].GetString());
        Assert.Contains(result.Response.Messages.SelectMany(message => message.Contents), part => part is TextReasoningContent);
        Assert.Equal("I see it", result.Text);
    }

    [Fact]
    public async Task XAIProfile_VisionReasoningCapabilitiesAndOpenAIShapeAreVerified()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("""
        {"id":"chatcmpl-x","object":"chat.completion","created":1700000000,"model":"grok-test","choices":[{"index":0,"message":{"role":"assistant","content":"I see it","reasoning_content":"step"},"finish_reason":"stop"}],"usage":{"prompt_tokens":5,"completion_tokens":2,"total_tokens":7,"completion_tokens_details":{"reasoning_tokens":1}}}
        """)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseXAI("grok", "test-key", "grok-test", new XAIOptions
        {
            Endpoint = new Uri("http://localhost:6060/v1"),
            Transport = http
        }).Default("grok").Build();
        var capabilities = ai.Models.Get("grok").Capabilities;
        Assert.True(capabilities.HasFlag(ModelCapabilities.Vision));
        Assert.True(capabilities.HasFlag(ModelCapabilities.Reasoning));

        var result = await ai.GenerateAsync([ImageMessage("Describe this image")], chatOptions: new ChatOptions
        {
            Reasoning = new ReasoningOptions { Effort = ReasoningEffort.Low }
        });
        var body = FixtureTransport.ParseBody(Assert.Single(handler.Requests));
        Assert.Contains(body.GetProperty("messages")[0].GetProperty("content").EnumerateArray(), part =>
            part.GetProperty("type").GetString() == "image_url");
        Assert.Equal("low", body.GetProperty("reasoning_effort").GetString());
        Assert.Contains(result.Response.Messages.SelectMany(message => message.Contents), part => part is TextReasoningContent);
        Assert.Equal(1, result.Usage.ReasoningTokens);
    }
}
