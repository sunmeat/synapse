using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

/// <summary>Semantic outcome of a completed model operation.</summary>
public enum SynapseStatus
{
    /// <summary>A complete, usable model response.</summary>
    Success,
    /// <summary>The provider reported a refusal. No alternate provider is tried automatically.</summary>
    Refused,
    /// <summary>The response ended before a complete answer, typically at the output limit.</summary>
    Incomplete,
    /// <summary>The provider blocked or filtered the request or output.</summary>
    Blocked,
    /// <summary>The operation failed. Failures are normally raised as <see cref="SynapseException"/>.</summary>
    Failed,
    /// <summary>The operation was cancelled.</summary>
    Cancelled
}

/// <summary>Where a normalized usage value came from.</summary>
public enum UsageSource
{
    /// <summary>No usable usage was reported.</summary>
    Unavailable,
    /// <summary>The provider reported token counts.</summary>
    Reported,
    /// <summary>A local approximation was used. Synapse 1.0 does not present approximations as reported usage.</summary>
    Estimated,
    /// <summary>The value was served from Synapse's exact-response cache, not from a new provider call.</summary>
    Cached
}

/// <summary>Normalized, nullable token usage. Missing values stay null.</summary>
public sealed record SynapseUsage(
    long? InputTokens,
    long? OutputTokens,
    long? TotalTokens,
    long? CachedInputTokens,
    long? ReasoningTokens,
    UsageSource Source)
{
    /// <summary>Unavailable usage, with no fabricated zeroes.</summary>
    public static SynapseUsage Unavailable { get; } =
        new(null, null, null, null, null, UsageSource.Unavailable);

    internal static SynapseUsage From(UsageDetails? usage)
    {
        if (usage is null)
        {
            return Unavailable;
        }

        static long? Clean(long? value) => value is >= 0 ? value : null;

        var input = Clean(usage.InputTokenCount);
        var output = Clean(usage.OutputTokenCount);
        var total = Clean(usage.TotalTokenCount);
        var cached = Clean(usage.CachedInputTokenCount);
        var reasoning = Clean(usage.ReasoningTokenCount);
        return input is null && output is null && total is null && cached is null && reasoning is null
            ? Unavailable
            : new(input, output, total, cached, reasoning, UsageSource.Reported);
    }

    internal static SynapseUsage Sum(IReadOnlyList<SynapseUsage> values)
    {
        if (values.Count == 0)
        {
            return Unavailable;
        }

        static long? Add(long? current, long? next) => current is null || next is null ? null : checked(current.Value + next.Value);

        long? input = 0, output = 0, total = 0, cached = 0, reasoning = 0;
        var any = false;
        foreach (var value in values)
        {
            if (value.Source == UsageSource.Unavailable)
            {
                any = true;
                input = output = total = cached = reasoning = null;
                continue;
            }

            if (!any)
            {
                input = value.InputTokens;
                output = value.OutputTokens;
                total = value.TotalTokens;
                cached = value.CachedInputTokens;
                reasoning = value.ReasoningTokens;
                any = true;
            }
            else
            {
                input = Add(input, value.InputTokens);
                output = Add(output, value.OutputTokens);
                total = Add(total, value.TotalTokens);
                cached = Add(cached, value.CachedInputTokens);
                reasoning = Add(reasoning, value.ReasoningTokens);
            }
        }

        return input is null && output is null && total is null && cached is null && reasoning is null
            ? Unavailable
            : new(input, output, total, cached, reasoning, UsageSource.Reported);
    }
}

/// <summary>Application-side estimate with explicit provenance. It is not a provider invoice.</summary>
public sealed record SynapseCost(decimal? Amount, string Currency = "USD", bool IsEstimate = true, bool BillingUnknown = false)
{
    /// <summary>An unknown cost. Unknown is never converted to zero.</summary>
    public static SynapseCost Unknown(string currency = "USD", bool billingUnknown = false) =>
        new(null, currency, true, billingUnknown);

    /// <summary>True when an amount is present.</summary>
    public bool IsKnown => Amount is not null;

