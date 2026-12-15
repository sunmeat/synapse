using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

/// <summary>Public application-facing contract for a configured Synapse client snapshot.</summary>
public interface ISynapseClient : IChatClient, IDisposable, IAsyncDisposable
{
    /// <summary>Immutable registered model metadata.</summary>
    ModelRegistry Models { get; }

    /// <summary>Network-free route explanation.</summary>
    SynapseRouter Router { get; }

    /// <summary>Local usage and budget accounting.</summary>
    SynapseUsageTracker Usage { get; }

    /// <summary>Returns text for a successful response and throws for refusal, blocking, or incomplete output.</summary>
    Task<string> AskAsync(string prompt, SynapseRequestOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>Returns text through the opt-in exact-response cache.</summary>
    Task<string> AskCachedAsync(string tenantPartition, string prompt, SynapseRequestOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>Generates a rich result with routing, policy, budget, and optional tools.</summary>
    Task<SynapseResponse> GenerateAsync(IEnumerable<ChatMessage> messages, SynapseRequestOptions? options = null,
        ChatOptions? chatOptions = null, CancellationToken cancellationToken = default);

    /// <summary>Generates a rich result from one user prompt.</summary>
    Task<SynapseResponse> GenerateAsync(string prompt, SynapseRequestOptions? options = null,
        ChatOptions? chatOptions = null, CancellationToken cancellationToken = default);

    /// <summary>Extracts and validates a typed object using strict native schema enforcement by default.</summary>
    [RequiresUnreferencedCode("Use the JsonTypeInfo<T> overload for Native AOT or trimming.")]
    [RequiresDynamicCode("Generic reflection-based JSON contracts are not Native AOT compatible; use JsonTypeInfo<T>.")]
    Task<T> AskAsync<T>(string prompt, SynapseRequestOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>Returns a validated typed object and its rich response.</summary>
    [RequiresUnreferencedCode("Use the JsonTypeInfo<T> overload for Native AOT or trimming.")]
    [RequiresDynamicCode("Generic reflection-based JSON contracts are not Native AOT compatible; use JsonTypeInfo<T>.")]
    Task<SynapseStructuredResult<T>> GenerateStructuredAsync<T>(string prompt, SynapseRequestOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>Streams typed updates from one route without retry, fallback, or splicing.</summary>
    IAsyncEnumerable<SynapseStreamUpdate> StreamAsync(string prompt, SynapseRequestOptions? options = null,
        ChatOptions? chatOptions = null, CancellationToken cancellationToken = default);

    /// <summary>Streams typed updates from one route without retry, fallback, or splicing.</summary>
    IAsyncEnumerable<SynapseStreamUpdate> StreamAsync(IEnumerable<ChatMessage> messages, SynapseRequestOptions? options = null,
        ChatOptions? chatOptions = null, CancellationToken cancellationToken = default);

    /// <summary>Requests embeddings from an explicitly configured embedding alias.</summary>
    Task<GeneratedEmbeddings<Embedding<float>>> EmbedAsync(IEnumerable<string> inputs, SynapseRequestOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>Compares two to eight explicit aliases with bounded parallelism and no tool side effects.</summary>
    Task<IReadOnlyList<SynapseComparisonItem>> CompareAsync(string prompt, IReadOnlyList<string> models,
        SynapseRequestOptions? options = null, int maxParallelism = 4, CancellationToken cancellationToken = default);

    /// <summary>Returns a non-owning Microsoft.Extensions.AI chat client view.</summary>
    IChatClient AsChatClient(SynapseRequestOptions? options = null);

    /// <summary>Creates an isolated in-memory text session bound to this snapshot.</summary>
    ConversationSession CreateSession(string? model = null, SynapseRequestOptions? options = null, int retainedTurns = 16);
}

public sealed partial class SynapseClient
{
    /// <inheritdoc />
    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        (await GenerateAsync(messages, null, options, cancellationToken).ConfigureAwait(false)).Response;

    /// <inheritdoc />
    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        StreamRawAsync(messages, null, options, cancellationToken);

    /// <inheritdoc />
    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        return serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
    }
}
