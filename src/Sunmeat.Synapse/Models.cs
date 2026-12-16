using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

/// <summary>Capabilities that can be declared for a concrete provider/model/endpoint registration.</summary>
[Flags]
public enum ModelCapabilities : long
{
    /// <summary>No capability is declared.</summary>
    None = 0,
    /// <summary>Non-streaming text or message chat.</summary>
    Chat = 1L << 0,
    /// <summary>Incremental chat responses.</summary>
    Streaming = 1L << 1,
    /// <summary>Function/tool declarations and tool-call responses.</summary>
    Tools = 1L << 2,
    /// <summary>More than one tool call in a single model turn.</summary>
    ParallelTools = 1L << 3,
    /// <summary>Provider JSON output mode without schema enforcement.</summary>
    JsonMode = 1L << 4,
    /// <summary>Provider-native JSON Schema constrained output.</summary>
    NativeJsonSchema = 1L << 5,
    /// <summary>Image input through representable Microsoft.Extensions.AI content.</summary>
    Vision = 1L << 6,
    /// <summary>Dense text embeddings.</summary>
    Embeddings = 1L << 7,
    /// <summary>Provider reasoning effort or summary controls.</summary>
    Reasoning = 1L << 8,
    /// <summary>System messages can be represented distinctly.</summary>
    SystemRole = 1L << 9,
    /// <summary>Developer messages can be represented distinctly.</summary>
    DeveloperRole = 1L << 10,
    /// <summary>Provider reports token usage.</summary>
    UsageReporting = 1L << 11,
    /// <summary>Provider-hosted tools are available through the underlying adapter.</summary>
    ProviderTools = 1L << 12
}

/// <summary>Confidence attached to one declared capability.</summary>
public enum CapabilityState
{
    /// <summary>Not declared; unknown is not a promise of support.</summary>
    Unsupported,
    /// <summary>Explicitly declared as supported for this registration.</summary>
    Supported,
    /// <summary>Support has not been established.</summary>
    Unknown,
    /// <summary>Opt-in support that may change between provider releases.</summary>
    Experimental
}

/// <summary>Configured locality classification of a destination.</summary>
public enum ModelDestination
{
    /// <summary>An explicitly configured loopback endpoint on the same host.</summary>
    Local,
    /// <summary>An external, LAN, or otherwise unverified destination.</summary>
    Remote
}

/// <summary>Caller-supplied token prices in one currency. Values are per million tokens.</summary>
public sealed record TokenPrice
{
    /// <summary>Creates a validated pricing record.</summary>
    public TokenPrice(decimal input, decimal output, decimal? cachedInput = null, string currency = "USD",
        Uri? source = null, DateOnly? effectiveDate = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(input);
        ArgumentOutOfRangeException.ThrowIfNegative(output);
        if (cachedInput is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cachedInput));
        }

        if (string.IsNullOrWhiteSpace(currency) || currency.Length != 3 || !currency.All(char.IsAsciiLetterUpper))
        {
            throw new ArgumentException("Currency must be an uppercase three-letter ISO code.", nameof(currency));
        }

        if (source is not null && (!source.IsAbsoluteUri || source.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("A price source must be an absolute HTTPS URI.", nameof(source));
        }

        Input = input;
        Output = output;
        CachedInput = cachedInput;
        Currency = currency;
        Source = source;
        EffectiveDate = effectiveDate;
    }

    /// <summary>Price per million ordinary input tokens.</summary>
    public decimal Input { get; }

    /// <summary>Price per million output tokens.</summary>
    public decimal Output { get; }

    /// <summary>Price per million cached input tokens, when known.</summary>
    public decimal? CachedInput { get; }

    /// <summary>Three-letter currency code. Synapse 1.0 budgets support USD only.</summary>
    public string Currency { get; }

    /// <summary>Optional source documenting the application-supplied price.</summary>
    public Uri? Source { get; }

    /// <summary>Optional date from which the application considers these rates effective.</summary>
    public DateOnly? EffectiveDate { get; }
}

