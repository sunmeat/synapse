namespace Sunmeat.Synapse;

/// <summary>Configures process-local request-window, concurrency and tenant-partitioned limits.</summary>
public sealed class RateLimitBuilder
{
    private readonly RateLimitScopeBuilder global = new();
    private readonly Dictionary<string, RateLimitScope> providerLimits = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, RateLimitScope> modelLimits = new(StringComparer.OrdinalIgnoreCase);
    private bool partitionByTenant;
    private int maxTenantPartitions = 1024;

    /// <summary>Allows at most <paramref name="limit"/> provider submissions in a sliding time window.</summary>
    public RateLimitBuilder Requests(int limit, TimeSpan window)
    {
        global.Requests(limit, window);
        return this;
    }

    /// <summary>Limits simultaneous provider attempts for the whole client snapshot.</summary>
    public RateLimitBuilder MaxConcurrent(int limit)
    {
        global.MaxConcurrent(limit);
        return this;
    }

    /// <summary>Adds independent request and concurrency limits for one provider name.</summary>
    public RateLimitBuilder Provider(string provider, Action<RateLimitScopeBuilder> configure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentNullException.ThrowIfNull(configure);
        if (providerLimits.ContainsKey(provider))
        {
            throw new ArgumentException("Provider rate-limit names must be unique.", nameof(provider));
        }

        var scope = new RateLimitScopeBuilder();
        configure(scope);
        providerLimits.Add(provider, scope.Build());
        return this;
    }

    /// <summary>Adds independent request and concurrency limits for one registered model alias.</summary>
    public RateLimitBuilder Model(string alias, Action<RateLimitScopeBuilder> configure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        ArgumentNullException.ThrowIfNull(configure);
        if (modelLimits.ContainsKey(alias))
        {
            throw new ArgumentException("Model rate-limit aliases must be unique.", nameof(alias));
        }

        var scope = new RateLimitScopeBuilder();
        configure(scope);
        modelLimits.Add(alias, scope.Build());
        return this;
    }

    /// <summary>
    /// Keeps separate counters per caller-verified <see cref="SynapseRequestOptions.RateLimitPartition"/>.
    /// Enabling this requires every rate-limited request to provide a non-empty partition.
    /// </summary>
    public RateLimitBuilder PerTenant(int maxTenantPartitions = 1024)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxTenantPartitions);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxTenantPartitions, 100_000);
        partitionByTenant = true;
        this.maxTenantPartitions = maxTenantPartitions;
        return this;
    }

    internal RateLimitPolicy Build()
    {
        var globalScope = global.Build(allowEmpty: true);
        if (globalScope.RequestLimit is null && globalScope.MaxConcurrent is null && providerLimits.Count == 0 && modelLimits.Count == 0)
        {
            throw new InvalidOperationException("Configure at least one request, concurrency, provider or model rate limit.");
        }

        return new RateLimitPolicy
        {
            RequestLimit = globalScope.RequestLimit,
            RequestWindow = globalScope.RequestWindow,
            MaxConcurrent = globalScope.MaxConcurrent,
            ProviderLimits = providerLimits,
            ModelLimits = modelLimits,
            PartitionByTenant = partitionByTenant,
            MaxTenantPartitions = maxTenantPartitions
        };
    }
}

/// <summary>Configures a provider- or model-specific request window and concurrency ceiling.</summary>
public sealed class RateLimitScopeBuilder
{
    private int? requestLimit;
    private TimeSpan? requestWindow;
    private int? maxConcurrent;

    /// <summary>Allows at most <paramref name="limit"/> submissions in a sliding time window.</summary>
    public RateLimitScopeBuilder Requests(int limit, TimeSpan window)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 1_000_000);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(window, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(window, TimeSpan.FromDays(1));
        requestLimit = limit;
        requestWindow = window;
        return this;
    }

    /// <summary>Limits simultaneous provider attempts for this scope.</summary>
    public RateLimitScopeBuilder MaxConcurrent(int limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 1024);
        maxConcurrent = limit;
        return this;
    }

    internal RateLimitScope Build(bool allowEmpty = false)
    {
        if (!allowEmpty && requestLimit is null && maxConcurrent is null)
        {
            throw new InvalidOperationException("A provider or model rate-limit scope must configure Requests or MaxConcurrent.");
        }

        if ((requestLimit is null) != (requestWindow is null))
        {
            throw new InvalidOperationException("Request limit and window must be configured together.");
        }

        return new RateLimitScope(requestLimit, requestWindow, maxConcurrent);
    }
}

internal sealed record RateLimitScope(int? RequestLimit, TimeSpan? RequestWindow, int? MaxConcurrent);

internal sealed record RateLimitPolicy
{
    public int? RequestLimit { get; init; }
    public TimeSpan? RequestWindow { get; init; }
    public int? MaxConcurrent { get; init; }
    public required IReadOnlyDictionary<string, RateLimitScope> ProviderLimits { get; init; }
    public required IReadOnlyDictionary<string, RateLimitScope> ModelLimits { get; init; }
    public bool PartitionByTenant { get; init; }
    public int MaxTenantPartitions { get; init; }
}

/// <summary>Thread-safe local limiter. Request permits are sliding-window timestamps; concurrency permits are semaphores.</summary>
internal sealed class LocalRateLimiter : IDisposable
{
    private readonly RateLimitPolicy policy;
    private readonly TimeProvider timeProvider;
    private readonly object gate = new();
    private readonly Dictionary<string, ScopeState> states = new(StringComparer.Ordinal);
    private readonly HashSet<string> knownPartitions = new(StringComparer.Ordinal);
    private bool disposed;

