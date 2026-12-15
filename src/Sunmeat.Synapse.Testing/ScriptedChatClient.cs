using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse.Testing;

/// <summary>A visibly synthetic, in-process scripted IChatClient. It never contacts a model or provider.</summary>
public sealed class ScriptedChatClient : IChatClient
{
    private readonly object gate = new();
    private readonly Queue<Step> steps = new();
    private readonly List<ScriptedRequest> requests = [];
    private TimeSpan delay;
    private TimeProvider delayTimeProvider = TimeProvider.System;
    private int disposed;
    private bool recordMetadata = true;
    private readonly Func<IReadOnlyList<ChatMessage>, ChatOptions?, CancellationToken, Task<ChatResponse>>? directRespond;
    private readonly Func<IReadOnlyList<ChatMessage>, ChatOptions?, CancellationToken, IAsyncEnumerable<ChatResponseUpdate>>? directStream;

    /// <summary>Creates an empty script. Add responses before calling the client.</summary>
    public ScriptedChatClient() { }

    /// <summary>Creates a delegate-driven fake; unlike queued scripts, the delegate controls every call.</summary>
    public ScriptedChatClient(
        Func<IReadOnlyList<ChatMessage>, ChatOptions?, CancellationToken, Task<ChatResponse>> respond,
        Func<IReadOnlyList<ChatMessage>, ChatOptions?, CancellationToken, IAsyncEnumerable<ChatResponseUpdate>>? stream = null)
    {
        ArgumentNullException.ThrowIfNull(respond);
        directRespond = respond;
        directStream = stream;
        ContentRecorded = true;
    }

    /// <summary>Recorded call metadata. Message content is redacted unless <see cref="RecordContent"/> was called.</summary>
    public IReadOnlyList<ScriptedRequest> Requests
    {
        get { lock (gate) { return requests.ToArray(); } }
    }

    /// <summary>Number of completed or attempted calls.</summary>
    public int CallCount => Requests.Count;

    /// <summary>True when request content is retained for assertions.</summary>
    public bool ContentRecorded { get; private set; }

    /// <summary>True after Dispose was called. The fake holds no provider resources.</summary>
    public bool IsDisposed => Volatile.Read(ref disposed) != 0;

    /// <summary>Disables request history to keep long-running benchmarks bounded. Normal tests keep history enabled.</summary>
    public ScriptedChatClient WithoutRequestRecording()
    {
        recordMetadata = false;
        return this;
    }

    /// <summary>Retains request messages for assertions. Disabled by default; tests should enable only when needed.</summary>
    public ScriptedChatClient RecordContent(bool enabled = true)
    {
        ContentRecorded = enabled;
        return this;
    }

