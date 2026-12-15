using System.ClientModel;
using System.ClientModel.Primitives;
using Microsoft.Extensions.AI;
using OpenAI;

namespace Sunmeat.Synapse.OpenAI;

/// <summary>Explicit configuration for one OpenAI Chat Completions registration.</summary>
public sealed record OpenAIOptions
{
    /// <summary>Optional embedding model ID registered on the same alias with <see cref="EmbeddingPrice"/>.</summary>
    public string? EmbeddingModel { get; init; }

    /// <summary>Caller-supplied chat rates. Prices are never fetched automatically.</summary>
    public TokenPrice? Price { get; init; }

    /// <summary>Caller-supplied embedding rates, required for strict embedding budgets.</summary>
    public TokenPrice? EmbeddingPrice { get; init; }

    /// <summary>Optional trusted OpenAI-compatible base endpoint, including its /v1 path when required.</summary>
    public Uri? Endpoint { get; init; }

    /// <summary>Optional caller-owned HttpClient used as the SDK transport. Synapse does not dispose it.</summary>
    public HttpClient? Transport { get; init; }

    /// <summary>Optional OpenAI organization ID.</summary>
    public string? OrganizationId { get; init; }

    /// <summary>Optional OpenAI project ID.</summary>
    public string? ProjectId { get; init; }

    /// <summary>Declared capabilities for this concrete registration.</summary>
    public ModelCapabilities Capabilities { get; init; } = DefaultCapabilities;

    /// <summary>Capabilities explicitly marked unknown.</summary>
    public ModelCapabilities UnknownCapabilities { get; init; }

    /// <summary>Capabilities that are experimental for the chosen model.</summary>
    public ModelCapabilities ExperimentalCapabilities { get; init; }

    /// <summary>Optional application-verified context window in tokens.</summary>
    public int? ContextWindowTokens { get; init; }

    /// <summary>Optional application-verified maximum output tokens.</summary>
    public int? MaxOutputTokens { get; init; }

    /// <summary>Optional deployment or endpoint label.</summary>
    public string? Deployment { get; init; }

    /// <summary>Optional region or residency label.</summary>
    public string? Region { get; init; }

    /// <summary>Optional application-supplied provenance label.</summary>
    public string? Provenance { get; init; }

    /// <summary>Optional date when the application verified the declarations.</summary>
    public DateTimeOffset? LastVerified { get; init; }

    /// <summary>
    /// Adapter-level capabilities for the OpenAI Chat Completions adapter. These do not prove that every model ID
    /// supports every feature; narrow them for a concrete model when needed.
    /// </summary>
    public const ModelCapabilities DefaultCapabilities =
        ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.Tools | ModelCapabilities.ParallelTools
        | ModelCapabilities.JsonMode | ModelCapabilities.NativeJsonSchema | ModelCapabilities.Vision
        | ModelCapabilities.Reasoning | ModelCapabilities.SystemRole | ModelCapabilities.DeveloperRole
        | ModelCapabilities.UsageReporting;
}

