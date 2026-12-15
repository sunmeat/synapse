using Sunmeat.Synapse.OpenAICompatible;

namespace Sunmeat.Synapse.XAI;

/// <summary>Explicit configuration for an xAI model alias using the documented OpenAI-compatible endpoint.</summary>
public sealed record XAIOptions
{
    /// <summary>Caller-supplied rates per million tokens.</summary>
    public TokenPrice? Price { get; init; }

    /// <summary>Declared capabilities. Defaults describe the official SDK adapter profile, not every Grok model.</summary>
    public ModelCapabilities Capabilities { get; init; } = DefaultCapabilities;

    /// <summary>Capabilities explicitly marked unknown or not certified by this package.</summary>
    public ModelCapabilities UnknownCapabilities { get; init; }

    /// <summary>Capabilities that are experimental for the chosen model.</summary>
    public ModelCapabilities ExperimentalCapabilities { get; init; }

    /// <summary>Optional trusted base URI; defaults to https://api.x.ai/v1.</summary>
    public Uri? Endpoint { get; init; }

    /// <summary>Optional caller-owned HttpClient. Synapse does not dispose it.</summary>
    public HttpClient? Transport { get; init; }

    /// <summary>Optional extra headers for a dedicated transport. Ignored when Transport is supplied.</summary>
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
    /// Profile defaults: chat, streaming, tools, JSON mode, JSON Schema, vision, reasoning, system role and usage.
    /// The profile is fixture-verified only; live xAI entitlement and model-specific features must be verified separately.
    /// </summary>
    public const ModelCapabilities DefaultCapabilities =
        ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.Tools | ModelCapabilities.JsonMode
        | ModelCapabilities.NativeJsonSchema | ModelCapabilities.Vision | ModelCapabilities.Reasoning
        | ModelCapabilities.SystemRole | ModelCapabilities.UsageReporting;
}

/// <summary>Registers an xAI/Grok profile over the shared OpenAI-compatible transport.</summary>
public static class XAIProviderExtensions
{
    private static readonly Uri DefaultEndpoint = new("https://api.x.ai/v1");

    /// <summary>Registers an explicit xAI model ID. No live account, model entitlement, or price is inferred.</summary>
    public static SynapseBuilder UseXAI(
        this SynapseBuilder builder,
        string alias,
        string apiKey,
        string model,
        XAIOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        options ??= new XAIOptions();
        var endpoint = options.Endpoint ?? DefaultEndpoint;
        var compatible = new OpenAICompatibleOptions
        {
            ApiKey = apiKey,
            ProviderName = "xai",
            Price = options.Price,
            Capabilities = options.Capabilities,
            UnknownCapabilities = options.UnknownCapabilities,
            ExperimentalCapabilities = options.ExperimentalCapabilities,
            Transport = options.Transport,
            Headers = options.Headers,
            ContextWindowTokens = options.ContextWindowTokens,
            MaxOutputTokens = options.MaxOutputTokens,
            Deployment = options.Deployment ?? model,
            Region = options.Region,
            Provenance = options.Provenance ?? "Sunmeat.Synapse.XAI 1.0.0 / xAI OpenAI-compatible endpoint (fixture verification only)",
            LastVerified = options.LastVerified
        };
        return builder.UseOpenAICompatible(alias, endpoint, model, compatible);
    }
}
