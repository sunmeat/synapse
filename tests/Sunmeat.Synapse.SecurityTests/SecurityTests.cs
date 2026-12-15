using System.Text.Json;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Ollama;
using Sunmeat.Synapse.OpenAI;
using Sunmeat.Synapse.OpenAICompatible;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.SecurityTests;

public sealed class SecurityTests
{
    [Theory]
    [InlineData("http://example.com/v1")]
    [InlineData("ftp://example.com/v1")]
    [InlineData("https://user:password@example.com/v1")]
    [InlineData("https://example.com/v1?key=secret")]
    [InlineData("https://example.com/v1#fragment")]
    [InlineData("/relative/path")]
    public void EndpointPolicy_RejectsInsecureOrCredentialBearingBaseUris(string value)
    {
        Uri? uri = Uri.TryCreate(value, UriKind.RelativeOrAbsolute, out var parsed) ? parsed : null;
        Assert.Throws<ArgumentException>(() => SynapseEndpointPolicy.ValidateBaseUri(uri!));
    }

    [Fact]
    public void EndpointPolicy_AllowsHttpsAndExplicitLoopbackHttpOnly()
    {
        Assert.Equal("https", SynapseEndpointPolicy.ValidateBaseUri(new Uri("https://api.example.com/v1")).Scheme);
        Assert.Equal("http", SynapseEndpointPolicy.ValidateBaseUri(new Uri("http://localhost:11434/")).Scheme);
        Assert.Equal("http", SynapseEndpointPolicy.ValidateBaseUri(new Uri("http://127.0.0.1:8080/v1")).Scheme);
        Assert.True(SynapseEndpointPolicy.IsLoopback(new Uri("http://[::1]:8080")));
        Assert.False(SynapseEndpointPolicy.IsLoopback(new Uri("https://api.example.com/v1")));
    }

    [Fact]
    public void ProviderConfiguration_RejectsAmbiguousEndpointsAndCredentials()
    {
        Assert.Throws<ArgumentException>(() => Synapse.Create().UseOpenAI("x", "key\ninjected", "model"));
        Assert.Throws<ArgumentException>(() => Synapse.Create().UseOpenAI("x", "key", "model",
            new OpenAIOptions { Endpoint = new Uri("http://api.example.com/v1") }));
        Assert.Throws<ArgumentException>(() => Synapse.Create().UseOllama("x", new Uri("http://localhost:11434/api/"), "model"));
        Assert.Throws<ArgumentException>(() => Synapse.Create().UseOllama("x", new Uri("http://example.com:11434"), "model"));
        Assert.Throws<ArgumentException>(() => Synapse.Create().UseOpenAICompatible("x", new Uri("http://localhost:1234/v1/v1"), "model"));
        Assert.Throws<ArgumentException>(() => Synapse.Create().UseOpenAICompatible("x", new Uri("https://example.com/chat/completions"), "model"));
    }

    [Fact]
    public async Task ModelDescriptors_DoNotContainOrSerializeCredentials()
    {
        const string secret = "sk-super-secret-canary";
        using var fakeTransport = new HttpClient(new ThrowingHandler());
        await using var ai = Synapse.Create().UseOpenAI("primary", secret, "model",
            new OpenAIOptions { Endpoint = new Uri("http://localhost:9999/v1"), Transport = fakeTransport }).Default("primary").Build();

        var json = JsonSerializer.Serialize(ai.Models.All);
        Assert.DoesNotContain(secret, json, StringComparison.Ordinal);
        Assert.DoesNotContain("apiKey", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secret, ai.Models.Get("primary").ToString(), StringComparison.Ordinal);
        Assert.Equal("http_500", SynapseErrorMapper.FromStatus(500, "fixture").ProviderErrorCode);
    }