    internal static SynapseCost Add(SynapseCost left, SynapseCost right)
    {
        if (!left.IsKnown || !right.IsKnown || !string.Equals(left.Currency, right.Currency, StringComparison.Ordinal))
        {
            return Unknown(left.Currency, left.BillingUnknown || right.BillingUnknown);
        }

        return new(left.Amount!.Value + right.Amount!.Value, left.Currency, true, left.BillingUnknown || right.BillingUnknown);
    }
}

/// <summary>One actual provider submission. Failed or ambiguous attempts remain visible.</summary>
public sealed record SynapseAttempt(
    int Sequence,
    string Alias,
    bool Succeeded,
    FailureKind? Failure,
    TimeSpan Latency,
    string? ModelId = null,
    string? ProviderRequestId = null,
    decimal? EstimatedCost = null,
    bool BillingUnknown = false,
    bool Retryable = false);

/// <summary>Rich immutable result of one Synapse operation.</summary>
public sealed record SynapseResponse(
    string RequestId,
    string Alias,
    ModelDescriptor Model,
    ChatResponse Response,
    SynapseStatus Status,
    IReadOnlyList<SynapseAttempt> Attempts,
    SynapseUsage Usage,
    SynapseCost Cost,
    TimeSpan Latency,
    IReadOnlyList<string> Warnings)
{
    /// <summary>Convenience access to the provider response's concatenated text.</summary>
    public string Text => Response.Text;

    /// <summary>Provider-reported response model, falling back to the registered model ID.</summary>
    public string ActualModelId => string.IsNullOrWhiteSpace(Response.ModelId) ? Model.ModelId : Response.ModelId;

    /// <summary>Provider request or response ID when the underlying adapter exposes it.</summary>
    public string? ProviderRequestId => Response.ResponseId;

    /// <summary>True when this response was served from Synapse's exact-response cache.</summary>
    public bool CacheHit { get; init; }

    /// <summary>Enforcement actually selected for a structured-output operation.</summary>
    public StructuredOutputMode? StructuredMode { get; init; }

    /// <summary>Provider-specific Microsoft.Extensions.AI additional properties, untouched by Synapse.</summary>
    public AdditionalPropertiesDictionary? AdditionalProperties => Response.AdditionalProperties;
}

/// <summary>A typed update from <see cref="ISynapseClient.StreamAsync(string, SynapseRequestOptions?, ChatOptions?, CancellationToken)"/>.</summary>
public sealed record SynapseStreamUpdate(
    string Alias,
    string? TextDelta,
    IReadOnlyList<AIContent> Contents,
    ChatFinishReason? FinishReason,
    bool IsFinal,
    SynapseStatus? Status,
    TimeSpan Elapsed,
    TimeSpan? TimeToFirstUpdate)
{
    /// <summary>Normalized usage on the final update when reported; otherwise null.</summary>
    public SynapseUsage? Usage { get; init; }

    internal ChatResponseUpdate? RawUpdate { get; init; }
}

/// <summary>A validated typed structured-output value and the response that produced it.</summary>
public sealed record SynapseStructuredResult<T>(
    T Value,
    SynapseResponse Response,
    StructuredOutputMode Mode);

/// <summary>One independently reported model result from a comparison.</summary>
public sealed record SynapseComparisonItem(string Alias, SynapseResponse? Response, SynapseException? Error)
{
    /// <summary>True when the model completed with usable output.</summary>
    public bool Succeeded => Response is not null;

    /// <summary>Status of the item; failures use <see cref="SynapseStatus.Failed"/>.</summary>
    public SynapseStatus Status => Response?.Status ?? SynapseStatus.Failed;
}

