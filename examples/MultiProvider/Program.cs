using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

// Offline switching demo with two visibly synthetic clients. The live section below is opt-in.
await using var offline = Synapse.Create()
    .UseChatClient(new ModelDescriptor("openai", "fixture", "synthetic-openai-model", ModelDestination.Remote,
        ModelCapabilities.Chat | ModelCapabilities.Streaming), new ScriptedChatClient().Respond("OpenAI-style alias answer."))
    .UseChatClient(new ModelDescriptor("local", "fixture", "synthetic-local-model", ModelDestination.Local,
        ModelCapabilities.Chat | ModelCapabilities.Streaming), new ScriptedChatClient().Respond("Local alias answer."))
    .Default("openai")
    .Build();

Console.WriteLine(await offline.AskAsync("Explain dependency inversion."));
Console.WriteLine(await offline.AskAsync("Explain dependency inversion again.", new SynapseRequestOptions { Model = "local" }));

if (Environment.GetEnvironmentVariable("SYNAPSE_LIVE_EXAMPLE") == "1")
{
    // Live mode is explicit. Requests can cost money at your provider.
    var key = Environment.GetEnvironmentVariable("OPENAI_API_KEY")
        ?? throw new InvalidOperationException("OPENAI_API_KEY is required when SYNAPSE_LIVE_EXAMPLE=1.");
    var model = Environment.GetEnvironmentVariable("OPENAI_MODEL")
        ?? throw new InvalidOperationException("OPENAI_MODEL is required when SYNAPSE_LIVE_EXAMPLE=1.");
    Console.WriteLine("Live mode requested. This example requires Sunmeat.Synapse.OpenAI; add UseOpenAI(alias, key, model) from that package.");
    Console.WriteLine($"Configured model name is present (length {model.Length}); no live request is made by this offline project.");
    _ = key;
}
