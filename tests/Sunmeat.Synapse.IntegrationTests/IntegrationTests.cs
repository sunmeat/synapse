using System.Net;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Sunmeat.Synapse.DependencyInjection;
using Sunmeat.Synapse.Ollama;
using Sunmeat.Synapse.OpenAI;
using Sunmeat.Synapse.ProviderContractTests;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.IntegrationTests;

public sealed class IntegrationTests
{
    private const string OpenAiJson = """
    {"id":"chatcmpl-o","object":"chat.completion","created":1700000000,"model":"openai-model","choices":[{"index":0,"message":{"role":"assistant","content":"cloud answer"},"finish_reason":"stop"}],"usage":{"prompt_tokens":10,"completion_tokens":5,"total_tokens":15}}
    """;

    private const string OllamaJson = """
    {"model":"local-model","message":{"role":"assistant","content":"local answer"},"done":true,"done_reason":"stop","prompt_eval_count":6,"eval_count":3}
    """;

    [Fact]
    public async Task LocalFirstRouting_UsesLocalProviderWithoutCallingCloud()
    {
        var openaiCalls = 0;
        using var openaiHandler = new FixtureTransport((_, _, _) =>
        {
            Interlocked.Increment(ref openaiCalls);
            return Task.FromResult(FixtureTransport.Json(OpenAiJson));
        });
        using var openaiHttp = openaiHandler.CreateClient();
        using var ollamaHandler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json(OllamaJson)));
        using var ollamaHttp = ollamaHandler.CreateClient();
        await using var ai = Synapse.Create()
            .UseOpenAI("cloud", "test-key", "openai-model", new OpenAIOptions
            {
                Endpoint = new Uri("http://localhost:5100/v1"),
                Transport = openaiHttp,
                Price = new TokenPrice(10m, 20m)
            })
            .UseOllama("local", new Uri("http://localhost:11434"), "local-model", new OllamaOptions
            {
                Transport = ollamaHttp,
                Price = new TokenPrice(0m, 100m)
            })
            .Default("cloud")
            .Routing(routing => routing.Prefer("local").Then("cloud"))
            .Budget(budget => budget.MaxPerRequest(1m).MaxPerDay(1m))
            .Build();

        var result = await ai.GenerateAsync("Explain locally.", chatOptions: new ChatOptions { MaxOutputTokens = 1000 });

        Assert.Equal("local", result.Alias);
        Assert.Equal("local answer", result.Text);
        Assert.Equal(0, openaiCalls);
        Assert.Single(ollamaHandler.Requests);
        Assert.True(result.Cost.IsKnown);
        Assert.Equal(0.0003m, result.Cost.Amount);
        Assert.Equal(0.0003m, ai.Usage.GetSnapshot().SpentToday);
        Assert.Equal(0m, ai.Usage.GetSnapshot().ReservedToday);
    }

    [Fact]
    public async Task TransientLocalFailure_FailsOverToExplicitlyAllowedCloudAndKeepsAttemptLedger()
    {
        using var openaiHandler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json(OpenAiJson)));
        using var openaiHttp = openaiHandler.CreateClient();
        using var ollamaHandler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json(
            "{\"error\":\"local model unavailable\"}", HttpStatusCode.ServiceUnavailable)));
        using var ollamaHttp = ollamaHandler.CreateClient();
        await using var ai = Synapse.Create()
            .UseOpenAI("cloud", "test-key", "openai-model", new OpenAIOptions
            {
                Endpoint = new Uri("http://localhost:5100/v1"),
                Transport = openaiHttp,
                Price = new TokenPrice(10m, 20m)
            })
            .UseOllama("local", new Uri("http://localhost:11434"), "local-model", new OllamaOptions
            {
                Transport = ollamaHttp,
                Price = new TokenPrice(0m, 100m)
            })
            .Default("cloud")
            .Routing(routing => routing.Prefer("local").Then("cloud"))
            .Fallback(fallback => fallback.Allow("local", "cloud").OnTransientErrors().MaxAttempts(2))
            .Retry(retry => retry.BaseDelay(TimeSpan.Zero).MaxDelay(TimeSpan.Zero).Jitter(0))
            .Budget(budget => budget.MaxPerRequest(1m).MaxPerDay(10m))
            .Build();

        var result = await ai.GenerateAsync("Try local first.", chatOptions: new ChatOptions { MaxOutputTokens = 1000 });

        Assert.Equal("cloud", result.Alias);
        Assert.Equal("cloud answer", result.Text);
        Assert.Equal(2, result.Attempts.Count);
        Assert.False(result.Attempts[0].Succeeded);
        Assert.Equal(FailureKind.ProviderUnavailable, result.Attempts[0].Failure);
        Assert.True(result.Attempts[0].BillingUnknown);
        Assert.True(result.Attempts[1].Succeeded);
        Assert.Single(ollamaHandler.Requests);
        Assert.Single(openaiHandler.Requests);
        var snapshot = ai.Usage.GetSnapshot();
        Assert.Equal(0m, snapshot.ReservedToday);
        Assert.True(snapshot.SpentToday > 0m);
        Assert.True(result.Cost.IsKnown);
    }

    [Fact]
    public async Task LocalOnly_WithOnlyCloudConfigured_FailsClosedWithoutNetwork()
    {
        using var openaiHandler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json(OpenAiJson)));
        using var openaiHttp = openaiHandler.CreateClient();
        using var ollamaHandler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json(
            "{\"error\":\"down\"}", HttpStatusCode.ServiceUnavailable)));
        using var ollamaHttp = ollamaHandler.CreateClient();
        await using var ai = Synapse.Create()
            .UseOpenAI("cloud", "test-key", "openai-model", new OpenAIOptions
            {
                Endpoint = new Uri("http://localhost:5100/v1"),
                Transport = openaiHttp
            })
            .UseOllama("local", new Uri("http://localhost:11434"), "local-model", new OllamaOptions { Transport = ollamaHttp })
            .Default("local")
            .Fallback(fallback => fallback.Allow("local", "cloud").MaxAttempts(2))
            .Build();

        var error = await Assert.ThrowsAsync<SynapseException>(() => ai.AskAsync("private",
            new SynapseRequestOptions { DataPolicy = DataPolicy.LocalOnly, TransientRetries = 2 }));

        Assert.Equal(FailureKind.ProviderUnavailable, error.Kind);
        Assert.Equal(2, error.Attempts.Count);
        Assert.Equal(2, ollamaHandler.Requests.Count);
        Assert.Empty(openaiHandler.Requests);

        await using var cloudOnly = Synapse.Create().UseOpenAI("cloud", "test-key", "openai-model", new OpenAIOptions
        {
            Endpoint = new Uri("https://api.example.invalid/v1"),
            Transport = openaiHttp
        }).Default("cloud").Build();
        var denied = await Assert.ThrowsAsync<SynapseException>(() => cloudOnly.AskAsync("private",
            new SynapseRequestOptions { DataPolicy = DataPolicy.LocalOnly }));
        Assert.Equal(FailureKind.DataPolicyDenied, denied.Kind);
        Assert.Empty(openaiHandler.Requests);
    }

    [Fact]
    public async Task ProviderModules_ShareMicrosoftInteroperabilityAndDependencyInjection()
    {
        using var openaiHandler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json(OpenAiJson)));
        using var openaiHttp = openaiHandler.CreateClient();
        using var ollamaHandler = new FixtureTransport((_, _, _) => Task.FromResult(FixtureTransport.Json(OllamaJson)));
        using var ollamaHttp = ollamaHandler.CreateClient();
        var services = new ServiceCollection();
        services.AddSynapse(synapse => synapse
            .UseOpenAI("cloud", "test-key", "openai-model", new OpenAIOptions
            {
                Endpoint = new Uri("http://localhost:5100/v1"),
                Transport = openaiHttp
            })
            .UseOllama("local", new Uri("http://localhost:11434"), "local-model", new OllamaOptions { Transport = ollamaHttp })
            .Default("cloud"));

        await using var provider = services.BuildServiceProvider();
        var synapse = provider.GetRequiredService<ISynapseClient>();
        var chat = provider.GetRequiredService<IChatClient>();
        Assert.Same(synapse, chat);
        var response = await chat.GetResponseAsync([new ChatMessage(ChatRole.User, "Hello from IChatClient")]);
        Assert.Equal("cloud answer", response.Text);
        var local = await synapse.AskAsync("Hello local", new SynapseRequestOptions { Model = "local" });
        Assert.Equal("local answer", local);
        Assert.Single(openaiHandler.Requests);
        Assert.Single(ollamaHandler.Requests);
    }
}
