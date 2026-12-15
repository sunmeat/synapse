using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse.Testing;

/// <summary>A visibly synthetic embedding generator driven by queued batches of vectors.</summary>
public sealed class ScriptedEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
{
    private readonly object gate = new();
    private readonly Queue<float[][]> batches = new();
    private readonly List<IReadOnlyList<string>> requests = [];
    private long? inputTokens;

    /// <summary>Inputs observed by the generator, in invocation order.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Requests
    {
        get { lock (gate) { return requests.ToArray(); } }
    }

    /// <summary>Sets the usage input-token count attached to the next queued batch.</summary>
    public ScriptedEmbeddingGenerator WithInputTokens(long tokens)
    {
        if (tokens < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tokens));
        }

        inputTokens = tokens;
        return this;
    }

    /// <summary>Queues one complete response batch. Its vector count must match the next input count.</summary>
    public ScriptedEmbeddingGenerator Embed(params float[][] vectors)
    {
        ArgumentNullException.ThrowIfNull(vectors);
        if (vectors.Length == 0 || vectors.Any(vector => vector is null || vector.Length == 0 || vector.Any(value => !float.IsFinite(value))))
        {
            throw new ArgumentException("Embedding vectors must be non-empty, finite, and contain at least one vector.", nameof(vectors));
        }

        lock (gate)
        {
            batches.Enqueue(vectors.Select(vector => vector.ToArray()).ToArray());
        }

        return this;
    }

    /// <inheritdoc />
    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        cancellationToken.ThrowIfCancellationRequested();
        var inputs = values.ToArray();
        float[][] batch;
        lock (gate)
        {
            requests.Add(inputs);
            if (batches.Count == 0)
            {
                throw new InvalidOperationException("No scripted embedding batch remains.");
            }

            batch = batches.Dequeue();
        }

        if (batch.Length != inputs.Length)
        {
            throw new InvalidOperationException("The scripted embedding batch length does not match the input count.");
        }

        var embeddings = batch.Select(vector => new Embedding<float>(vector)).ToArray();
        return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(embeddings)
        {
            Usage = inputTokens is { } tokens ? new UsageDetails { InputTokenCount = tokens } : null
        });
    }

    /// <inheritdoc />
    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        return serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
    }

    /// <inheritdoc />
    public void Dispose() { }
}
