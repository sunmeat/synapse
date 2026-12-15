using System.Text.Json;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

BenchmarkSwitcher.FromAssembly(typeof(WrapperBenchmarks).Assembly).Run(args);

[MemoryDiagnoser]
public class WrapperBenchmarks
{
    private readonly ChatMessage[] messages = [new(ChatRole.User, "fixture")];
    private ScriptedChatClient fixture = null!;
    private SynapseClient ai = null!;

    [GlobalSetup]
    public void SetUp()
    {
        fixture = new ScriptedChatClient((_, _, _) =>
            Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "fixture response"))))
            .WithoutRequestRecording();
        ai = Synapse.FromChatClient(fixture);
    }

    [Benchmark(Baseline = true)]
    public async Task<ChatResponse> Direct() => await fixture.GetResponseAsync(messages).ConfigureAwait(false);

    [Benchmark]
    public async Task<ChatResponse> Routed() => (await ai.GenerateAsync(messages).ConfigureAwait(false)).Response;

    [GlobalCleanup]
    public void Dispose()
    {
        ai.Dispose();
        fixture.Dispose();
    }
}

[MemoryDiagnoser]
public class RoutingBenchmarks
{
    [Params(1, 5, 20, 100, 1000)]
    public int Aliases { get; set; }

    private SynapseClient client = null!;
    private ScriptedChatClient[] fakes = [];
    private readonly ModelRequirements requirements = new() { Streaming = true };

    [GlobalSetup]
    public void SetUp()
    {
        var builder = Synapse.Create();
        fakes = Enumerable.Range(0, Aliases).Select(_ => new ScriptedChatClient()).ToArray();
        for (var i = 0; i < Aliases; i++)
        {
            builder.UseChatClient(new ModelDescriptor("model-" + i, "fixture", "model-" + i,
                i % 2 == 0 ? ModelDestination.Local : ModelDestination.Remote,
                ModelCapabilities.Chat | ModelCapabilities.Streaming), fakes[i]);
        }

        builder.Default("model-0").Routing(routing => routing.LocalFirst());
        client = builder.Build();
    }

    [Benchmark]
    public RouteExplanation Explain() => client.Router.Explain(requirements);

    [GlobalCleanup]
    public void Cleanup()
    {
        client.Dispose();
        foreach (var fake in fakes)
        {
            fake.Dispose();
        }
    }
}

[MemoryDiagnoser]
public class BudgetBenchmarks
{
    private ScriptedChatClient fake = null!;
    private SynapseClient client = null!;
    private SynapseRequestOptions options = null!;
    private ChatOptions chatOptions = null!;

    [GlobalSetup]
    public void SetUp()
    {
        fake = new ScriptedChatClient((_, _, _) => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok"))
        {
            FinishReason = ChatFinishReason.Stop,
            Usage = new UsageDetails { InputTokenCount = 10, OutputTokenCount = 5, TotalTokenCount = 15 }
        })).WithoutRequestRecording();
        client = Synapse.Create().UseChatClient(new ModelDescriptor("primary", "fixture", "model",
            ModelDestination.Local, ModelCapabilities.Chat | ModelCapabilities.UsageReporting)
        {
            Price = new TokenPrice(0.01m, 0.02m)
        }, fake).Default("primary").Budget(budget => budget.MaxPerDay(1_000_000m).MaxPerRequest(1m)).Retry(retry =>
        {
            _ = retry;
        }).Build();
        options = new SynapseRequestOptions { CostReservation = 0.001m };
        chatOptions = new ChatOptions { MaxOutputTokens = 1000 };
    }

    [Benchmark]
    public async Task<SynapseResponse> BudgetedCall() =>
        await client.GenerateAsync("budget fixture", options, chatOptions).ConfigureAwait(false);

    [GlobalCleanup]
    public void Cleanup()
    {
        client.Dispose();
        fake.Dispose();
    }
}

[MemoryDiagnoser]
public class StructuredValidationBenchmarks
{
    private static readonly JsonElement Schema = JsonDocument.Parse("""
    {"type":"object","required":["name","price","currency"],"additionalProperties":false,"properties":{"name":{"type":"string","minLength":1,"maxLength":80},"price":{"type":"number","minimum":0},"currency":{"type":"string","enum":["EUR","USD","UAH"]}}}
    """).RootElement.Clone();
    private static readonly JsonElement Value = JsonDocument.Parse("""{"name":"Notebook","price":12.50,"currency":"EUR"}""").RootElement.Clone();

    [Benchmark]
    public int ValidateSchema() => JsonSchemaValidator.Validate(Value, Schema).Count;
}
