using System.Net;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Ollama;
using Sunmeat.Synapse.OpenAI;

namespace Sunmeat.Synapse.ProviderContractTests;

public sealed class ProviderErrorMatrixTests
{
    [Theory]
    [InlineData(HttpStatusCode.Forbidden, FailureKind.Authorization)]
    [InlineData(HttpStatusCode.InternalServerError, FailureKind.ProviderUnavailable)]
    [InlineData(HttpStatusCode.BadGateway, FailureKind.ProviderUnavailable)]
    public async Task OpenAIMapsForbiddenAndServerFailuresWithoutLeakingBody(HttpStatusCode status, FailureKind kind)
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json(
            """{"error":{"message":"secret prompt and api key material","type":"leaked"}}""", status)));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOpenAI("primary", "test-key", "test-model", new OpenAIOptions
        {
            Endpoint = new Uri("http://localhost:5055/v1"),
            Transport = http
        }).Default("primary").Build();
        var error = await Throws(() => ai.AskAsync("secret prompt"), kind);
        Assert.Equal((int)status, error.StatusCode);
        Assert.DoesNotContain("secret prompt", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("test-key", error.Message, StringComparison.Ordinal);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task OpenAIMalformedJsonIsInvalidResponseAndNotRetried()
    {
        using var handler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("{not-json")));
        using var http = handler.CreateClient();
        await using var ai = Synapse.Create().UseOpenAI("primary", "test-key", "test-model", new OpenAIOptions
        {
            Endpoint = new Uri("http://localhost:5055/v1"),
            Transport = http
        }).Default("primary").Build();
        var error = await Throws(() => ai.AskAsync("hello"), FailureKind.InvalidResponse);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task OllamaMapsForbiddenAndMalformedJsonAndRetriesOnlyWhenExplicit()
    {
        using var forbidden = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json(
            """{"error":"secret prompt"}""", HttpStatusCode.Forbidden)));
        using var http = forbidden.CreateClient();
        await using var ai = Synapse.Create().UseOllama("local", new Uri("http://localhost:11434"), "test-model",
            new OllamaOptions { Transport = http }).Default("local").Build();
        var error = await Throws(() => ai.AskAsync("secret prompt"), FailureKind.Authorization);
        Assert.Equal(403, error.StatusCode);
        Assert.DoesNotContain("secret prompt", error.Message, StringComparison.Ordinal);
        Assert.Single(forbidden.Requests);

        using var malformed = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json("{bad")));
        using var malformedHttp = malformed.CreateClient();
        await using var malformedAi = Synapse.Create().UseOllama("local", new Uri("http://localhost:11434"), "test-model",
            new OllamaOptions { Transport = malformedHttp }).Default("local").Build();
        await Throws(() => malformedAi.AskAsync("hello"), FailureKind.InvalidResponse);
        Assert.Single(malformed.Requests);
    }

    private static async Task<SynapseException> Throws(Func<Task> action, FailureKind kind)
    {
        var exception = await Assert.ThrowsAsync<SynapseException>(action);
        Assert.Equal(kind, exception.Kind);
        return exception;
    }
}
