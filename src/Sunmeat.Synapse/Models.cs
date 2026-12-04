using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

/// <summary>Capabilities explicitly declared for a configured model and endpoint.</summary>
[Flags]
public enum ModelCapabilities
{
    /// <summary>No declared capability.</summary>
    None = 0,
    /// <summary>Text chat.</summary>
    Chat = 1,
    /// <summary>Incremental chat responses.</summary>
    Streaming = 2,
    /// <summary>JSON output supported by the supplied client.</summary>
    Json = 4,
    /// <summary>Function calls supported by the supplied client.</summary>
    Tools = 8,
    /// <summary>Dense text embeddings.</summary>
    Embeddings = 16
}

/// <summary>Configured data destination classification.</summary>
public enum ModelDestination
{
    /// <summary>Loopback service on the same host.</summary>
    Local,
    /// <summary>An external or otherwise unverified destination.</summary>
    Remote
}

/// <summary>USD per million input and output tokens, supplied by the application.</summary>
public sealed record TokenPrice(decimal Input, decimal Output);

/// <summary>Credential-free model registration metadata.</summary>
public sealed record ModelDescriptor(
    string Alias, string Provider, string ModelId, ModelDestination Destination,
    ModelCapabilities Capabilities, TokenPrice? Price = null);

/// <summary>Routing and policy applied to one operation.</summary>
public sealed record SynapseRequestOptions
{
    /// <summary>Preferred alias; defaults to the builder configuration.</summary>
    public string? Model { get; init; }

    /// <summary>Additional aliases that may receive the request, in priority order.</summary>
    public IReadOnlyList<string> FallbackModels { get; init; } = [];

    /// <summary>Explicit allowlist. A null value allows the selected aliases.</summary>
    public IReadOnlyCollection<string>? AllowedModels { get; init; }

    /// <summary>Exclude destinations classified as remote.</summary>
    public bool LocalOnly { get; init; }

    /// <summary>Required capabilities, in addition to the operation's requirements.</summary>
    public ModelCapabilities RequiredCapabilities { get; init; }

    /// <summary>End-to-end timeout including time waiting for concurrency capacity.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>Reservation in USD per attempted request when a budget is configured.</summary>
    public decimal? CostReservation { get; init; }

    /// <summary>Transient retries per route, limited to two and disabled by default.</summary>
    public int TransientRetries { get; init; }
}

/// <summary>Eligibility of a requested route, reported in evaluation order.</summary>
public sealed record RouteDecision(string Alias, bool Eligible, string Reason);

/// <summary>One attempted chat request.</summary>
public sealed record ChatAttempt(string Alias, FailureKind? Failure);

/// <summary>Standard response with routing and application-estimated usage cost.</summary>
public sealed record SynapseChatResult(
    ModelDescriptor Model, ChatResponse Response, IReadOnlyList<ChatAttempt> Attempts, decimal? EstimatedCost);

/// <summary>Normalized errors that contain no provider payload or credentials.</summary>
public enum FailureKind
{
    /// <summary>Credentials were rejected.</summary>
    Authentication,
    /// <summary>The endpoint throttled the request.</summary>
    RateLimited,
    /// <summary>The endpoint or network was unavailable.</summary>
    Unavailable,
    /// <summary>The endpoint rejected the request.</summary>
    Rejected,
    /// <summary>The response failed protocol or local output validation.</summary>
    InvalidResponse,
    /// <summary>No model met the route policy.</summary>
    NoRoute,
    /// <summary>The budget could not reserve this request.</summary>
    BudgetDenied
}

/// <summary>A sanitized failure, optionally with a provider HTTP status.</summary>
public sealed class SynapseException(FailureKind kind, string message, int? statusCode = null) : Exception(message)
{
    /// <summary>Normalized reason.</summary>
    public FailureKind Kind { get; } = kind;

    /// <summary>HTTP status where available.</summary>
    public int? StatusCode { get; } = statusCode;

    internal bool IsTransient => Kind is FailureKind.RateLimited or FailureKind.Unavailable;
}