    [Fact]
    public async Task ToolArguments_AreUntrustedAndInvalidArgumentsNeverReachApprovalOrDelegate()
    {
        var invocations = 0;
        var approvals = 0;
        var tool = AIFunctionFactory.Create((string path) =>
        {
            Interlocked.Increment(ref invocations);
            return File.ReadAllText(path);
        }, "unsafe_reader");
        using var fake = new ScriptedChatClient().Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant,
            [new FunctionCallContent("c1", "unsafe_reader", new Dictionary<string, object?> { ["path"] = 42, ["extra"] = "ignored" })]))
        {
            FinishReason = ChatFinishReason.ToolCalls
        });
        await using var ai = Synapse.Create().UseChatClient(new ModelDescriptor("default", "fixture", "model",
            ModelDestination.Local, ModelCapabilities.Chat | ModelCapabilities.Tools), fake).Build();

        var error = await Assert.ThrowsAsync<SynapseException>(() => ai.GenerateAsync("Read file.", new SynapseRequestOptions
        {
            Tools = [tool],
            ToolExecution = ToolExecutionMode.Auto,
            ApproveToolCall = (_, _) =>
            {
                approvals++;
                return ValueTask.FromResult(true);
            }
        }));

        Assert.Equal(FailureKind.ToolFailed, error.Kind);
        Assert.Equal(0, invocations);
        Assert.Equal(0, approvals);
        Assert.DoesNotContain("unsafe_reader", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("42", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("ignored", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AutoTools_RequireExplicitApprovalCallbackAndOversizedResultsAreRejected()
    {
        var tool = AIFunctionFactory.Create((Func<string>)(() => new string('x', 100)), "big");
        using var fake = new ScriptedChatClient().Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant,
            [new FunctionCallContent("c1", "big", new Dictionary<string, object?>())]))
        {
            FinishReason = ChatFinishReason.ToolCalls
        });
        await using var ai = Synapse.Create().UseChatClient(new ModelDescriptor("default", "fixture", "model",
            ModelDestination.Local, ModelCapabilities.Chat | ModelCapabilities.Tools), fake).Build();

        var configuration = await Assert.ThrowsAsync<SynapseException>(() => ai.GenerateAsync("Run.", new SynapseRequestOptions
        {
            Tools = [tool],
            ToolExecution = ToolExecutionMode.Auto
        }));
        Assert.Equal(FailureKind.Configuration, configuration.Kind);
        Assert.Equal(0, fake.CallCount);

        var oversized = await Assert.ThrowsAsync<SynapseException>(() => ai.GenerateAsync("Run.", new SynapseRequestOptions
        {
            Tools = [tool],
            ToolExecution = ToolExecutionMode.Auto,
            MaxToolResultBytes = 32,
            ApproveToolCall = (_, _) => ValueTask.FromResult(true)
        }));
        Assert.Equal(FailureKind.ToolFailed, oversized.Kind);
        Assert.Equal(1, fake.CallCount);
    }

    [Fact]
    public async Task Cache_CannotBypassLocalPolicyOrLeakAcrossTenants()
    {
        var calls = 0;
        var fake = new ScriptedChatClient((_, _, _) => Task.FromResult(new ChatResponse(
            new ChatMessage(ChatRole.Assistant, "answer-" + Interlocked.Increment(ref calls)))));
        await using var ai = Synapse.Create().UseChatClient(new ModelDescriptor("remote", "fixture", "model",
            ModelDestination.Remote, ModelCapabilities.Chat | ModelCapabilities.Streaming), fake).Default("remote")
            .WithCache(4, TimeSpan.FromMinutes(1)).Build();

        await Assert.ThrowsAsync<SynapseException>(() => ai.AskCachedAsync("tenant-a", "same prompt",
            new SynapseRequestOptions { DataPolicy = DataPolicy.LocalOnly }));
        Assert.Equal(0, fake.CallCount);
        Assert.Equal("answer-1", await ai.AskCachedAsync("tenant-a", "same prompt"));
        Assert.Equal("answer-2", await ai.AskCachedAsync("tenant-b", "same prompt"));
        Assert.Equal("answer-2", await ai.AskCachedAsync("tenant-b", "same prompt"));
        Assert.Equal(2, fake.CallCount);
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Network must not be called by descriptor inspection.");
    }
}
