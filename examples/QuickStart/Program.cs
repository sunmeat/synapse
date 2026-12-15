using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

// Offline quick start: the test double is clearly synthetic. No API key or network is needed.
var fake = new ScriptedChatClient().Respond("SOLID is five design principles for manageable object-oriented code.");
await using var ai = Synapse.FromChatClient(fake, ownsClient: true);
var answer = await ai.AskAsync("Explain SOLID in simple terms.");
Console.WriteLine(answer);
