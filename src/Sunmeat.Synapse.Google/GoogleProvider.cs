using Google.GenAI;
using Google.GenAI.Types;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse.Google;

/// <summary>Explicit configuration for one Gemini Developer API registration. Vertex AI is not configured by this package.</summary>
public sealed record GoogleGenAIOptions
{
    /// <summary>Optional embedding model ID registered on the same alias.</summary>
    public string? EmbeddingModel { get; init; }

    /// <summary>Optional embedding output dimensionality requested from the provider.</summary>
    public int? EmbeddingDimensions { get; init; }

    /// <summary>Caller-supplied chat rates per million tokens.</summary>
    public TokenPrice? Price { get; init; }

    /// <summary>Caller-supplied embedding rates per million tokens.</summary>
    public TokenPrice? EmbeddingPrice { get; init; }

    /// <summary>Optional trusted Gemini Developer API base endpoint.</summary>
    public Uri? Endpoint { get; init; }

    /// <summary>Optional caller-owned HttpClient transport. Synapse does not dispose it.</summary>
    public HttpClient? Transport { get; init; }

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

    /// <summary>Optional deployment label.</summary>
    public string? Deployment { get; init; }

    /// <summary>Optional region or residency label.</summary>
    public string? Region { get; init; }

    /// <summary>Optional application-supplied provenance label.</summary>
    public string? Provenance { get; init; }

    /// <summary>Optional date when the application verified the declarations.</summary>
    public DateTimeOffset? LastVerified { get; init; }

    /// <summary>
    /// Adapter-level defaults for the official Google GenAI adapter through the Gemini Developer API. Individual
    /// models and schema keywords still vary; capabilities describe the adapter contract, not every model.
    /// </summary>
    public const ModelCapabilities DefaultCapabilities =
        ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.Tools | ModelCapabilities.ParallelTools
        | ModelCapabilities.JsonMode | ModelCapabilities.NativeJsonSchema | ModelCapabilities.Vision
        | ModelCapabilities.Reasoning | ModelCapabilities.SystemRole | ModelCapabilities.UsageReporting;
}

/// <summary>Registers Gemini Developer API chat and optional embeddings through the official Google GenAI SDK adapter.</summary>
public static class GoogleProviderExtensions
{
    /// <summary>Registers Gemini Developer API with an explicit API key and bare model ID (without the models/ prefix).</summary>
    public static SynapseBuilder UseGemini(
        this SynapseBuilder builder,
        string alias,
        string apiKey,
        string model,
        GoogleGenAIOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        if (apiKey.Any(char.IsControl))
        {
            throw new ArgumentException("The API key contains control characters.", nameof(apiKey));
        }

        if (model.StartsWith("models/", StringComparison.Ordinal) || model.Contains(':', StringComparison.Ordinal))
        {
            throw new ArgumentException("Use a bare Gemini model ID without the models/ prefix or operation suffix.", nameof(model));
        }

        options ??= new GoogleGenAIOptions();
        if (options.EmbeddingModel is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(options.EmbeddingModel);
        }

        if (options.EmbeddingDimensions is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "EmbeddingDimensions must be positive.");
        }

        Uri? endpoint = options.Endpoint is null ? null : SynapseEndpointPolicy.ValidateBaseUri(options.Endpoint);
        var httpOptions = new HttpOptions
        {
            RetryOptions = new HttpRetryOptions { Attempts = 1 }
        };
        if (endpoint is not null)
        {
            httpOptions.BaseUrl = endpoint.AbsoluteUri.TrimEnd('/');
        }

        var clientOptions = new ClientOptions();
        if (options.Transport is not null)
        {
            var transport = options.Transport;
            clientOptions.HttpClientFactory = () => transport;
        }

        var sdkClient = new Client(enterprise: false, vertexAI: false, apiKey: apiKey, httpOptions: httpOptions,
            clientOptions: clientOptions);
        IChatClient chat = sdkClient.AsIChatClient(model);
        IEmbeddingGenerator<string, Embedding<float>>? embeddings = options.EmbeddingModel is null
            ? null
            : sdkClient.AsIEmbeddingGenerator(options.EmbeddingModel, options.EmbeddingDimensions);
        var capabilities = options.Capabilities;
        if (embeddings is not null)
        {
            capabilities |= ModelCapabilities.Embeddings;
        }

        var destination = endpoint is not null && SynapseEndpointPolicy.IsLoopback(endpoint)
            ? ModelDestination.Local
            : ModelDestination.Remote;
        var descriptor = new ModelDescriptor(alias, "gemini", model, destination, capabilities)
        {
            EndpointId = endpoint?.Authority ?? "generativelanguage.googleapis.com",
            Deployment = options.Deployment ?? model,
            UnknownCapabilities = options.UnknownCapabilities,
            ExperimentalCapabilities = options.ExperimentalCapabilities,
            ContextWindowTokens = options.ContextWindowTokens,
            MaxOutputTokens = options.MaxOutputTokens,
            Price = options.Price,
            EmbeddingPrice = options.EmbeddingPrice ?? (options.EmbeddingModel == model ? options.Price : null),
            Region = options.Region,
            Provenance = options.Provenance ?? "Sunmeat.Synapse.Google 1.0.0 / Google.GenAI SDK 2.5.0 (Gemini Developer API)",
            LastVerified = options.LastVerified
        };
        return builder.UseChatClient(descriptor, chat, ownsClient: true, embeddings: embeddings,
            ownsEmbeddings: embeddings is not null, errorTranslator: GoogleErrors.Translate);
    }
}

internal static class GoogleErrors
{
    public static SynapseException? Translate(Exception exception)
    {
        if (exception is ApiException api)
        {
            return SynapseErrorMapper.FromStatus(api.StatusCode, "Google Gemini");
        }

        return null;
    }
}