/// <summary>Stable, sanitized failure categories.</summary>
public enum FailureKind
{
    /// <summary>Invalid or missing client configuration.</summary>
    Configuration,
    /// <summary>Credentials were missing, rejected, or not valid for the destination.</summary>
    Authentication,
    /// <summary>The credential is valid but not permitted to perform the operation.</summary>
    Authorization,
    /// <summary>The provider throttled the request; retry only when policy permits.</summary>
    RateLimited,
    /// <summary>The chosen model or adapter lacks a required capability.</summary>
    CapabilityUnsupported,
    /// <summary>The request arguments or messages are invalid.</summary>
    InvalidRequest,
    /// <summary>A network or transport failure occurred.</summary>
    Transport,
    /// <summary>The provider was unavailable or overloaded.</summary>
    ProviderUnavailable,
    /// <summary>A total or per-attempt deadline elapsed.</summary>
    Timeout,
    /// <summary>The caller cancelled the operation.</summary>
    Cancelled,
    /// <summary>The provider refused the request.</summary>
    Refusal,
    /// <summary>The provider blocked or filtered content.</summary>
    ContentBlocked,
    /// <summary>Structured output was not valid JSON or failed schema validation.</summary>
    InvalidStructuredOutput,
    /// <summary>A local budget policy denied admission.</summary>
    BudgetExceeded,
    /// <summary>A destination policy denied the operation. No remote call was made.</summary>
    DataPolicyDenied,
    /// <summary>A local function failed or violated the execution limits.</summary>
    ToolFailed,
    /// <summary>A stream failed after at least one update was delivered.</summary>
    PartialStream,
    /// <summary>An exception could not be classified safely.</summary>
    Unknown,
    /// <summary>A provider returned an invalid or unusable response.</summary>
    InvalidResponse
}

/// <summary>Sanitized Synapse failure. Messages never include prompts, tool arguments, credentials, or raw provider bodies.</summary>
public sealed class SynapseException : Exception
{
    /// <summary>Creates a normalized failure.</summary>
    public SynapseException(
        FailureKind kind,
        string message,
        int? statusCode = null,
        string? providerErrorCode = null,
        TimeSpan? retryAfter = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
        StatusCode = statusCode;
        ProviderErrorCode = providerErrorCode;
        RetryAfter = retryAfter;
    }

    /// <summary>Normalized category.</summary>
    public FailureKind Kind { get; }

    /// <summary>HTTP status when one was observed.</summary>
    public int? StatusCode { get; }

    /// <summary>Safe provider error code or type label, never the raw response body.</summary>
    public string? ProviderErrorCode { get; }

    /// <summary>Server-requested delay, capped and honored only within retry policy and the total deadline.</summary>
    public TimeSpan? RetryAfter { get; }

    /// <summary>Attempts recorded before this failure, when applicable.</summary>
    public IReadOnlyList<SynapseAttempt> Attempts { get; private set; } = [];

    /// <summary>True for failures that may be retried or failed over when explicitly enabled.</summary>
    public bool IsTransient => Kind is FailureKind.RateLimited or FailureKind.ProviderUnavailable
        or FailureKind.Transport or FailureKind.Timeout;

    internal SynapseException WithAttempts(IReadOnlyList<SynapseAttempt> attempts)
    {
        Attempts = attempts;
        return this;
    }
}

/// <summary>Maps provider HTTP statuses to sanitized Synapse failures without exposing response bodies.</summary>
public static class SynapseErrorMapper
{
    /// <summary>Creates a normalized failure from an HTTP status and optional Retry-After header.</summary>
    public static SynapseException FromStatus(int statusCode, string provider, string? retryAfterHeader = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        var kind = statusCode switch
        {
            401 => FailureKind.Authentication,
            402 or 403 => FailureKind.Authorization,
            408 or 425 or 429 => statusCode == 429 ? FailureKind.RateLimited : FailureKind.ProviderUnavailable,
            >= 500 => FailureKind.ProviderUnavailable,
            400 or 404 or 405 or 409 or 413 or 415 or 422 => FailureKind.InvalidRequest,
            300 or 301 or 302 or 303 or 307 or 308 => FailureKind.Transport,
            _ => FailureKind.Unknown
        };
        var retryAfter = ParseRetryAfter(retryAfterHeader);
        var message = kind switch
        {
            FailureKind.Authentication => "The provider rejected the credential (HTTP " + statusCode + ").",
            FailureKind.Authorization => "The provider denied the operation (HTTP " + statusCode + ").",
            FailureKind.RateLimited => "The provider rate-limited the request (HTTP 429).",
            FailureKind.ProviderUnavailable => "The provider is unavailable or overloaded (HTTP " + statusCode + ").",
            FailureKind.InvalidRequest => "The provider rejected the request (HTTP " + statusCode + ").",
            FailureKind.Transport => "The provider returned an unexpected redirect or transport response.",
            _ => "The provider returned an unsuccessful HTTP status (" + statusCode + ")."
        };
        return new SynapseException(kind, message, statusCode, "http_" + statusCode.ToString(System.Globalization.CultureInfo.InvariantCulture), retryAfter);
    }