    /// <summary>Adds a deterministic latency before scripted calls; uses the supplied clock for timers.</summary>
    public ScriptedChatClient WithDelay(TimeSpan value, TimeProvider? timeProvider = null)
    {
        if (value < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        delay = value;
        delayTimeProvider = timeProvider ?? TimeProvider.System;
        return this;
    }

    /// <summary>Queues a text response, optionally with synthetic provider usage counts.</summary>
    public ScriptedChatClient Respond(string text, long? inputTokens = null, long? outputTokens = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var usage = inputTokens is null && outputTokens is null
            ? null
            : new UsageDetails { InputTokenCount = inputTokens, OutputTokenCount = outputTokens };
        return Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, text)) { FinishReason = ChatFinishReason.Stop, Usage = usage });
    }

    /// <summary>Queues a complete synthetic response.</summary>
    public ScriptedChatClient Respond(ChatResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        return Enqueue(new Step((_, _, _) => Task.FromResult(response), (_, _, _) => GenerateStream(), null));

        async IAsyncEnumerable<ChatResponseUpdate> GenerateStream()
        {
            await Task.Yield();
            var message = response.Messages.LastOrDefault() ?? new ChatMessage(ChatRole.Assistant, string.Empty);
            yield return new ChatResponseUpdate(ChatRole.Assistant, message.Contents)
            {
                ModelId = response.ModelId,
                FinishReason = response.FinishReason
            };
            if (response.Usage is { } usage)
            {
                yield return new ChatResponseUpdate(null, [new UsageContent(usage)]);
            }
        }
    }

    /// <summary>Queues a delegate-driven response. The request object contains a clone of the messages and options.</summary>
    public ScriptedChatClient Respond(Func<ScriptedRequest, CancellationToken, Task<ChatResponse>> respond)
    {
        ArgumentNullException.ThrowIfNull(respond);
        return Enqueue(new Step((request, _, token) => respond(request, token), null, null));
    }

    /// <summary>Queues an exception to be thrown by the next call.</summary>
    public ScriptedChatClient RespondError(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return Enqueue(new Step((_, _, _) => Task.FromException<ChatResponse>(error), null, error));
    }

    /// <summary>Queues deterministic streaming text deltas. Non-streaming callers receive their concatenation.</summary>
    public ScriptedChatClient RespondStream(params string[] deltas)
    {
        ArgumentNullException.ThrowIfNull(deltas);
        var parts = deltas.ToArray();
        if (parts.Any(part => part is null))
        {
            throw new ArgumentException("Stream deltas cannot be null.", nameof(deltas));
        }

        return RespondStream(parts, inputTokens: null, outputTokens: null);
    }

    /// <summary>Queues deterministic streaming deltas and synthetic final usage.</summary>
    public ScriptedChatClient RespondStream(IReadOnlyList<string> deltas, long? inputTokens, long? outputTokens)
    {
        ArgumentNullException.ThrowIfNull(deltas);
        var parts = deltas.ToArray();
        var usage = inputTokens is null && outputTokens is null
            ? null
            : new UsageDetails { InputTokenCount = inputTokens, OutputTokenCount = outputTokens };
        return Enqueue(new Step(
            (_, _, _) => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, string.Concat(parts)))
            {
                FinishReason = ChatFinishReason.Stop,
                Usage = usage
            }),
            (_, _, _) => Generate(),
            null));

        async IAsyncEnumerable<ChatResponseUpdate> Generate()
        {
            foreach (var part in parts)
            {
                await Task.Yield();
                yield return new ChatResponseUpdate(ChatRole.Assistant, part);
            }

            var final = new ChatResponseUpdate(null, []) { FinishReason = ChatFinishReason.Stop };
            if (usage is not null)
            {
                final.Contents.Add(new UsageContent(usage));
            }

            yield return final;
        }
    }

    /// <summary>Adds a controlled failure after the supplied number of streamed text deltas.</summary>
    public ScriptedChatClient RespondStreamThenError(IReadOnlyList<string> deltas, Exception error)
    {
        ArgumentNullException.ThrowIfNull(deltas);
        ArgumentNullException.ThrowIfNull(error);
        var parts = deltas.ToArray();
        return Enqueue(new Step(
            (_, _, _) => Task.FromException<ChatResponse>(error),
            (_, _, _) => Generate(),
            error));

        async IAsyncEnumerable<ChatResponseUpdate> Generate()
        {
            foreach (var part in parts)
            {
                await Task.Yield();
                yield return new ChatResponseUpdate(ChatRole.Assistant, part);
            }

            throw error;
        }
    }

    /// <inheritdoc />
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        cancellationToken.ThrowIfCancellationRequested();
        var request = Capture(messages, options, streaming: false);
        await DelayAsync(cancellationToken).ConfigureAwait(false);
        if (directRespond is not null)
        {
            return await directRespond(request.Messages!, options, cancellationToken).ConfigureAwait(false);
        }

        Step step;
        lock (gate)
        {
            step = steps.Count > 0 ? steps.Dequeue()
                : throw new InvalidOperationException("No scripted response remains. Add another Respond or RespondStream step.");
        }

        if (step.Error is not null)
        {
            throw step.Error;
        }

        return await (step.Unary?.Invoke(request, options, cancellationToken)
            ?? throw new InvalidOperationException("The scripted step does not support non-streaming calls.")).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        cancellationToken.ThrowIfCancellationRequested();
        var request = Capture(messages, options, streaming: true);
        await DelayAsync(cancellationToken).ConfigureAwait(false);
        if (directStream is not null)
        {
            await foreach (var update in directStream(request.Messages!, options, cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                yield return update;
            }

            yield break;
        }

        if (directRespond is not null)
        {
            var direct = await directRespond(request.Messages!, options, cancellationToken).ConfigureAwait(false);
            var directMessage = direct.Messages.LastOrDefault();
            if (directMessage is not null)
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, directMessage.Contents)
                {
                    ModelId = direct.ModelId,
                    FinishReason = direct.FinishReason
                };
            }

            if (direct.Usage is not null)
            {
                yield return new ChatResponseUpdate(null, [new UsageContent(direct.Usage)]);
            }

            yield break;
        }

        Step step;
        lock (gate)
        {
            step = steps.Count > 0 ? steps.Dequeue()
                : throw new InvalidOperationException("No scripted response remains. Add another Respond or RespondStream step.");
        }

        if (step.Error is not null)
        {
            throw step.Error;
        }

        if (step.Stream is not null)
        {
            await foreach (var update in step.Stream(request, options, cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                yield return update;
            }

            yield break;
        }

        if (step.Unary is null)
        {
            throw new InvalidOperationException("The scripted step does not support streaming calls.");
        }

        var response = await step.Unary(request, options, cancellationToken).ConfigureAwait(false);
        var message = response.Messages.LastOrDefault();
        if (message is not null)
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant, message.Contents)
            {
                ModelId = response.ModelId,
                FinishReason = response.FinishReason
            };
        }

        if (response.Usage is not null)
        {
            yield return new ChatResponseUpdate(null, [new UsageContent(response.Usage)]);
        }
    }

    /// <inheritdoc />
    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        return serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
    }

    /// <inheritdoc />
    public void Dispose() => Interlocked.Exchange(ref disposed, 1);

    private ScriptedChatClient Enqueue(Step step)
    {
        lock (gate)
        {
            steps.Enqueue(step);
        }

        return this;
    }

    private ScriptedRequest Capture(IEnumerable<ChatMessage> messages, ChatOptions? options, bool streaming)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var source = messages.ToArray();
        var snapshot = ContentRecorded ? source.Select(message => message.Clone()).ToArray() : null;
        var capturedOptions = options?.Clone();
        lock (gate)
        {
            var request = new ScriptedRequest(
                recordMetadata ? requests.Count : -1,
                streaming,
                source.Select(message => message.Role).ToArray(),
                source.Length,
                capturedOptions,
                snapshot,
                DateTimeOffset.UtcNow,
                ContentRecorded);
            if (recordMetadata)
            {
                requests.Add(request);
            }

            return request;
        }
    }

    private async Task DelayAsync(CancellationToken cancellationToken)
    {
        if (delay > TimeSpan.Zero)
        {
            await Task.Delay(delay, delayTimeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed record Step(
        Func<ScriptedRequest, ChatOptions?, CancellationToken, Task<ChatResponse>>? Unary,
        Func<ScriptedRequest, ChatOptions?, CancellationToken, IAsyncEnumerable<ChatResponseUpdate>>? Stream,
        Exception? Error);
}

/// <summary>Sanitized-by-default record of one fake invocation. Content is null unless explicitly recorded.</summary>
public sealed record ScriptedRequest(
    int Index,
    bool Streaming,
    IReadOnlyList<ChatRole> Roles,
    int MessageCount,
    ChatOptions? Options,
    IReadOnlyList<ChatMessage>? Messages,
    DateTimeOffset RecordedAtUtc,
    bool ContentWasCaptured);