    public LocalRateLimiter(RateLimitPolicy policy, TimeProvider timeProvider)
    {
        this.policy = policy;
        this.timeProvider = timeProvider;
    }

    public async ValueTask<IDisposable> AcquireAsync(ModelDescriptor descriptor, string? partition,
        CancellationToken cancellationToken)
    {
        var scopes = ResolveScopes(descriptor, partition);
        var permits = new List<ConcurrencyPermit>(3);
        try
        {
            foreach (var item in scopes)
            {
                if (item.Scope.MaxConcurrent is not { } limit)
                {
                    continue;
                }

                var state = GetState(item.Key, limit);
                await state.Concurrency!.WaitAsync(cancellationToken).ConfigureAwait(false);
                permits.Add(new ConcurrencyPermit(state.Concurrency));
            }

            foreach (var item in scopes)
            {
                if (item.Scope.RequestLimit is not { } limit)
                {
                    continue;
                }

                await AcquireRequestWindowAsync(GetState(item.Key, null), limit, item.Scope.RequestWindow!.Value,
                    cancellationToken).ConfigureAwait(false);
            }

            return new Lease(permits);
        }
        catch
        {
            for (var index = permits.Count - 1; index >= 0; index--)
            {
                permits[index].Release();
            }

            throw;
        }
    }

    public void Dispose()
    {
        SemaphoreSlim[] semaphores;
        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            semaphores = states.Values.Where(state => state.Concurrency is not null)
                .Select(state => state.Concurrency!).ToArray();
        }

        foreach (var semaphore in semaphores)
        {
            semaphore.Dispose();
        }
    }

    private List<(string Key, RateLimitScope Scope)> ResolveScopes(ModelDescriptor descriptor, string? partition)
    {
        if (policy.PartitionByTenant)
        {
            if (string.IsNullOrWhiteSpace(partition))
            {
                throw new SynapseException(FailureKind.InvalidRequest,
                    "RateLimitPartition is required when the client's rate limiter is partitioned by tenant.");
            }

            if (partition.Length > 128)
            {
                throw new SynapseException(FailureKind.InvalidRequest,
                    "RateLimitPartition cannot exceed 128 characters.");
            }

            lock (gate)
            {
                if (!knownPartitions.Contains(partition))
                {
                    if (knownPartitions.Count >= policy.MaxTenantPartitions)
                    {
                        throw new SynapseException(FailureKind.Configuration,
                            "The local rate limiter reached MaxTenantPartitions; bound tenant identifiers or raise the explicit limit.");
                    }

                    knownPartitions.Add(partition);
                }
            }
        }

        var suffix = policy.PartitionByTenant ? "|tenant=" + partition : string.Empty;
        var scopes = new List<(string Key, RateLimitScope Scope)>(3);
        if (policy.RequestLimit is not null || policy.MaxConcurrent is not null)
        {
            scopes.Add(("global" + suffix, new RateLimitScope(policy.RequestLimit, policy.RequestWindow, policy.MaxConcurrent)));
        }

        if (policy.ProviderLimits.TryGetValue(descriptor.Provider, out var provider))
        {
            scopes.Add(("provider:" + descriptor.Provider.ToLowerInvariant() + suffix, provider));
        }

        if (policy.ModelLimits.TryGetValue(descriptor.Alias, out var model))
        {
            scopes.Add(("model:" + descriptor.Alias.ToLowerInvariant() + suffix, model));
        }

        return scopes;
    }

    private ScopeState GetState(string key, int? concurrencyLimit)
    {
        lock (gate)
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(LocalRateLimiter));
            }

            if (!states.TryGetValue(key, out var state))
            {
                state = new ScopeState(concurrencyLimit);
                states.Add(key, state);
            }
            else if (concurrencyLimit is not null && state.Concurrency is null)
            {
                // One scope key is configured consistently; a null semaphore here means a request-window-only key.
                throw new InvalidOperationException("Rate-limit scope state was created without its concurrency permit.");
            }

            return state;
        }
    }

    private async ValueTask AcquireRequestWindowAsync(ScopeState state, int limit, TimeSpan window,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            TimeSpan delay;
            lock (gate)
            {
                var now = timeProvider.GetUtcNow();
                while (state.Requests.Count > 0 && now - state.Requests.Peek() >= window)
                {
                    state.Requests.Dequeue();
                }

                if (state.Requests.Count < limit)
                {
                    state.Requests.Enqueue(now);
                    return;
                }

                delay = state.Requests.Peek() + window - now;
                if (delay < TimeSpan.Zero)
                {
                    delay = TimeSpan.Zero;
                }
            }

            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, timeProvider, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await Task.Yield();
            }
        }
    }

    private sealed class ScopeState(int? concurrencyLimit)
    {
        public SemaphoreSlim? Concurrency { get; } = concurrencyLimit is { } limit ? new SemaphoreSlim(limit, limit) : null;
        public Queue<DateTimeOffset> Requests { get; } = new();
    }

    private sealed class ConcurrencyPermit(SemaphoreSlim semaphore)
    {
        private int released;
        public void Release()
        {
            if (Interlocked.Exchange(ref released, 1) == 0)
            {
                semaphore.Release();
            }
        }
    }

    private sealed class Lease(List<ConcurrencyPermit> permits) : IDisposable
    {
        private int disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
            {
                return;
            }

            for (var index = permits.Count - 1; index >= 0; index--)
            {
                permits[index].Release();
            }
        }
    }
}
