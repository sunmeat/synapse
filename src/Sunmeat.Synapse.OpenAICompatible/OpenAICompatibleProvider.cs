using System.ClientModel;
using System.ClientModel.Primitives;
using Microsoft.Extensions.AI;
using OpenAI;

namespace Sunmeat.Synapse.OpenAICompatible;

/// <summary>Explicit configuration for one OpenAI-compatible Chat Completions endpoint profile.</summary>
public sealed record OpenAICompatibleOptions
{
    /// <summary>Optional credential bound only to this configured endpoint.</summary>
    public string? ApiKey { get; init; }

    /// <summary>Optional provider label stored in credential-free model metadata.</summary>
    public string ProviderName { get; init; } = "openai-compatible";

    /// <summary>Optional embedding model ID using the endpoint's /embeddings subset.</summary>
    public string? EmbeddingModel { get; init; }

    /// <summary>Caller-supplied chat rates per million tokens.</summary>
    public TokenPrice? Price { get; init; }

    /// <summary>Caller-supplied embedding rates per million tokens.</summary>
    public TokenPrice? EmbeddingPrice { get; init; }

    /// <summary>Declared capabilities for the verified subset. Conservative by default.</summary>
    public ModelCapabilities Capabilities { get; init; } = DefaultCapabilities;

    /// <summary>Capabilities explicitly marked unknown.</summary>
    public ModelCapabilities UnknownCapabilities { get; init; }

    /// <summary>Capabilities that are experimental for this server/model.</summary>
    public ModelCapabilities ExperimentalCapabilities { get; init; }

    /// <summary>Optional caller-owned HttpClient. Synapse does not dispose it.</summary>
    public HttpClient? Transport { get; init; }

    /// <summary>Optional extra request headers for the dedicated HTTP transport. Ignored with Transport.</summary>
    public IReadOnlyDictionary<string, string>? Headers { get; init; }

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
    /// Conservative generic defaults: chat, streaming, and usage reporting only. Tools, JSON modes, vision, and
    /// embeddings must be explicitly declared after verifying the actual server version and model.
    /// </summary>
    public const ModelCapabilities DefaultCapabilities =
        ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.UsageReporting;
}

/// <summary>Registers a caller-trusted OpenAI-compatible endpoint without claiming universal compatibility.</summary>
public static class OpenAICompatibleProviderExtensions
{
    /// <summary>
    /// Registers an explicit Chat Completions subset endpoint. HTTPS is required except for loopback HTTP. The
    /// endpoint must be the complete API base (for example https://server.example/v1); /chat/completions is appended.
    /// </summary>
    public static SynapseBuilder UseOpenAICompatible(
        this SynapseBuilder builder,
        string alias,
        Uri endpoint,
        string model,
        OpenAICompatibleOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        options ??= new OpenAICompatibleOptions();
        var validated = SynapseEndpointPolicy.ValidateBaseUri(endpoint);
        if (validated.AbsolutePath.Contains("/v1/v1", StringComparison.OrdinalIgnoreCase)
            || validated.AbsolutePath.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            || validated.AbsolutePath.EndsWith("/embeddings", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Supply the API base URI without a duplicated /v1 or operation suffix.", nameof(endpoint));
        }

        if (options.ApiKey is not null && (options.ApiKey.Length == 0 || options.ApiKey.Any(char.IsControl)))
        {
            throw new ArgumentException("The API key must be non-empty and contain no control characters.", nameof(options));
        }

        if (options.EmbeddingModel is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(options.EmbeddingModel);
        }

        if (options.ProviderName.Any(char.IsControl) || string.IsNullOrWhiteSpace(options.ProviderName))
        {
            throw new ArgumentException("ProviderName must be non-empty and contain no control characters.", nameof(options));
        }

        if (options.Transport is not null && options.Headers is { Count: > 0 })
        {
            throw new ArgumentException("Configure headers on the caller-owned Transport instead of also supplying Headers.", nameof(options));
        }

        HttpClient? ownedTransport = null;
        HttpClient transport;
        if (options.Transport is not null)
        {
            transport = options.Transport;
        }
        else
        {
            var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                ConnectTimeout = TimeSpan.FromSeconds(15)
            };
            ownedTransport = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            if (options.Headers is not null)
            {
                foreach (var pair in options.Headers)
                {
                    if (string.IsNullOrWhiteSpace(pair.Key) || pair.Key.Any(char.IsControl) || pair.Value.Any(char.IsControl))
                    {
                        throw new ArgumentException("Custom header names and values must not be empty or contain control characters.", nameof(options));
                    }

                    if (!ownedTransport.DefaultRequestHeaders.TryAddWithoutValidation(pair.Key, pair.Value))
                    {
                        throw new ArgumentException("A custom header name could not be added to the HTTP transport.", nameof(options));
                    }
                }
            }

            transport = ownedTransport;
        }

        var clientOptions = new OpenAIClientOptions
        {
            Endpoint = new Uri(validated.AbsoluteUri.TrimEnd('/')),
            RetryPolicy = new ClientRetryPolicy(0),
            NetworkTimeout = Timeout.InfiniteTimeSpan,
            Transport = new HttpClientPipelineTransport(transport)
        };
        // The official SDK requires a credential object. When no auth is configured, local servers must ignore this
        // clearly non-secret placeholder; OpenAICompatibleOptions.Headers/Transport can supply explicit auth instead.
        var credential = new ApiKeyCredential(options.ApiKey ?? "not-required");
        var sdkClient = new OpenAIClient(credential, clientOptions);
        var chat = sdkClient.GetChatClient(model).AsIChatClient();
        IEmbeddingGenerator<string, Embedding<float>>? embeddings = options.EmbeddingModel is null
            ? null
            : new CompatibleEmbeddingAdapter(sdkClient.GetEmbeddingClient(options.EmbeddingModel), options.EmbeddingModel);
        var wrapper = new CompatibleAdapter(chat, embeddings, ownedTransport);
        var capabilities = options.Capabilities;
        if (embeddings is not null)
        {
            capabilities |= ModelCapabilities.Embeddings;
        }

        var local = SynapseEndpointPolicy.IsLoopback(validated);
        var descriptor = new ModelDescriptor(alias, options.ProviderName, model,
            local ? ModelDestination.Local : ModelDestination.Remote, capabilities)
        {
            EndpointId = validated.Authority,
            Deployment = options.Deployment ?? model,
            UnknownCapabilities = options.UnknownCapabilities,
            ExperimentalCapabilities = options.ExperimentalCapabilities,
            ContextWindowTokens = options.ContextWindowTokens,
            MaxOutputTokens = options.MaxOutputTokens,
            Price = options.Price,
            EmbeddingPrice = options.EmbeddingPrice ?? (options.EmbeddingModel == model ? options.Price : null),
            UseStrictJsonSchemaHint = true,
            Region = options.Region,
            Provenance = options.Provenance ?? "Sunmeat.Synapse.OpenAICompatible 1.0.0 / OpenAI SDK 2.15.0; caller-declared subset",
            LastVerified = options.LastVerified
        };
        return builder.UseChatClient(descriptor, wrapper, ownsClient: true,
            embeddings: embeddings is null ? null : wrapper,
            ownsEmbeddings: embeddings is not null,
            errorTranslator: CompatibleErrors.Translate);
    }
}

