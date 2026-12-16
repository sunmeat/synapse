using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

/// <summary>Factory for unified model clients and Microsoft.Extensions.AI interoperability.</summary>
public static class Synapse
{
    /// <summary>Starts explicit local configuration. No provider, process, download, or network call is started here.</summary>
    public static SynapseBuilder Create() => new();

    /// <summary>Wraps an existing chat client as the conservative default alias without making a request.</summary>
    public static SynapseClient FromChatClient(IChatClient chatClient, bool ownsClient = false)
    {
        ArgumentNullException.ThrowIfNull(chatClient);
        return Create().UseChatClient(
            new ModelDescriptor("default", "custom", "client-supplied", ModelDestination.Remote,
                ModelCapabilities.Chat | ModelCapabilities.Streaming),
            chatClient, ownsClient).Build();
    }
}

/// <summary>Configures explicitly named models and transfers them into one immutable client snapshot on Build.</summary>
public sealed class SynapseBuilder
{
    private readonly List<ModelRegistration> registrations = [];
    private readonly Dictionary<string, ModelRegistration> models = new(StringComparer.OrdinalIgnoreCase);
    private string? primary;
    private RoutingPolicy? routing;
    private FallbackPolicy? fallback;
    private BudgetPolicy? budgetPolicy;
    private RateLimitPolicy? rateLimitPolicy;
    private int concurrency = 8;
    private CacheConfiguration? cache;
    private TimeProvider timeProvider = TimeProvider.System;
    private RetryOptions retry = new(TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(2), 0.2);
    private bool built;

    /// <summary>
    /// Registers a caller-supplied chat client and optional embedding generator. Ownership must be explicit.
    /// </summary>
    public SynapseBuilder UseChatClient(
        ModelDescriptor descriptor,
        IChatClient client,
        bool ownsClient = false,
        IEmbeddingGenerator<string, Embedding<float>>? embeddings = null,
        bool ownsEmbeddings = false,
        ITokenEstimator? tokenEstimator = null,
        Func<Exception, SynapseException?>? errorTranslator = null)
    {
        Mutable();
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(descriptor.Alias);
        ArgumentException.ThrowIfNullOrWhiteSpace(descriptor.Provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(descriptor.ModelId);
        if (descriptor.ContextWindowTokens is <= 0 || descriptor.MaxOutputTokens is <= 0)
        {
            throw new ArgumentException("Advertised context and output limits must be positive.", nameof(descriptor));
        }

        if (descriptor.Capabilities.HasFlag(ModelCapabilities.Embeddings) && embeddings is null)
        {
            throw new ArgumentException("An embedding generator is required when the descriptor declares Embeddings.", nameof(descriptor));
        }

        if (embeddings is not null && !descriptor.Capabilities.HasFlag(ModelCapabilities.Embeddings))
        {
            throw new ArgumentException("Declare ModelCapabilities.Embeddings when supplying an embedding generator.", nameof(descriptor));
        }

        if (models.ContainsKey(descriptor.Alias))
        {
            throw new ArgumentException("Model aliases must be unique.", nameof(descriptor));
        }

        var registration = new ModelRegistration(descriptor, new(client, ownsClient, embeddings, ownsEmbeddings,
            tokenEstimator ?? Utf8ByteTokenEstimator.Instance, errorTranslator));
        models.Add(descriptor.Alias, registration);
        registrations.Add(registration);
        return this;
    }

    /// <summary>Sets the alias used when no explicit request model or routing preference selects one.</summary>
    public SynapseBuilder Default(string alias)
    {
        Mutable();
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        primary = alias;
        return this;
    }

    /// <summary>Limits simultaneous operations, including held streaming enumerators.</summary>
    public SynapseBuilder WithConcurrency(int limit)
    {
        Mutable();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 1024);
        concurrency = limit;
        return this;
    }

    /// <summary>Enables atomic local admission control with a caller-configured USD policy.</summary>
    public SynapseBuilder Budget(Action<BudgetBuilder> configure)
    {
        Mutable();
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new BudgetBuilder();
        configure(builder);
        budgetPolicy = builder.Build();
        return this;
    }

