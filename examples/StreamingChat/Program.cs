using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

var fake = new ScriptedChatClient().RespondStream(new[] { "Streaming ", "works ", "without a provider." }, inputTokens: 5, outputTokens: 4);
await using var ai = Synapse.FromChatClient(fake, ownsClient: true);

await foreach (var update in ai.StreamAsync("Write a short sentence."))
{
    if (update.TextDelta is { } text)
    {
        Console.Write(text);
    }

    if (update.IsFinal)
    {
        Console.WriteLine();
        Console.WriteLine($"status={update.Status}, inputTokens={update.Usage?.InputTokens}, outputTokens={update.Usage?.OutputTokens}");
    }
}
