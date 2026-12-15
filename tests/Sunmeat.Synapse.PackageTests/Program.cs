using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Sunmeat.Synapse;
using Sunmeat.Synapse.Anthropic;
using Sunmeat.Synapse.DependencyInjection;
using Sunmeat.Synapse.Google;
using Sunmeat.Synapse.Ollama;
using Sunmeat.Synapse.OpenAI;
using Sunmeat.Synapse.OpenAICompatible;
using Sunmeat.Synapse.Testing;
using Sunmeat.Synapse.XAI;

internal static class Program
{
    private static async Task<int> Main()
    {
        await CoreQuickStartAndStreaming();
        await CoreRoutingStructuredBudgetAndDi();
        await ProviderFixtures();
        Console.WriteLine("PACKAGE_SMOKE_OK");
        return 0;
    }

    private static async Task CoreQuickStartAndStreaming()
    {
        var fake = new ScriptedChatClient().Respond("Hello from a synthetic model.");
        await using (var ai = Synapse.FromChatClient(fake, ownsClient: true))
        {
            Check(await ai.AskAsync("Hello") == "Hello from a synthetic model.", "offline quick start");
        }

        Check(fake.IsDisposed, "owned fake disposal");
        var streamFake = new ScriptedChatClient().RespondStream(new[] { "one", " two" }, inputTokens: 3, outputTokens: 2);
        await using var streaming = Synapse.FromChatClient(streamFake, ownsClient: true);
        var text = new StringBuilder();
        SynapseStatus? finalStatus = null;
        long? outputTokens = null;
        await foreach (var update in streaming.StreamAsync("Stream"))
        {
            if (update.TextDelta is { } delta)
            {
                text.Append(delta);
            }

            if (update.IsFinal)
            {
                finalStatus = update.Status;
                outputTokens = update.Usage?.OutputTokens;
            }
        }

        Check(text.ToString() == "one two" && finalStatus == SynapseStatus.Success && outputTokens == 2, "streaming typed updates");
    }