/// <summary>Registers OpenAI chat and optional embedding clients from the official OpenAI .NET SDK.</summary>
public static class OpenAIProviderExtensions
{
    /// <summary>Registers OpenAI Chat Completions through the official SDK adapter.</summary>
    public static SynapseBuilder UseOpenAI(
        this SynapseBuilder builder,
        string alias,
        string apiKey,
        string model,
        OpenAIOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        if (apiKey.Any(char.IsControl))
        {
            throw new ArgumentException("The API key contains control characters.", nameof(apiKey));
        }

        options ??= new OpenAIOptions();
        if (options.EmbeddingModel is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(options.EmbeddingModel);
        }

        Uri? endpoint = null;
        if (options.Endpoint is not null)
        {
            endpoint = SynapseEndpointPolicy.ValidateBaseUri(options.Endpoint);
        }

        var clientOptions = new OpenAIClientOptions
        {
            // A null RetryPolicy means "use the SDK default"; an explicit zero-retry policy is required.
            RetryPolicy = new ClientRetryPolicy(0),
            NetworkTimeout = Timeout.InfiniteTimeSpan
        };
        if (endpoint is not null)
        {
            clientOptions.Endpoint = new Uri(endpoint.AbsoluteUri.TrimEnd('/'));
        }

        if (options.OrganizationId is not null)
        {
            clientOptions.OrganizationId = options.OrganizationId;
        }

        if (options.ProjectId is not null)
        {
            clientOptions.ProjectId = options.ProjectId;
        }

        if (options.Transport is not null)
        {
            clientOptions.Transport = new HttpClientPipelineTransport(options.Transport);
        }

        var sdkClient = new OpenAIClient(new ApiKeyCredential(apiKey), clientOptions);
        var chat = sdkClient.GetChatClient(model).AsIChatClient();
        IEmbeddingGenerator<string, Embedding<float>>? embeddings = options.EmbeddingModel is null
            ? null
            : new OpenAIEmbeddingAdapter(sdkClient.GetEmbeddingClient(options.EmbeddingModel), options.EmbeddingModel);
        var capabilities = options.Capabilities;
        if (embeddings is not null)
        {
            capabilities |= ModelCapabilities.Embeddings;
        }

        var destination = endpoint is not null && SynapseEndpointPolicy.IsLoopback(endpoint)
            ? ModelDestination.Local
            : ModelDestination.Remote;
        var descriptor = new ModelDescriptor(alias, "openai", model, destination, capabilities)
        {
            EndpointId = endpoint?.Authority ?? "api.openai.com",
            Deployment = options.Deployment ?? model,
            UnknownCapabilities = options.UnknownCapabilities,
            ExperimentalCapabilities = options.ExperimentalCapabilities,
            ContextWindowTokens = options.ContextWindowTokens,
            MaxOutputTokens = options.MaxOutputTokens,
            Price = options.Price,
            EmbeddingPrice = options.EmbeddingPrice ?? (options.EmbeddingModel == model ? options.Price : null),
            UseStrictJsonSchemaHint = true,
            Region = options.Region,
            Provenance = options.Provenance ?? "Sunmeat.Synapse.OpenAI 1.0.0 / OpenAI SDK 2.15.0",
            LastVerified = options.LastVerified
        };
        return builder.UseChatClient(descriptor, chat, ownsClient: true, embeddings: embeddings,
            ownsEmbeddings: embeddings is not null, errorTranslator: OpenAIErrors.Translate);
    }
}

internal sealed class OpenAIEmbeddingAdapter(global::OpenAI.Embeddings.EmbeddingClient client, string modelId)
    : IEmbeddingGenerator<string, Embedding<float>>
{
    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (options is not null)
        {
            throw new NotSupportedException("The fixed OpenAI embedding alias does not accept per-call model or dimension overrides.");
        }

        var inputs = values.ToArray();
        if (inputs.Length == 0 || inputs.Any(value => value is null))
        {
            throw new ArgumentException("Embedding inputs must contain at least one non-null string.", nameof(values));
        }

        global::OpenAI.Embeddings.OpenAIEmbeddingCollection collection;
        try
        {
            var result = await client.GenerateEmbeddingsAsync(inputs, cancellationToken: cancellationToken).ConfigureAwait(false);
            collection = result.Value;
        }
        catch (ClientResultException exception)
        {
            throw OpenAIErrors.Translate(exception) ?? new SynapseException(FailureKind.Unknown, "The OpenAI embedding request failed.");
        }

        if (collection.Count != inputs.Length)
        {
            throw new SynapseException(FailureKind.InvalidResponse, "The OpenAI endpoint returned an unexpected number of embeddings.");
        }

        var ordered = collection.OrderBy(embedding => embedding.Index).ToArray();
        for (var i = 0; i < ordered.Length; i++)
        {
            if (ordered[i].Index != i)
            {
                throw new SynapseException(FailureKind.InvalidResponse, "The OpenAI endpoint returned invalid or duplicate embedding indices.");
            }
        }

        var embeddings = ordered.Select(embedding => new Embedding<float>(embedding.ToFloats().ToArray())
        {
            ModelId = collection.Model ?? modelId
        }).ToArray();
        return new GeneratedEmbeddings<Embedding<float>>(embeddings)
        {
            Usage = collection.Usage is { } usage
                ? new UsageDetails { InputTokenCount = usage.InputTokenCount, TotalTokenCount = usage.TotalTokenCount }
                : null
        };
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        return serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose() { }
}

internal static class OpenAIErrors
{
    public static SynapseException? Translate(Exception exception)
    {
        if (exception is not ClientResultException result)
        {
            return null;
        }

        string? retryAfter = null;
        try
        {
            var raw = result.GetRawResponse();
            if (raw?.Headers.TryGetValue("Retry-After", out var value) == true)
            {
                retryAfter = value;
            }
        }
        catch (Exception)
        {
            // Header access is best effort; classification still proceeds from the status.
        }

        return SynapseErrorMapper.FromStatus(result.Status, "OpenAI", retryAfter);
    }
}
