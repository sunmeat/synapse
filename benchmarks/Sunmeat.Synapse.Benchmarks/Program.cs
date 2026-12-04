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
            Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "fixture response"))));
        ai = Synapse.FromChatClient(fixture);
    }

    [Benchmark(Baseline = true)]
    public async Task<string> Direct() => (await fixture.GetResponseAsync(messages)).Text;

    [Benchmark]
    public async Task<string> Routed() => (await ai.ChatAsync(messages)).Response.Text;

    [GlobalCleanup]
    public void Dispose()
    {
        ai.Dispose();
        fixture.Dispose();
    }
}