    /// <summary>Sets a fixed local budget ceiling in USD, using the strict unknown-cost default.</summary>
    public SynapseBuilder WithBudget(decimal limitUsd)
    {
        Mutable();
        if (limitUsd < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limitUsd));
        }

        budgetPolicy = new BudgetPolicy { MaxPerMonth = limitUsd, RejectUnknownCost = true };
        return this;
    }

    /// <summary>Enables process-local request-window, concurrency, provider/model and tenant-local rate limits.</summary>
    public SynapseBuilder RateLimit(Action<RateLimitBuilder> configure)
    {
        Mutable();
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new RateLimitBuilder();
        configure(builder);
        rateLimitPolicy = builder.Build();
        return this;
    }

    /// <summary>Enables the opt-in bounded exact-response cache. Requests opt in individually.</summary>
    public SynapseBuilder WithCache(int capacity, TimeSpan ttl)
    {
        Mutable();
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(capacity, 1024);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(ttl, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ttl, TimeSpan.FromDays(1));
        cache = new CacheConfiguration(capacity, ttl);
        return this;
    }

    /// <summary>Sets the deterministic routing preference used when a request does not name an explicit alias.</summary>
    public SynapseBuilder Routing(Action<RoutingBuilder> configure)
    {
        Mutable();
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new RoutingBuilder();
        configure(builder);
        routing = builder.Build();
        return this;
    }

    /// <summary>Enables opt-in bounded fallback across explicitly allowed aliases after transient failures.</summary>
    public SynapseBuilder Fallback(Action<FallbackBuilder> configure)
    {
        Mutable();
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new FallbackBuilder();
        configure(builder);
        fallback = builder.Build();
        return this;
    }

    /// <summary>Configures bounded retry backoff. SDK-internal retries are disabled by every built-in provider.</summary>
    public SynapseBuilder Retry(Action<RetryOptionsBuilder> configure)
    {
        Mutable();
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new RetryOptionsBuilder();
        configure(builder);
        retry = builder.Build();
        return this;
    }

    /// <summary>Sets the clock used for budgets, cache expiry, and retry delays. Defaults to TimeProvider.System.</summary>
    public SynapseBuilder WithTimeProvider(TimeProvider provider)
    {
        Mutable();
        ArgumentNullException.ThrowIfNull(provider);
        timeProvider = provider;
        return this;
    }

    /// <summary>Validates local configuration and transfers explicitly owned resources into an immutable snapshot.</summary>
    public SynapseClient Build()
    {
        Mutable();
        if (registrations.Count == 0)
        {
            throw new InvalidOperationException("Register at least one model before building the client.");
        }

        var selected = primary ?? (registrations.Count == 1 ? registrations[0].Descriptor.Alias : null);
        if (selected is null || !models.ContainsKey(selected))
        {
            throw new InvalidOperationException("A registered default model is required.");
        }

        if (routing is { Mode: RoutingMode.OrderedPreference } && routing.Order.Count == 0)
        {
            throw new InvalidOperationException("Ordered routing requires at least one Prefer alias.");
        }

        if (routing is not null && routing.Order.Any(alias => !models.ContainsKey(alias)))
        {
            throw new InvalidOperationException("Every routing preference alias must be registered.");
        }

        if (fallback is not null && fallback.AllowedAliases.Any(alias => !models.ContainsKey(alias)))
        {
            throw new InvalidOperationException("Every fallback alias must be registered.");
        }

        if (rateLimitPolicy is not null)
        {
            if (rateLimitPolicy.ProviderLimits.Keys.Any(provider =>
                    !registrations.Any(registration =>
                        string.Equals(registration.Descriptor.Provider, provider, StringComparison.OrdinalIgnoreCase))))
            {
                throw new InvalidOperationException("Every provider rate-limit name must match a registered provider.");
            }

            if (rateLimitPolicy.ModelLimits.Keys.Any(alias => !models.ContainsKey(alias)))
            {
                throw new InvalidOperationException("Every model rate-limit alias must be registered.");
            }
        }

        var ledger = budgetPolicy is null ? null : new BudgetLedger(budgetPolicy, timeProvider);
        built = true;
        return new SynapseClient(
            registrations.ToArray(),
            models[selected].Descriptor.Alias,
            concurrency,
            ledger,
            budgetPolicy,
            cache is null ? null : new ExactResponseCache(cache.Capacity, cache.Ttl, timeProvider),
            routing,
            fallback,
            retry,
            timeProvider,
            rateLimitPolicy is null ? null : new LocalRateLimiter(rateLimitPolicy, timeProvider));
    }

    private void Mutable()
    {
        if (built)
        {
            throw new InvalidOperationException("This builder has already built and transferred its registrations.");
        }
    }

    private sealed record CacheConfiguration(int Capacity, TimeSpan Ttl);
}

/// <summary>Configures bounded exponential retry delay. Jitter is disabled by setting a zero fraction.</summary>
public sealed class RetryOptionsBuilder
{
    private TimeSpan baseDelay = TimeSpan.FromMilliseconds(200);
    private TimeSpan maxDelay = TimeSpan.FromSeconds(2);
    private double jitter = 0.2;

    /// <summary>Sets the initial exponential delay. Zero disables waiting while retaining bounded attempts.</summary>
    public RetryOptionsBuilder BaseDelay(TimeSpan delay)
    {
        if (delay < TimeSpan.Zero || delay > TimeSpan.FromSeconds(10))
        {
            throw new ArgumentOutOfRangeException(nameof(delay));
        }

        baseDelay = delay;
        return this;
    }

    /// <summary>Sets the maximum delay, including any server-provided retry delay.</summary>
    public RetryOptionsBuilder MaxDelay(TimeSpan delay)
    {
        if (delay < TimeSpan.Zero || delay > TimeSpan.FromSeconds(30))
        {
            throw new ArgumentOutOfRangeException(nameof(delay));
        }

        maxDelay = delay;
        return this;
    }

    /// <summary>Sets a fractional jitter in the range zero to one. Zero makes tests deterministic.</summary>
    public RetryOptionsBuilder Jitter(double fraction)
    {
        if (!double.IsFinite(fraction) || fraction is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(fraction));
        }

        jitter = fraction;
        return this;
    }

    internal RetryOptions Build()
    {
        if (baseDelay > maxDelay)
        {
            throw new InvalidOperationException("Retry base delay cannot exceed max delay.");
        }

        return new RetryOptions(baseDelay, maxDelay, jitter);
    }
}

internal sealed record RetryOptions(TimeSpan BaseDelay, TimeSpan MaxDelay, double JitterFraction);

internal sealed record ModelRegistration(ModelDescriptor Descriptor, ModelBinding Binding);

internal sealed record ModelBinding(
    IChatClient Chat,
    bool OwnsChat,
    IEmbeddingGenerator<string, Embedding<float>>? Embeddings,
    bool OwnsEmbeddings,
    ITokenEstimator TokenEstimator,
    Func<Exception, SynapseException?>? ErrorTranslator);
