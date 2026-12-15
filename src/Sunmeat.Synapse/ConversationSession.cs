using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

/// <summary>Isolated in-memory text conversation bound to one Synapse client snapshot and route policy.</summary>
public sealed class ConversationSession : IDisposable, IAsyncDisposable
{
    private readonly SynapseClient client;
    private readonly SynapseRequestOptions? options;
    private readonly SemaphoreSlim turns = new(1, 1);
    private readonly List<ChatMessage> history = [];
    private readonly int retainedTurns;
    private int disposed;

    /// <summary>Creates a bounded session. The session does not own the client.</summary>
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
            AllowedAliases = options.AllowedAliases?.ToArray(),
            Tools = null,
            ToolExecution = ToolExecutionMode.Manual,
            StructuredOutput = null,
            CacheMode = CacheMode.Bypass
        };
    }

    /// <summary>Number of retained messages.</summary>
    public int HistoryCount => history.Count;

    /// <summary>Serializes a turn and appends history only after a successful, complete response.</summary>
    public async Task<string> AskAsync(string prompt, CancellationToken cancellationToken = default)
    {
        var response = await GenerateAsync(prompt, cancellationToken).ConfigureAwait(false);
        if (response.Status != SynapseStatus.Success)
        {
            throw ResponseClassification.FailureFor(response.Status);
        }

        return response.Text;
    }

    /// <summary>Serializes a turn and returns a rich response. Failed, refused, blocked, or incomplete turns are not retained.</summary>
    public async Task<SynapseResponse> GenerateAsync(string prompt, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        ArgumentNullException.ThrowIfNull(prompt);
        if (prompt.Length == 0)
        {
            throw new ArgumentException("Prompt must not be empty.", nameof(prompt));
        }

        await turns.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
            var user = new ChatMessage(ChatRole.User, prompt);
            var messages = history.Concat([user]).Select(message => message.Clone()).ToArray();
            var response = await client.GenerateAsync(messages, options, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (response.Status == SynapseStatus.Success)
            {
                history.Add(user);
                history.Add(new ChatMessage(ChatRole.Assistant, response.Text));
                Trim();
            }

            return response;
        }
        finally
        {
            turns.Release();
        }
    }

    /// <summary>Clears retained messages without calling a provider.</summary>
    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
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

    /// <summary>Disposes the session and clears its in-memory history. The underlying client is not disposed.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0)
        {
            history.Clear();
            turns.Dispose();
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    private void Trim()
    {
        while (history.Count > retainedTurns * 2)
        {
            // Sessions retain only user/assistant text pairs; remove complete pairs from the oldest turn.
            var removable = history.Count >= 2 && history[0].Role == ChatRole.User && history[1].Role == ChatRole.Assistant ? 2 : 1;
            history.RemoveRange(0, removable);
        }
    }
}
