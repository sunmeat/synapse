using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

using var local = new ScriptedChatClient().Respond("Local, private synthetic answer.");
using var cloud = new ScriptedChatClient().Respond("Cloud synthetic answer.");

await using var ai = Synapse.Create()
    .UseChatClient(new ModelDescriptor("local", "fixture", "local-model", ModelDestination.Local,
        ModelCapabilities.Chat | ModelCapabilities.Streaming), local)
    .UseChatClient(new ModelDescriptor("cloud", "fixture", "cloud-model", ModelDestination.Remote,
        ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.NativeJsonSchema), cloud)
    .Default("cloud")
    .Routing(routing => routing.Prefer("local").Then("cloud"))
    .Build();

var explanation = ai.Router.Explain(new ModelRequirements { Streaming = true });
Console.WriteLine(explanation.Summary);
foreach (var candidate in explanation.Candidates)
{
    Console.WriteLine($"{(candidate.Eligible ? "yes" : "no ")} {candidate.Alias}: {candidate.Reason}");
}

Console.WriteLine(await ai.AskAsync("Explain dependency inversion."));
Console.WriteLine("No provider was contacted for the explanation.");
