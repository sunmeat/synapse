using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

/// <summary>An isolated in-memory text conversation bound to one client's route policy.</summary>
public sealed class ConversationSession
{
    private readonly SynapseClient client;
    private readonly SynapseRequestOptions? options;
    private readonly SemaphoreSlim turns = new(1, 1);
    private readonly List<ChatMessage> history = [];
    private readonly int retainedTurns;

    /// <summary>Creates a bounded conversation. The session does not own the client.</summary>
    public ConversationSession(SynapseClient client, int retainedTurns = 16, SynapseRequestOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(retainedTurns);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(retainedTurns, 100);
        this.client = client;
        this.retainedTurns = retainedTurns;
        this.options = options is null ? null : options with
        {
            FallbackModels = options.FallbackModels.ToArray(),
            AllowedModels = options.AllowedModels?.ToArray()
        };
    }

    /// <summary>Serializes a turn and retains its messages only if the response succeeds.</summary>
    public async Task<string> AskAsync(string prompt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        await turns.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var user = new ChatMessage(ChatRole.User, prompt);
            var response = await client.ChatAsync(history.Append(user), options, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            history.Add(user);
            history.Add(new ChatMessage(ChatRole.Assistant, response.Response.Text));
            if (history.Count > retainedTurns * 2)
            {
                history.RemoveRange(0, 2);
            }

            return response.Response.Text;
        }
        finally
        {
            turns.Release();
        }
    }

    /// <summary>Clears retained messages.</summary>
    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await turns.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            history.Clear();
        }
        finally
        {
            turns.Release();
        }
    }
}
