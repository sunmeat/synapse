using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

using var fixture = new ScriptedChatClient((_, _, _) =>
    Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Hello from an offline fixture."))));

await using var ai = Synapse.FromChatClient(fixture);
Console.WriteLine(await ai.AskAsync("Hello!"));
