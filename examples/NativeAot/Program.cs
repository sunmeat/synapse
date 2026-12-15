using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse;

// A dependency-free client keeps this smoke sample reflection-free. It is visibly a local deterministic fake.
var fake = new EchoChatClient();
await using var ai = Synapse.FromChatClient(fake, ownsClient: true);
Console.WriteLine(await ai.AskAsync("Native AOT smoke test."));

internal sealed class EchoChatClient : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var text = string.Join(" ", messages.Select(message => message.Text));
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "fixture: " + text))
        {
            FinishReason = ChatFinishReason.Stop
        });
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        yield return new ChatResponseUpdate(ChatRole.Assistant, response.Text) { FinishReason = response.FinishReason };
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() { }
}