/// <summary>Immutable, credential-free registration metadata for one alias.</summary>
public sealed record ModelDescriptor(
    string Alias,
    string Provider,
    string ModelId,
    ModelDestination Destination,
    ModelCapabilities Capabilities)
{
    /// <summary>Opaque, credential-free endpoint identity, such as a host name or deployment label.</summary>
    public string EndpointId { get; init; } = "default";

    /// <summary>Optional provider deployment identifier when it differs from the model ID.</summary>
    public string? Deployment { get; init; }

    /// <summary>Capabilities explicitly marked as not yet established; they are never treated as supported.</summary>
    public ModelCapabilities UnknownCapabilities { get; init; }

    /// <summary>Capabilities that are supported only experimentally for this registration.</summary>
    public ModelCapabilities ExperimentalCapabilities { get; init; }

    /// <summary>Optional context window in tokens, from application-verified documentation.</summary>
    public int? ContextWindowTokens { get; init; }

    /// <summary>Optional maximum output tokens accepted by the registration.</summary>
    public int? MaxOutputTokens { get; init; }

    /// <summary>Optional caller-supplied rates. Synapse never fetches prices automatically.</summary>
    public TokenPrice? Price { get; init; }

    /// <summary>Optional caller-supplied embedding rates when the embedding model differs from the chat model.</summary>
    public TokenPrice? EmbeddingPrice { get; init; }

    /// <summary>
    /// When true, native JSON Schema requests also set the Microsoft.Extensions.AI OpenAI adapter's "strict"
    /// additional property. Used by the OpenAI and OpenAI-compatible provider packages.
    /// </summary>
    public bool UseStrictJsonSchemaHint { get; init; }

    /// <summary>Optional data residency or deployment region label.</summary>
    public string? Region { get; init; }

    /// <summary>Where the capability and pricing declarations came from.</summary>
    public string Provenance { get; init; } = "application-declared";

    /// <summary>When the application last verified these declarations, when known.</summary>
    public DateTimeOffset? LastVerified { get; init; }

    /// <summary>Returns the declared state of a single capability flag.</summary>
    public CapabilityState GetCapabilityState(ModelCapabilities capability)
    {
        if (capability == ModelCapabilities.None || (capability & (capability - 1)) != 0)
        {
            throw new ArgumentException("Specify exactly one capability flag.", nameof(capability));
        }

        if ((Capabilities & capability) != 0)
        {
            return CapabilityState.Supported;
        }

        if ((ExperimentalCapabilities & capability) != 0)
        {
            return CapabilityState.Experimental;
        }

        return (UnknownCapabilities & capability) != 0 ? CapabilityState.Unknown : CapabilityState.Unsupported;
    }

    /// <summary>True when every required flag is explicitly supported.</summary>
    public bool Supports(ModelCapabilities required) => (Capabilities & required) == required;
}

/// <summary>Capabilities and constraints used to filter model candidates without executing inference.</summary>
public sealed record ModelRequirements
{
    /// <summary>Require incremental output.</summary>
    public bool Streaming { get; init; }

    /// <summary>Require either JSON mode or native JSON Schema output.</summary>
    public bool StructuredOutput { get; init; }

    /// <summary>Require function/tool declarations.</summary>
    public bool Tools { get; init; }

    /// <summary>Require embeddings.</summary>
    public bool Embeddings { get; init; }

    /// <summary>Require image input.</summary>
    public bool Vision { get; init; }

    /// <summary>Require reasoning controls.</summary>
    public bool Reasoning { get; init; }

    /// <summary>Additional flags that must all be supported.</summary>
    public ModelCapabilities RequiredCapabilities { get; init; }

    /// <summary>Restrict candidates to destinations classified as local.</summary>
    public DataPolicy DataPolicy { get; init; }

    /// <summary>Restrict candidates to these aliases.</summary>
    public IReadOnlyCollection<string>? AllowedAliases { get; init; }

    /// <summary>Require at least this advertised context window.</summary>
    public int? MinimumContextTokens { get; init; }
}

/// <summary>Application-controlled destination policy. Unknown policy values fail closed.</summary>
public enum DataPolicy
{
    /// <summary>Use the configured routes without an additional locality restriction.</summary>
    Default,
    /// <summary>Only explicitly configured loopback destinations may receive data.</summary>
    LocalOnly
}

/// <summary>How structured output should be constrained by the provider.</summary>
public enum StructuredOutputMode
{
    /// <summary>Request provider-native JSON Schema enforcement.</summary>
    NativeSchema,
    /// <summary>Request provider JSON mode without claiming schema enforcement.</summary>
    JsonMode,
    /// <summary>Use prompt-only best effort and local validation.</summary>
    PromptOnly
}

/// <summary>Options for one structured-output operation.</summary>
public sealed record StructuredOutputOptions
{
    /// <summary>Preferred enforcement mode. Native JSON Schema is the strict default.</summary>
    public StructuredOutputMode Mode { get; init; } = StructuredOutputMode.NativeSchema;

    /// <summary>Allow an explicit, warned downgrade when the requested mode is not supported.</summary>
    public bool AllowFallback { get; init; }

    /// <summary>Optional schema name passed to providers that support it.</summary>
    public string? SchemaName { get; init; }

    /// <summary>Optional schema description passed to providers that support it.</summary>
    public string? SchemaDescription { get; init; }

    /// <summary>Number of corrected-output calls after invalid JSON; zero disables repair.</summary>
    public int RepairAttempts { get; init; }
}

/// <summary>Controls whether Synapse may execute returned local function calls.</summary>
public enum ToolExecutionMode
{
    /// <summary>Return tool-call content to the caller without executing it.</summary>
    Manual,
    /// <summary>Execute allowlisted functions after approval, with bounded rounds and calls.</summary>
    Auto
}

/// <summary>Approval callback invoked before an auto tool call. The application owns authorization decisions.</summary>
public delegate ValueTask<bool> ToolApprovalCallback(ToolApprovalRequest request, CancellationToken cancellationToken);

/// <summary>Sanitized description of a requested local function call awaiting approval.</summary>
public sealed record ToolApprovalRequest(FunctionCallContent Call, AIFunction Function, int Round);