    /// <summary>Parses a Retry-After delta-seconds or HTTP-date value. Invalid values are ignored.</summary>
    public static TimeSpan? ParseRetryAfter(string? header)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            return null;
        }

        header = header.Trim();
        if (int.TryParse(header, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var seconds))
        {
            return seconds >= 0 ? TimeSpan.FromSeconds(seconds) : null;
        }

        return DateTimeOffset.TryParse(header, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out var date)
            ? date - DateTimeOffset.UtcNow is { } delay && delay > TimeSpan.Zero ? delay : TimeSpan.Zero
            : null;
    }
}

internal static class ResponseClassification
{
    public static SynapseStatus Classify(ChatResponse response)
    {
        var errors = response.Messages.SelectMany(message => message.Contents).OfType<ErrorContent>().ToArray();
        if (errors.Length > 0)
        {
            if (errors.Any(error => Contains(error.ErrorCode, "refus") || Contains(error.Message, "refus")))
            {
                return SynapseStatus.Refused;
            }

            if (errors.Any(error => Contains(error.ErrorCode, "filter") || Contains(error.ErrorCode, "block")
                    || Contains(error.ErrorCode, "safety") || Contains(error.Message, "content filter")
                    || Contains(error.Message, "safety")))
            {
                return SynapseStatus.Blocked;
            }

            return SynapseStatus.Failed;
        }

        if (response.FinishReason == ChatFinishReason.ContentFilter)
        {
            return SynapseStatus.Blocked;
        }

        if (response.FinishReason == ChatFinishReason.Length)
        {
            return SynapseStatus.Incomplete;
        }

        return SynapseStatus.Success;
    }

    public static SynapseException FailureFor(SynapseStatus status, string? providerMessage = null)
    {
        var safe = providerMessage is null ? "" : " The provider reported: " + Sanitize(providerMessage);
        return status switch
        {
            SynapseStatus.Refused => new(FailureKind.Refusal, "The model refused the request." + safe),
            SynapseStatus.Blocked => new(FailureKind.ContentBlocked, "The provider blocked the request or output." + safe),
            SynapseStatus.Incomplete => new(FailureKind.InvalidResponse, "The model response is incomplete." + safe),
            SynapseStatus.Failed => new(FailureKind.Unknown, "The model returned an error response." + safe),
            _ => new(FailureKind.Unknown, "The model did not return a usable response." + safe)
        };
    }

    private static string Sanitize(string message) => message.ReplaceLineEndings(" ").Trim() is { Length: > 300 } value
        ? value[..300] : message.ReplaceLineEndings(" ").Trim();

    private static bool Contains(string? value, string fragment) =>
        value?.Contains(fragment, StringComparison.OrdinalIgnoreCase) == true;
}

internal static class ExceptionNormalizer
{
    public static SynapseException Normalize(Exception exception, Func<Exception, SynapseException?>? translator, CancellationToken callerToken)
    {
        if (exception is SynapseException synapse)
        {
            return synapse;
        }

        var translated = translator?.Invoke(exception);
        if (translated is not null)
        {
            return translated;
        }

        if (exception is OperationCanceledException && callerToken.IsCancellationRequested)
        {
            return new(FailureKind.Cancelled, "The operation was cancelled by the caller.", innerException: exception);
        }

        if (exception is OperationCanceledException or TimeoutException)
        {
            return new(FailureKind.Timeout, "The model operation exceeded its deadline.", innerException: exception);
        }

        if (exception is HttpRequestException http)
        {
            return new(FailureKind.Transport, "The model endpoint could not be reached.", http.StatusCode is { } code ? (int)code : null, innerException: exception);
        }

        if (exception is JsonException)
        {
            return new(FailureKind.InvalidResponse, "The model endpoint returned malformed JSON.", innerException: exception);
        }

        return new(FailureKind.Unknown, "The model operation failed with an unclassified provider or client error.", innerException: exception);
    }
}
