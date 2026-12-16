# Local rate limits

Synapse 1.0.0 includes an opt-in, process-local rate limiter. Configure it with `.RateLimit(...)`; it is not enabled by default. It uses the same `TimeProvider` as budgets and retry backoff. It never calls a provider to discover limits and does not bypass provider quotas.

```csharp
await using var ai = Synapse.Create()
    .UseChatClient(descriptor, chatClient)
    .RateLimit(rate => rate
        .Requests(60, TimeSpan.FromMinutes(1))       // whole client snapshot
        .MaxConcurrent(8)
        .Provider("fixture", p => p.MaxConcurrent(4))
        .Model("primary", m => m.Requests(20, TimeSpan.FromMinutes(1)))
        .PerTenant(maxTenantPartitions: 1024))
    .Default("primary")
    .Build();
```

## Scopes

- `Requests(limit, window)` is a sliding-window request limit. It stores at most `limit` timestamps per scope; a new attempt waits until the oldest permit expires. `MaxConcurrent(limit)` limits simultaneous provider attempts.
- `Provider(name, scope)` matches `ModelDescriptor.Provider` case-insensitively and applies in addition to global limits. `Model(alias, scope)` matches a registered alias. Provider/model names are validated during `Build()`.
- `PerTenant(...)` partitions every configured scope by `SynapseRequestOptions.RateLimitPartition`. The value must be non-empty, at most 128 characters and is trusted application input (never model output). A missing partition fails with `InvalidRequest` before a request is sent. Distinct partitions are capped (default 1024) so an untrusted id cannot grow memory without bound.
- `WithConcurrency` remains the operation-level bound (it also counts time waiting/retrying). The rate limiter's `MaxConcurrent` bounds each provider attempt. Both can be used together.

## Attempts, streaming and cancellation

Every provider attempt acquires the applicable permits: normal calls, each explicit retry, each fallback route, each automatic tool round, embedding calls and stream starts. A request permit is consumed when admitted even if a later local budget check denies the call; this is conservative and avoids an extra provider request. Rate admission happens before the byte-cost reservation and provider call. The concurrency lease is released on success, failure, cancellation or throw; a stream holds it until its `IAsyncEnumerator` is disposed. If a consumer breaks out of `await foreach`, use the normal `await foreach` disposal semantics.

Waiting respects the operation total deadline. Expiry raises `SynapseException(Timeout)` and records a `rate_limit` denial; caller cancellation propagates as `OperationCanceledException`. A retry/fallback still follows the normal transient-only rules; local rate waiting does not make semantic errors retryable. A local timeout during a retry/fallback wait is not converted into a second provider attempt. Request-window state is not consumed while a caller is only waiting for concurrency. No hidden queue thread or background request is created.

All state is protected by one lock for atomic window checks and `SemaphoreSlim` concurrency queues. The implementation is tested with parallel calls, deadlines, cancellation and repeated leases. It is a best-effort in-process admission control: multiple processes, replicas, or gateways need a shared limiter outside Synapse. Retry-After from providers is still honored by the existing transient retry policy; Synapse never rotates keys or accounts to evade a provider limit. Limits use the injected clock (system time by default); changing the wall clock can make timing expectations harder to test, so use a `TimeProvider` in tests.

## Not implemented

Distributed quotas, token-bucket accounting by actual token usage, fair queueing, priority classes, durable limits, per-API-key rotation and automatic provider quota discovery are roadmap items. Budgets remain a separate USD admission control; neither mechanism guarantees a provider invoice. See [budgets](budgets.md), [fallback](fallback.md), [resilience](resilience.md) and [privacy](privacy.md).