/// <summary>Cache handling for one operation.</summary>
public enum CacheMode
{
    /// <summary>Bypass any configured cache.</summary>
    Bypass,
    /// <summary>Use the configured cache when the operation is cacheable.</summary>
    Use
}

/// <summary>Options applied to a single Synapse operation. The client copies the values it needs at admission.</summary>
public sealed record SynapseRequestOptions
{
    /// <summary>Explicit alias; overrides the builder's default and ordered routing preference.</summary>
    public string? Model { get; init; }

    /// <summary>Additional aliases that may receive the request after a transient failure, in priority order.</summary>
    public IReadOnlyList<string> FallbackModels { get; init; } = [];

    /// <summary>Optional allowlist. Null permits the configured route policy to choose.</summary>
    public IReadOnlyCollection<string>? AllowedAliases { get; init; }

    /// <summary>Strict destination policy. <see cref="DataPolicy.LocalOnly"/> never falls back to a remote endpoint.</summary>
    public DataPolicy DataPolicy { get; init; }

    /// <summary>Extra supported capabilities required for this operation.</summary>
    public ModelCapabilities RequiredCapabilities { get; init; }

    /// <summary>End-to-end deadline including retries, queueing and tool rounds.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>Per-attempt deadline, never longer than the remaining total deadline.</summary>
    public TimeSpan? AttemptTimeout { get; init; }

    /// <summary>
    /// Manual USD reservation per provider attempt. When set, it takes precedence over calculated token estimates.
    /// </summary>
    public decimal? CostReservation { get; init; }

    /// <summary>Transient retries per route, from zero to two. Disabled by default.</summary>
    public int TransientRetries { get; init; }

    /// <summary>Structured output settings for typed or explicit-schema APIs.</summary>
    public StructuredOutputOptions? StructuredOutput { get; init; }

    /// <summary>Functions available to the model. Manual mode only returns calls.</summary>
    public IReadOnlyList<AIFunction>? Tools { get; init; }

    /// <summary>Tool execution behavior. Auto is opt-in and requires an approval callback.</summary>
    public ToolExecutionMode ToolExecution { get; init; } = ToolExecutionMode.Manual;

    /// <summary>Approval callback required before every auto-mode local function invocation.</summary>
    public ToolApprovalCallback? ApproveToolCall { get; init; }

    /// <summary>Maximum model round trips in auto tool mode, from one to eight.</summary>
    public int MaxToolRounds { get; init; } = 4;

    /// <summary>Maximum total function invocations in auto tool mode, from one to thirty-two.</summary>
    public int MaxToolCalls { get; init; } = 8;

    /// <summary>Maximum UTF-8 bytes of a serialized tool result returned to a model.</summary>
    public int MaxToolResultBytes { get; init; } = 64 * 1024;

    /// <summary>Request cache handling. The cache must also be enabled on the builder.</summary>
    public CacheMode CacheMode { get; init; } = CacheMode.Bypass;

    /// <summary>Application-verified tenant partition used for cache isolation. Never taken from model output.</summary>
    public string? CachePartition { get; init; }

    /// <summary>
    /// Application-verified tenant partition for local rate-limit buckets. Required when the limiter uses PerTenant.
    /// </summary>
    public string? RateLimitPartition { get; init; }
}

internal static class RequestValidation
{
    public static void Validate(SynapseRequestOptions options)
    {
        if (options.Timeout is { } timeout && timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Timeout must be positive.");
        }

        if (options.AttemptTimeout is { } attempt && attempt <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "AttemptTimeout must be positive.");
        }

        if (options.TransientRetries is < 0 or > 2)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "TransientRetries must be between zero and two.");
        }

        if (options.CostReservation is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "CostReservation must be positive when supplied.");
        }

        if (options.MaxToolRounds is < 1 or > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "MaxToolRounds must be between one and eight.");
        }

        if (options.MaxToolCalls is < 1 or > 32)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "MaxToolCalls must be between one and thirty-two.");
        }

        if (options.MaxToolResultBytes is < 1 or > 1024 * 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "MaxToolResultBytes must be between one byte and one MiB.");
        }

        if (options.StructuredOutput is { } structured)
        {
            if (!Enum.IsDefined(structured.Mode))
            {
                throw new ArgumentOutOfRangeException(nameof(options), "Structured output mode is not defined.");
            }

            if (structured.RepairAttempts is < 0 or > 2)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "RepairAttempts must be between zero and two.");
            }

            if (structured.SchemaName?.Length > 64 || structured.SchemaDescription?.Length > 1024)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "Structured output schema metadata is too long.");
            }
        }

        if (options.CacheMode == CacheMode.Use &&
            (string.IsNullOrWhiteSpace(options.CachePartition) || options.CachePartition.Length > 256))
        {
            throw new ArgumentException("Cached requests require an explicit tenant partition of at most 256 characters.", nameof(options));
        }

        if (options.RateLimitPartition is { } partition && (string.IsNullOrWhiteSpace(partition) || partition.Length > 128))
        {
            throw new ArgumentException("RateLimitPartition must be non-empty and at most 128 characters when supplied.", nameof(options));
        }
    }
}
