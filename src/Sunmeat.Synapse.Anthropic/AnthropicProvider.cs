using Anthropic;
using Anthropic.Exceptions;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse.Anthropic;

/// <summary>Explicit configuration for one Anthropic Messages registration. Embeddings are not provided by this adapter.</summary>
public sealed record AnthropicOptions
{
    /// <summary>Caller-supplied rates per million tokens.</summary>
    public TokenPrice? Price { get; init; }

    /// <summary>Optional trusted base URL. The official Anthropic API is used when omitted.</summary>
    public Uri? Endpoint { get; init; }

    /// <summary>Optional caller-owned HttpClient transport. Synapse does not dispose it.</summary>
    public HttpClient? Transport { get; init; }

    /// <summary>Optional default maximum output tokens passed to the SDK adapter.</summary>
    public int? DefaultMaxOutputTokens { get; init; }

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
    /// Conservative adapter-level defaults: Messages chat, streaming, tools, vision, reasoning controls, system
    /// messages and usage. Native JSON Schema and embeddings are not claimed by this adapter package.
    /// </summary>
    public const ModelCapabilities DefaultCapabilities =
        ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.Tools | ModelCapabilities.ParallelTools
        | ModelCapabilities.Vision | ModelCapabilities.Reasoning | ModelCapabilities.SystemRole
        | ModelCapabilities.UsageReporting;
}

/// <summary>Registers Anthropic Messages through the official Anthropic .NET SDK adapter.</summary>
public static class AnthropicProviderExtensions
{
    /// <summary>Registers an explicit Claude model ID. The caller supplies account-appropriate model and price data.</summary>
    public static SynapseBuilder UseAnthropic(
        this SynapseBuilder builder,
        string alias,
        string apiKey,
        string model,
        AnthropicOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        if (apiKey.Any(char.IsControl))
        {
            throw new ArgumentException("The API key contains control characters.", nameof(apiKey));
        }

        options ??= new AnthropicOptions();
        if (options.DefaultMaxOutputTokens is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "DefaultMaxOutputTokens must be positive.");
        }

        Uri? endpoint = options.Endpoint is null ? null : SynapseEndpointPolicy.ValidateBaseUri(options.Endpoint);
        var clientOptions = new global::Anthropic.Core.ClientOptions
        {
            ApiKey = apiKey,
            MaxRetries = 0,
            Timeout = Timeout.InfiniteTimeSpan
        };
        if (endpoint is not null)
        {
            clientOptions.BaseUrl = endpoint.AbsoluteUri.TrimEnd('/');
        }

        if (options.Transport is not null)
        {
            clientOptions.HttpClient = options.Transport;
        }

        var sdkClient = new AnthropicClient(clientOptions);
        IChatClient chat = options.DefaultMaxOutputTokens is { } defaultMax
            ? sdkClient.AsIChatClient(model, defaultMax)
            : sdkClient.AsIChatClient(model);
        var destination = endpoint is not null && SynapseEndpointPolicy.IsLoopback(endpoint)
            ? ModelDestination.Local
            : ModelDestination.Remote;
        var descriptor = new ModelDescriptor(alias, "anthropic", model, destination, options.Capabilities)
        {
            EndpointId = endpoint?.Authority ?? "api.anthropic.com",
            Deployment = options.Deployment ?? model,
            UnknownCapabilities = options.UnknownCapabilities,
            ExperimentalCapabilities = options.ExperimentalCapabilities,
            ContextWindowTokens = options.ContextWindowTokens,
            MaxOutputTokens = options.MaxOutputTokens,
            Price = options.Price,
            Region = options.Region,
            Provenance = options.Provenance ?? "Sunmeat.Synapse.Anthropic 1.0.0 / Anthropic SDK 13.21.0",
            LastVerified = options.LastVerified
        };
        return builder.UseChatClient(descriptor, chat, ownsClient: true, errorTranslator: AnthropicErrors.Translate);
    }
}

internal static class AnthropicErrors
{
    public static SynapseException? Translate(Exception exception)
    {
        if (exception is AnthropicApiException api)
        {
            return SynapseErrorMapper.FromStatus((int)api.StatusCode, "Anthropic");
        }

        return null;
    }
}