    private static async Task CoreRoutingStructuredBudgetAndDi()
    {
        using var local = new ScriptedChatClient().Respond("local");
        using var cloud = new ScriptedChatClient().Respond("cloud");
        await using (var routed = Synapse.Create()
            .UseChatClient(new ModelDescriptor("cloud", "fixture", "cloud-model", ModelDestination.Remote,
                ModelCapabilities.Chat | ModelCapabilities.Streaming), cloud)
            .UseChatClient(new ModelDescriptor("local", "fixture", "local-model", ModelDestination.Local,
                ModelCapabilities.Chat | ModelCapabilities.Streaming), local)
            .Default("cloud").Routing(routing => routing.Prefer("local").Then("cloud")).Build())
        {
            Check(routed.Router.Explain(new ModelRequirements { Streaming = true }).Selected == "local", "route explanation");
            Check(await routed.AskAsync("route") == "local" && cloud.CallCount == 0, "local-first route call");
        }

        var structuredFake = new ScriptedChatClient((_, options, _) =>
        {
            Check(options?.ResponseFormat is ChatResponseFormatJson { Schema: not null }, "structured schema sent");
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, """{"name":"Notebook","price":12.50,"currency":"EUR"}""")));
        });
        await using (var structured = Synapse.Create().UseChatClient(new ModelDescriptor("structured", "fixture", "model",
            ModelDestination.Local, ModelCapabilities.Chat | ModelCapabilities.NativeJsonSchema), structuredFake).Default("structured").Build())
        {
            var product = await structured.AskAsync<Product>("Extract.");
            Check(product == new Product("Notebook", 12.50m, "EUR"), "native structured output");
        }

        var deniedFake = new ScriptedChatClient();
        await using (var budgeted = Synapse.Create().UseChatClient(new ModelDescriptor("priced", "fixture", "model",
            ModelDestination.Local, ModelCapabilities.Chat) { Price = new TokenPrice(0m, 100m) }, deniedFake).Default("priced")
            .Budget(budget => budget.MaxPerRequest(0.05m)).Build())
        {
            var denied = false;
            try
            {
                await budgeted.GenerateAsync("Too expensive.", chatOptions: new ChatOptions { MaxOutputTokens = 1000 });
            }
            catch (SynapseException error) when (error.Kind == FailureKind.BudgetExceeded)
            {
                denied = true;
            }

            Check(denied && deniedFake.CallCount == 0, "budget denied before provider call");
        }

        var diFake = new ScriptedChatClient().Respond("di answer");
        var services = new ServiceCollection();
        services.AddSynapse(synapse => synapse.UseChatClient(new ModelDescriptor("default", "fixture", "model",
            ModelDestination.Local, ModelCapabilities.Chat), diFake, ownsClient: true).Default("default"));
        await using (var provider = services.BuildServiceProvider())
        {
            var client = provider.GetRequiredService<ISynapseClient>();
            var chat = provider.GetRequiredService<IChatClient>();
            Check(ReferenceEquals(client, chat), "DI singleton exposure");
            Check(await client.AskAsync("di") == "di answer", "DI client call");
        }

        Check(diFake.IsDisposed, "DI disposal");
    }

    private static async Task ProviderFixtures()
    {
        const string openAi = """
        {"id":"chatcmpl-p","object":"chat.completion","created":1700000000,"model":"fixture-model","choices":[{"index":0,"message":{"role":"assistant","content":"fixture openai"},"finish_reason":"stop"}],"usage":{"prompt_tokens":3,"completion_tokens":2,"total_tokens":5}}
        """;
        const string anthropic = """
        {"id":"msg_p","type":"message","role":"assistant","model":"fixture-claude","content":[{"type":"text","text":"fixture anthropic"}],"stop_reason":"end_turn","stop_sequence":null,"usage":{"input_tokens":3,"output_tokens":2}}
        """;
        const string gemini = """
        {"candidates":[{"content":{"role":"model","parts":[{"text":"fixture gemini"}]},"finishReason":"STOP","index":0}],"usageMetadata":{"promptTokenCount":3,"candidatesTokenCount":2,"totalTokenCount":5},"modelVersion":"fixture-gemini"}
        """;
        const string ollama = """
        {"model":"fixture-local","message":{"role":"assistant","content":"fixture ollama"},"done":true,"done_reason":"stop","prompt_eval_count":3,"eval_count":2}
        """;

        using var openaiHttp = new HttpClient(new FixtureHandler((request, _) =>
            request.RequestUri!.AbsolutePath.EndsWith("/chat/completions", StringComparison.Ordinal)
                ? Json(openAi) : throw new InvalidOperationException("unexpected OpenAI fixture path " + request.RequestUri)));
        await using (var ai = Synapse.Create().UseOpenAI("primary", "test-key", "fixture-model",
            new OpenAIOptions { Endpoint = new Uri("http://localhost:5055/v1"), Transport = openaiHttp }).Default("primary").Build())
        {
            Check(await ai.AskAsync("Hello") == "fixture openai", "installed OpenAI module fixture");
        }

        using var compatibleHttp = new HttpClient(new FixtureHandler((_, _) => Json(openAi)));
        await using (var ai = Synapse.Create().UseOpenAICompatible("compat", new Uri("http://localhost:1234/v1"), "fixture-model",
            new OpenAICompatibleOptions { Transport = compatibleHttp }).Default("compat").Build())
        {
            Check(await ai.AskAsync("Hello") == "fixture openai", "installed OpenAICompatible module fixture");
        }

        using var xaiHttp = new HttpClient(new FixtureHandler((_, _) => Json(openAi)));
        await using (var ai = Synapse.Create().UseXAI("grok", "test-key", "fixture-model",
            new XAIOptions { Endpoint = new Uri("http://localhost:6060/v1"), Transport = xaiHttp }).Default("grok").Build())
        {
            Check(await ai.AskAsync("Hello") == "fixture openai", "installed XAI profile fixture");
        }

        using var anthropicHttp = new HttpClient(new FixtureHandler((request, _) =>
            request.RequestUri!.AbsolutePath.EndsWith("/v1/messages", StringComparison.Ordinal)
                ? Json(anthropic) : throw new InvalidOperationException("unexpected Anthropic fixture path " + request.RequestUri)));
        await using (var ai = Synapse.Create().UseAnthropic("claude", "test-key", "fixture-claude",
            new AnthropicOptions { Endpoint = new Uri("http://localhost:7070"), Transport = anthropicHttp }).Default("claude").Build())
        {
            Check(await ai.AskAsync("Hello") == "fixture anthropic", "installed Anthropic module fixture");
        }

        using var googleHttp = new HttpClient(new FixtureHandler((request, _) =>
            request.RequestUri!.AbsolutePath.Contains(":generateContent", StringComparison.Ordinal)
                ? Json(gemini) : throw new InvalidOperationException("unexpected Google fixture path " + request.RequestUri)));
        await using (var ai = Synapse.Create().UseGemini("gemini", "test-key", "fixture-gemini",
            new GoogleGenAIOptions { Endpoint = new Uri("http://localhost:8080"), Transport = googleHttp }).Default("gemini").Build())
        {
            Check(await ai.AskAsync("Hello") == "fixture gemini", "installed Google module fixture");
        }

        using var ollamaHttp = new HttpClient(new FixtureHandler((request, _) =>
            request.RequestUri!.AbsolutePath == "/api/chat"
                ? Json(ollama) : throw new InvalidOperationException("unexpected Ollama fixture path " + request.RequestUri)));
        await using (var ai = Synapse.Create().UseOllama("local", new Uri("http://localhost:11434"), "fixture-local",
            new OllamaOptions { Transport = ollamaHttp }).Default("local").Build())
        {
            Check(await ai.AskAsync("Hello") == "fixture ollama", "installed Ollama module fixture");
        }
    }

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static void Check(bool condition, string name)
    {
        if (!condition)
        {
            throw new InvalidOperationException("Package smoke failed: " + name);
        }
    }

    private sealed class FixtureHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _ = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return respond(request, cancellationToken);
        }
    }
}

public sealed record Product(string Name, decimal Price, string Currency);