internal sealed class CompatibleEmbeddingAdapter(OpenAI.Embeddings.EmbeddingClient client, string modelId)
    : IEmbeddingGenerator<string, Embedding<float>>
{
    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (options is not null)
        {
            throw new NotSupportedException("The fixed OpenAI-compatible embedding alias does not accept per-call overrides.");
        }

        var inputs = values.ToArray();
        if (inputs.Length == 0 || inputs.Any(value => value is null))
        {
            throw new ArgumentException("Embedding inputs must contain at least one non-null string.", nameof(values));
        }

        OpenAI.Embeddings.OpenAIEmbeddingCollection collection;
        try
        {
            var result = await client.GenerateEmbeddingsAsync(inputs, cancellationToken: cancellationToken).ConfigureAwait(false);
            collection = result.Value;
        }
        catch (ClientResultException exception)
        {
            throw CompatibleErrors.Translate(exception) ?? new SynapseException(FailureKind.Unknown, "The compatible embedding request failed.");
        }

        if (collection.Count != inputs.Length)
        {
            throw new SynapseException(FailureKind.InvalidResponse, "The compatible endpoint returned an unexpected number of embeddings.");
        }

        var ordered = collection.OrderBy(embedding => embedding.Index).ToArray();
        for (var i = 0; i < ordered.Length; i++)
        {
            if (ordered[i].Index != i)
            {
                throw new SynapseException(FailureKind.InvalidResponse, "The compatible endpoint returned invalid or duplicate embedding indices.");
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

internal static class CompatibleErrors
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
            var response = result.GetRawResponse();
            if (response?.Headers.TryGetValue("Retry-After", out var value) == true)
            {
                retryAfter = value;
            }
        }
        catch (Exception)
        {
            // Header access is best effort and never changes the sanitized HTTP classification.
        }

        return SynapseErrorMapper.FromStatus(result.Status, "OpenAI-compatible endpoint", retryAfter);
    }
}

internal sealed class CompatibleAdapter : IChatClient, IEmbeddingGenerator<string, Embedding<float>>
{
    private readonly IChatClient chat;
    private readonly IEmbeddingGenerator<string, Embedding<float>>? embeddings;
    private readonly IDisposable? ownedTransport;
    private int disposed;

    public CompatibleAdapter(IChatClient chat, IEmbeddingGenerator<string, Embedding<float>>? embeddings, IDisposable? ownedTransport)
    {
        this.chat = chat;
        this.embeddings = embeddings;
        this.ownedTransport = ownedTransport;
    }

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default) => chat.GetResponseAsync(messages, options, cancellationToken);

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        chat.GetStreamingResponseAsync(messages, options, cancellationToken);

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default) =>
        embeddings is null
            ? throw new NotSupportedException("No embedding model is configured for this compatible endpoint.")
            : embeddings.GenerateAsync(values, options, cancellationToken);

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        if (serviceKey is not null)
        {
            return null;
        }

        if (serviceType.IsInstanceOfType(this))
        {
            return this;
        }

        return chat.GetService(serviceType) ?? embeddings?.GetService(serviceType);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0)
        {
            chat.Dispose();
            if (embeddings is IDisposable disposable && !ReferenceEquals(embeddings, chat))
            {
                disposable.Dispose();
            }

            ownedTransport?.Dispose();
        }
    }
}
