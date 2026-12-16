using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

/// <summary>
/// Immutable routed client snapshot. Complete active operations before disposing; owned supplied clients are disposed once.
/// </summary>
public sealed partial class SynapseClient : ISynapseClient, IChatClient
{
    private const int MaximumInputCharacters = 2_000_000;
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(90);

    private readonly IReadOnlyDictionary<string, ModelRegistration> models;
    private readonly IReadOnlyList<ModelRegistration> registrations;
    private readonly string primary;
    private readonly SemaphoreSlim concurrency;
    private readonly LocalRateLimiter? rateLimiter;
    private readonly BudgetLedger? budget;
    private readonly BudgetPolicy? budgetPolicy;
    private readonly ExactResponseCache? cache;
    private readonly RoutingPolicy? routing;
    private readonly FallbackPolicy? fallbackPolicy;
    private readonly RetryOptions retry;
    private readonly TimeProvider timeProvider;
    private int disposed;

    internal SynapseClient(
        IReadOnlyList<ModelRegistration> registrations,
        string primary,
        int concurrency,
        BudgetLedger? budget,
        BudgetPolicy? budgetPolicy,
        ExactResponseCache? cache,
        RoutingPolicy? routing,
        FallbackPolicy? fallbackPolicy,
        RetryOptions retry,
        TimeProvider timeProvider,
        LocalRateLimiter? rateLimiter)
    {
        this.registrations = registrations;
        models = registrations.ToDictionary(registration => registration.Descriptor.Alias, StringComparer.OrdinalIgnoreCase);
        this.primary = primary;
        this.concurrency = new SemaphoreSlim(concurrency, concurrency);
        this.budget = budget;
        this.budgetPolicy = budgetPolicy;
        this.cache = cache;
        this.routing = routing;
        this.fallbackPolicy = fallbackPolicy;
        this.retry = retry;
        this.timeProvider = timeProvider;
        this.rateLimiter = rateLimiter;
        Models = new ModelRegistry(registrations.Select(registration => registration.Descriptor).ToArray());
        Router = new SynapseRouter(this);
        Usage = new SynapseUsageTracker(budget);
    }

    /// <summary>Read-only, credential-free model registry snapshot.</summary>
    public ModelRegistry Models { get; }

    /// <summary>Deterministic, network-free route explanation for this snapshot.</summary>
    public SynapseRouter Router { get; }

    /// <summary>Process-local budget and usage accounting. Never calls a provider.</summary>
    public SynapseUsageTracker Usage { get; }

    /// <summary>Convenience explanation using the default chat routing policy.</summary>
    public IReadOnlyList<RouteDecision> Explain(SynapseRequestOptions? options = null) =>
        Router.Explain(new ModelRequirements(), options).Candidates;

    /// <summary>Gets a text answer and throws a typed failure for refusal, blocking, incomplete output, or errors.</summary>
    public async Task<string> AskAsync(string prompt, SynapseRequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        ValidatePrompt(prompt);
        var result = await GenerateAsync([new ChatMessage(ChatRole.User, prompt)], options, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (result.Status != SynapseStatus.Success)
        {
            throw ResponseClassification.FailureFor(result.Status);
        }

        return result.Text;
    }

    /// <summary>Gets a plain text answer through the opt-in exact-response cache.</summary>
    public Task<string> AskCachedAsync(string tenantPartition, string prompt, SynapseRequestOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantPartition);
        ValidatePrompt(prompt);
        options = (options ?? new SynapseRequestOptions()) with
        {
            CacheMode = CacheMode.Use,
            CachePartition = tenantPartition
        };
        return AskAsync(prompt, options, cancellationToken);
    }

    /// <summary>Generates a rich response through the configured policy, with optional manual or approved auto tools.</summary>
    public async Task<SynapseResponse> GenerateAsync(
        IEnumerable<ChatMessage> messages,
        SynapseRequestOptions? options = null,
        ChatOptions? chatOptions = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        options ??= new SynapseRequestOptions();
        RequestValidation.Validate(options);
        var prepared = PrepareMessages(messages, chatOptions);
        if (options.ToolExecution == ToolExecutionMode.Auto)
        {
            return await GenerateWithToolsAsync(prepared, options, chatOptions, cancellationToken).ConfigureAwait(false);
        }

        if (options.CacheMode == CacheMode.Use)
        {
            return await GenerateCachedAsync(prepared, options, chatOptions, cancellationToken).ConfigureAwait(false);
        }

        return (await GenerateSingleAsync(prepared, options, chatOptions, null, allowConfiguredFallback: true, cancellationToken)
            .ConfigureAwait(false)).Response;
    }

    /// <summary>Generates from a text prompt with the same semantics as <see cref="AskAsync"/>.</summary>
    public Task<SynapseResponse> GenerateAsync(
        string prompt,
        SynapseRequestOptions? options = null,
        ChatOptions? chatOptions = null,
        CancellationToken cancellationToken = default)
    {
        ValidatePrompt(prompt);
        return GenerateAsync([new ChatMessage(ChatRole.User, prompt)], options, chatOptions, cancellationToken);
    }

    /// <summary>Compares two to eight explicitly selected aliases with bounded parallelism and no tool side effects.</summary>
    public async Task<IReadOnlyList<SynapseComparisonItem>> CompareAsync(
        string prompt,
        IReadOnlyList<string> models,
        SynapseRequestOptions? options = null,
        int maxParallelism = 4,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ValidatePrompt(prompt);
        ArgumentNullException.ThrowIfNull(models);
        var aliases = models.ToArray();
        if (aliases.Length is < 2 or > 8 || aliases.Distinct(StringComparer.OrdinalIgnoreCase).Count() != aliases.Length)
        {
            throw new ArgumentException("Supply two to eight distinct model aliases.", nameof(models));
        }

        if (maxParallelism is < 1 or > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(maxParallelism), "Comparison parallelism must be between one and eight.");
        }

        options ??= new SynapseRequestOptions();
        if (options.Tools is { Count: > 0 } || options.ToolExecution == ToolExecutionMode.Auto
            || options.StructuredOutput is not null)
        {
            throw new SynapseException(FailureKind.InvalidRequest, "Comparison accepts plain chat options without tools or structured output.");
        }

        var plans = new RoutePlan[aliases.Length];
        for (var i = 0; i < aliases.Length; i++)
        {
            var planOptions = options with
            {
                Model = aliases[i],
                FallbackModels = [],
                TransientRetries = 0,
                ToolExecution = ToolExecutionMode.Manual,
                CacheMode = CacheMode.Bypass
            };
            plans[i] = PlanRoutes(planOptions, RoutingEvaluation.ForRequest(planOptions, ModelCapabilities.Chat), null,
                includeConfiguredFallback: false);
            if (plans[i].ExecutableCandidates.Count == 0)
            {
                throw NoRouteException(plans[i], planOptions);
            }
        }

        using var deadline = CreateDeadline(options.Timeout ?? DefaultTimeout, cancellationToken);
        using var gate = new SemaphoreSlim(maxParallelism, maxParallelism);
        var tasks = aliases.Select(async alias =>
        {
            await gate.WaitAsync(deadline.Token).ConfigureAwait(false);
            try
            {
                var single = options with
                {
                    Model = alias,
                    FallbackModels = [],
                    TransientRetries = 0,
                    ToolExecution = ToolExecutionMode.Manual,
                    CacheMode = CacheMode.Bypass,
                    Timeout = TimeSpan.FromDays(1)
                };
                var result = await GenerateSingleAsync([new ChatMessage(ChatRole.User, prompt)], single, null, null, false, deadline.Token)
                    .ConfigureAwait(false);
                return new SynapseComparisonItem(alias, result.Response, null);
            }
            catch (SynapseException error)
            {
                return new SynapseComparisonItem(alias, null, error);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return new SynapseComparisonItem(alias, null,
                    new SynapseException(FailureKind.Timeout, "The comparison item exceeded the shared deadline."));
            }
            finally
            {
                gate.Release();
            }
        }).ToArray();

        try
        {
            return await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("The comparison was cancelled by the caller.", cancellationToken);
        }
    }

    /// <summary>Requests embeddings from one eligible model. Vectors are never mixed across model aliases.</summary>
    public async Task<GeneratedEmbeddings<Embedding<float>>> EmbedAsync(
        IEnumerable<string> inputs,
        SynapseRequestOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(inputs);
        options ??= new SynapseRequestOptions();
        RequestValidation.Validate(options);
        var values = inputs.ToArray();
        if (values.Length is < 1 or > 2048)
        {
            throw new ArgumentException("Supply between one and 2048 embedding inputs.", nameof(inputs));
        }

        long totalCharacters = 0;
        foreach (var value in values)
        {
            if (value is null)
            {
                throw new ArgumentException("Embedding inputs cannot contain null.", nameof(inputs));
            }

            totalCharacters += value.Length;
            if (totalCharacters > MaximumInputCharacters)
            {
                throw new ArgumentException("Embedding inputs exceed the supported input size.", nameof(inputs));
            }
        }

        var plan = PlanRoutes(options, RoutingEvaluation.ForRequest(options, ModelCapabilities.Embeddings), null, true);
        if (plan.ExecutableCandidates.Count == 0)
        {
            throw NoRouteException(plan, options);
        }

        var candidate = plan.ExecutableCandidates[0].Registration;
        if (candidate.Binding.Embeddings is null)
        {
            throw new SynapseException(FailureKind.CapabilityUnsupported, "The selected registration has no embedding generator.");
        }

        using var deadline = CreateDeadline(options.Timeout ?? DefaultTimeout, cancellationToken);
        await WaitForAdmissionAsync(deadline.Token, cancellationToken).ConfigureAwait(false);
        try
        {
            using var rateLease = await AcquireRateLimitAsync(candidate.Descriptor, options.RateLimitPartition,
                deadline.Token, cancellationToken).ConfigureAwait(false);
            BudgetLedger.Reservation? reservation = null;
            var operationCost = 0m;
            if (budget is not null && budgetPolicy is not null)
            {
                if (!TryEmbeddingReservation(candidate.Descriptor, values, options, out var amount, out var reason))
                {
                    if (budgetPolicy.RejectUnknownCost)
                    {
                        RecordDenial(candidate.Descriptor.Alias, "budget");
                        throw new SynapseException(FailureKind.BudgetExceeded, "Embedding cost cannot be bounded: " + reason);
                    }
                }
                else
                {
                    var remaining = budgetPolicy.MaxPerRequest is { } cap ? cap - operationCost : decimal.MaxValue;
                    reservation = budget.Reserve(amount, remaining);
                }
            }

            try
            {
                var result = await candidate.Binding.Embeddings.GenerateAsync(values, cancellationToken: deadline.Token).ConfigureAwait(false);
                if (result.Count != values.Length)
                {
                    throw new SynapseException(FailureKind.InvalidResponse, "The provider returned an unexpected number of embeddings.");
                }

                foreach (var embedding in result)
                {
                    if (embedding.Vector.Length == 0 || !embedding.Vector.ToArray().All(float.IsFinite))
                    {
                        throw new SynapseException(FailureKind.InvalidResponse, "The provider returned an empty or non-finite embedding.");
                    }
                }

                var usage = SynapseUsage.From(result.Usage);
                var cost = Pricing.EstimateEmbedding(candidate.Descriptor.EmbeddingPrice, usage);
                reservation?.Complete(cost.Amount);
                return result;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                reservation?.Dispose();
                throw;
            }
            catch (Exception exception)
            {
                reservation?.Dispose();
                var mapped = ExceptionNormalizer.Normalize(exception, candidate.Binding.ErrorTranslator, cancellationToken);
                if (mapped.Kind == FailureKind.Cancelled)
                {
                    throw new OperationCanceledException("The embedding operation was cancelled.", exception, cancellationToken);
                }

                throw mapped;
            }
        }
        finally
        {
            concurrency.Release();
        }
    }

    /// <summary>Returns a non-owning standard IChatClient view. Disposing the view does not dispose this client.</summary>
    public IChatClient AsChatClient(SynapseRequestOptions? options = null) => new RoutedChatClient(this, options);

    /// <summary>Creates an isolated in-memory text session bound to this snapshot. Dispose the session after use.</summary>
    public ConversationSession CreateSession(string? model = null, SynapseRequestOptions? options = null, int retainedTurns = 16)
    {
        ThrowIfDisposed();
        options ??= new SynapseRequestOptions();
        if (model is not null)
        {
            options = options with { Model = model };
        }

        return new ConversationSession(this, retainedTurns, options);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0)
        {
            foreach (var owned in Owned())
            {
                owned.Dispose();
            }

            concurrency.Dispose();
            rateLimiter?.Dispose();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0)
        {
            foreach (var owned in Owned())
            {
                if (owned is IAsyncDisposable asyncOwned)
                {
                    await asyncOwned.DisposeAsync().ConfigureAwait(false);
                }
                else
                {
                    owned.Dispose();
                }
            }

            concurrency.Dispose();
            rateLimiter?.Dispose();
        }
    }

    private IEnumerable<IDisposable> Owned()
    {
        var resources = new HashSet<IDisposable>(ReferenceEqualityComparer.Instance);
        foreach (var registration in registrations)
        {
            if (registration.Binding.OwnsChat)
            {
                resources.Add(registration.Binding.Chat);
            }

            if (registration.Binding.OwnsEmbeddings && registration.Binding.Embeddings is { } embeddings)
            {
                resources.Add(embeddings);
            }
        }

        return resources;
    }

    private async Task<SingleOutcome> GenerateSingleAsync(
        IReadOnlyList<ChatMessage> messages,
        SynapseRequestOptions options,
        ChatOptions? chatOptions,
        StructuredSpec? structured,
        bool allowConfiguredFallback,
        CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        var requirements = RoutingEvaluation.ForRequest(options, ModelCapabilities.Chat, structured: false);
        var plan = PlanRoutes(options, requirements, structured, allowConfiguredFallback);
        if (plan.ExecutableCandidates.Count == 0)
        {
            RecordDenial(options.Model ?? primary, "policy");
            throw NoRouteException(plan, options);
        }

        using var deadline = CreateDeadline(options.Timeout ?? DefaultTimeout, cancellationToken);
        using var activity = Diagnostics.Source.StartActivity("chat");
        await WaitForAdmissionAsync(deadline.Token, cancellationToken).ConfigureAwait(false);
        var started = timeProvider.GetTimestamp();
        try
        {
            var attempts = new List<SynapseAttempt>();
            var warnings = new List<string>();
            SynapseException? last = null;
            decimal operationCost = 0m;
            var transientFailures = 0;
            var maximumAttempts = allowConfiguredFallback && fallbackPolicy is not null ? fallbackPolicy.MaxAttempts : int.MaxValue;

            for (var routeIndex = 0; routeIndex < plan.ExecutableCandidates.Count; routeIndex++)
            {
                var candidate = plan.ExecutableCandidates[routeIndex];
                var descriptor = candidate.Registration.Descriptor;
                var binding = candidate.Registration.Binding;
                for (var retryIndex = 0; retryIndex <= options.TransientRetries; retryIndex++)
                {
                    if (attempts.Count >= maximumAttempts)
                    {
                        throw (last ?? new SynapseException(FailureKind.RateLimited, "The retry limit was reached."))
                            .WithAttempts(attempts.ToArray());
                    }

                    EnsureDeadline(deadline.Token, cancellationToken);
                    using var rateLease = await AcquireRateLimitAsync(descriptor, options.RateLimitPartition,
                        deadline.Token, cancellationToken).ConfigureAwait(false);
                    using var attemptDeadline = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
                    if (options.AttemptTimeout is { } attemptTimeout)
                    {
                        attemptDeadline.CancelAfter(attemptTimeout);
                    }

                    var attemptOptions = chatOptions?.Clone() ?? new ChatOptions();
                    AddRequestTools(attemptOptions, options.Tools);
                    var attemptMessages = messages.Select(message => message.Clone()).ToList();
                    var structuredMode = candidate.StructuredMode;
                    if (structured is not null && structuredMode is { } effectiveMode)
                    {
                        if (effectiveMode == StructuredOutputMode.PromptOnly)
                        {
                            attemptMessages.Insert(0, new ChatMessage(ChatRole.System, StructuredPrompt(structured)));
                        }
                        else if (effectiveMode == StructuredOutputMode.NativeSchema)
                        {
                            attemptOptions.ResponseFormat = ChatResponseFormat.ForJsonSchema(
                                structured.Schema, structured.Name, structured.Description);
                            if (descriptor.UseStrictJsonSchemaHint)
                            {
                                attemptOptions.AdditionalProperties ??= new AdditionalPropertiesDictionary();
                                attemptOptions.AdditionalProperties["strict"] = true;
                            }
                        }
                        else
                        {
                            attemptOptions.ResponseFormat = ChatResponseFormat.Json;
                        }

                        if (effectiveMode != structured.Options.Mode)
                        {
                            var warning = "Structured output was downgraded from " + structured.Options.Mode + " to " + effectiveMode
                                + " by explicit fallback permission.";
                            if (!warnings.Contains(warning, StringComparer.Ordinal))
                            {
                                warnings.Add(warning);
                            }
                        }
                    }

                    ValidateContextWindow(descriptor, binding.TokenEstimator, attemptMessages, attemptOptions);
                    BudgetLedger.Reservation? reservation = null;
                    if (budget is not null && budgetPolicy is not null)
                    {
                        if (!Pricing.TryReserve(descriptor, attemptMessages, attemptOptions, options, binding.TokenEstimator,
                                budgetPolicy, out var reserveAmount, out var reason))
                        {
                            if (budgetPolicy.RejectUnknownCost)
                            {
                                RecordDenial(descriptor.Alias, "budget");
                                throw new SynapseException(FailureKind.BudgetExceeded,
                                    "Request cost cannot be bounded before inference: " + reason
                                    + " Configure a price and maximum output tokens, supply CostReservation, or disable RejectUnknownCost.")
                                    .WithAttempts(attempts.ToArray());
                            }

                            const string unknownWarning = "Cost could not be bounded; no local budget reservation was made for this attempt.";
                            if (!warnings.Contains(unknownWarning, StringComparer.Ordinal))
                            {
                                warnings.Add(unknownWarning);
                            }
                        }
                        else
                        {
                            var remaining = budgetPolicy.MaxPerRequest is { } cap ? cap - operationCost : decimal.MaxValue;
                            reservation = budget.Reserve(reserveAmount, remaining);
                        }
                    }

                    var attemptStarted = timeProvider.GetTimestamp();
                    try
                    {
                        var response = await binding.Chat.GetResponseAsync(attemptMessages, attemptOptions, attemptDeadline.Token)
                            .ConfigureAwait(false);
                        response = NormalizeToolCallIds(response);
                        var latency = timeProvider.GetElapsedTime(attemptStarted);
                        var status = ResponseClassification.Classify(response);
                        var usage = SynapseUsage.From(response.Usage);
                        var cost = Pricing.Estimate(descriptor.Price, usage);
                        if (reservation is not null)
                        {
                            reservation.Complete(cost.Amount);
                            operationCost += reservation.ChargedAmount;
                            if (reservation.ChargedConservatively)
                            {
                                cost = SynapseCost.Unknown(cost.Currency, billingUnknown: true);
                                warnings.Add("The local budget charged the reservation because actual cost was unavailable.");
                            }
                        }

                        attempts.Add(new SynapseAttempt(attempts.Count + 1, descriptor.Alias, true, null, latency,
                            string.IsNullOrWhiteSpace(response.ModelId) ? descriptor.ModelId : response.ModelId,
                            response.ResponseId, cost.Amount, reservation?.ChargedConservatively == true, false));
                        RecordAttempt(descriptor.Alias, null, latency, false);
                        activity?.SetTag("synapse.model.alias", descriptor.Alias);
                        var result = new SynapseResponse(
                            Guid.NewGuid().ToString("N"),
                            descriptor.Alias,
                            descriptor,
                            response,
                            status,
                            attempts.ToArray(),
                            usage,
                            cost,
                            timeProvider.GetElapsedTime(started),
                            warnings.ToArray())
                        {
                            StructuredMode = structuredMode
                        };
                        RecordRequest(result);
                        return new SingleOutcome(result, structuredMode);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        reservation?.Dispose();
                        throw;
                    }
                    catch (Exception exception)
                    {
                        var latency = timeProvider.GetElapsedTime(attemptStarted);
                        reservation?.Dispose();
                        if (reservation is not null)
                        {
                            operationCost += reservation.ChargedAmount;
                        }

                        SynapseException mapped;
                        if (exception is OperationCanceledException && (!deadline.Token.IsCancellationRequested || attemptDeadline.IsCancellationRequested))
                        {
                            mapped = new SynapseException(FailureKind.Timeout,
                                options.AttemptTimeout is not null && !deadline.IsCancellationRequested
                                    ? "The provider attempt exceeded its timeout."
                                    : "The model operation exceeded its deadline.",
                                innerException: exception);
                        }
                        else
                        {
                            mapped = ExceptionNormalizer.Normalize(exception, binding.ErrorTranslator, cancellationToken);
                        }

                        if (mapped.Kind == FailureKind.Cancelled)
                        {
                            throw new OperationCanceledException("The model operation was cancelled by the caller.", exception, cancellationToken);
                        }

                        attempts.Add(new SynapseAttempt(attempts.Count + 1, descriptor.Alias, false, mapped.Kind, latency,
                            descriptor.ModelId, null, null, reservation is not null, mapped.IsTransient));
                        RecordAttempt(descriptor.Alias, mapped.Kind, latency, mapped.IsTransient);
                        Diagnostics.Denials.Add(1, new KeyValuePair<string, object?>("kind", mapped.Kind.ToString()));
                        last = mapped;
                        if (!mapped.IsTransient)
                        {
                            RecordRequestFailure(descriptor.Alias, mapped.Kind, timeProvider.GetElapsedTime(started));
                            throw mapped.WithAttempts(attempts.ToArray());
                        }

                        var hasAnotherRoute = routeIndex < plan.ExecutableCandidates.Count - 1;
                        var hasAnotherRetry = retryIndex < options.TransientRetries;
                        if (attempts.Count >= maximumAttempts || (!hasAnotherRoute && !hasAnotherRetry))
                        {
                            RecordRequestFailure(descriptor.Alias, mapped.Kind, timeProvider.GetElapsedTime(started));
                            throw mapped.WithAttempts(attempts.ToArray());
                        }

                        await DelayBeforeRetryAsync(mapped, transientFailures, deadline, cancellationToken).ConfigureAwait(false);
                        transientFailures++;
                        continue;
                    }
                }
            }

            throw (last ?? new SynapseException(FailureKind.Unknown, "No attempt completed.")).WithAttempts(attempts.ToArray());
        }
        finally
        {
            concurrency.Release();
        }
    }

    private async Task<SynapseResponse> GenerateCachedAsync(
        IReadOnlyList<ChatMessage> messages,
        SynapseRequestOptions options,
        ChatOptions? chatOptions,
        CancellationToken cancellationToken)
    {
        if (cache is null)
        {
            throw new SynapseException(FailureKind.Configuration,
                "Enable the exact-response cache with WithCache before using CacheMode.Use.");
        }

        if (options.Tools is { Count: > 0 } || fallbackPolicy is not null || options.FallbackModels.Count > 0
            || options.TransientRetries > 0 || !CanCacheChatOptions(chatOptions))
        {
            throw new SynapseException(FailureKind.InvalidRequest,
                "Cached requests require plain chat without tools, fallback, retries, or non-portable options.");
        }

        if (messages.Any(message => message.Contents.Any(content => content is not TextContent)))
        {
            throw new SynapseException(FailureKind.InvalidRequest,
                "Cached requests accept text-only messages; tool calls, results, and attachments are not cached.");
        }

        var plan = PlanRoutes(options, RoutingEvaluation.ForRequest(options, ModelCapabilities.Chat), null, false);
        if (plan.ExecutableCandidates.Count == 0)
        {
            throw NoRouteException(plan, options);
        }

        var candidate = plan.ExecutableCandidates[0].Registration;
        var key = BuildCacheKey(candidate.Descriptor, messages, options, chatOptions);
        if (cache.Get(key) is { } cached)
        {
            Diagnostics.CacheHits.Add(1, new KeyValuePair<string, object?>("alias", candidate.Descriptor.Alias));
            var warnings = cached.Warnings.Concat(["Served from the exact-response cache; no provider was contacted."]).ToArray();
            return cached with
            {
                RequestId = Guid.NewGuid().ToString("N"),
                Attempts = [],
                Usage = SynapseUsage.Unavailable,
                Cost = SynapseCost.Unknown(candidate.Descriptor.Price?.Currency ?? "USD"),
                Latency = TimeSpan.Zero,
                Warnings = warnings,
                CacheHit = true
            };
        }

        Diagnostics.CacheMisses.Add(1, new KeyValuePair<string, object?>("alias", candidate.Descriptor.Alias));
        var outcome = await GenerateSingleAsync(messages, options, chatOptions, null, allowConfiguredFallback: false, cancellationToken)
            .ConfigureAwait(false);
        var response = outcome.Response;
        if (response.Status == SynapseStatus.Success && response.Alias.Equals(candidate.Descriptor.Alias, StringComparison.OrdinalIgnoreCase)
            && response.Text.Length <= 32_000)
        {
            cache.Add(key, response);
        }

        return response;
    }

    private async Task DelayBeforeRetryAsync(
        SynapseException error,
        int failureIndex,
        CancellationTokenSource deadline,
        CancellationToken callerToken)
    {
        TimeSpan delay;
        if (error.RetryAfter is { } serverDelay)
        {
            delay = serverDelay < TimeSpan.Zero ? TimeSpan.Zero : serverDelay > retry.MaxDelay ? retry.MaxDelay : serverDelay;
        }
        else
        {
            var multiplier = Math.Pow(2, Math.Min(failureIndex, 16));
            var baseTicks = retry.BaseDelay.Ticks * multiplier;
            var ticks = (long)Math.Min(baseTicks, (double)retry.MaxDelay.Ticks);
            if (retry.JitterFraction > 0 && ticks > 0)
            {
                var factor = 1d + ((Random.Shared.NextDouble() * 2d) - 1d) * retry.JitterFraction;
                ticks = (long)(ticks * factor);
            }

            delay = TimeSpan.FromTicks(Math.Clamp(ticks, 0L, long.MaxValue));
        }

        if (delay <= TimeSpan.Zero)
        {
            EnsureDeadline(deadline.Token, callerToken);
            return;
        }

        try
        {
            await Task.Delay(delay, timeProvider, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            throw new SynapseException(FailureKind.Timeout, "The retry delay could not complete before the operation deadline.",
                retryAfter: error.RetryAfter);
        }
    }

    private async Task WaitForAdmissionAsync(CancellationToken deadlineToken, CancellationToken callerToken)
    {
        try
        {
            await concurrency.WaitAsync(deadlineToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            throw new SynapseException(FailureKind.Timeout, "The operation exceeded its deadline while waiting for concurrency capacity.");
        }
        catch (OperationCanceledException)
        {
            throw new OperationCanceledException("The operation was cancelled by the caller while waiting for capacity.", callerToken);
        }
    }

    private async Task<IDisposable?> AcquireRateLimitAsync(ModelDescriptor descriptor, string? partition,
        CancellationToken deadlineToken, CancellationToken callerToken)
    {
        if (rateLimiter is null)
        {
            return null;
        }

        try
        {
            return await rateLimiter.AcquireAsync(descriptor, partition, deadlineToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            RecordDenial(descriptor.Alias, "rate_limit");
            throw new SynapseException(FailureKind.Timeout,
                "The operation exceeded its deadline while waiting for local rate-limit admission.");
        }
        catch (OperationCanceledException)
        {
            throw new OperationCanceledException("The operation was cancelled by the caller while waiting for local rate-limit admission.",
                callerToken);
        }
    }

    private static CancellationTokenSource CreateDeadline(TimeSpan timeout, CancellationToken callerToken)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(callerToken);
        try
        {
            source.CancelAfter(timeout);
            return source;
        }
        catch
        {
            source.Dispose();
            throw;
        }
    }

    private static void EnsureDeadline(CancellationToken deadlineToken, CancellationToken callerToken)
    {
        if (callerToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("The operation was cancelled by the caller.", callerToken);
        }

        if (deadlineToken.IsCancellationRequested)
        {
            throw new SynapseException(FailureKind.Timeout, "The model operation exceeded its deadline.");
        }
    }

    private static void ValidatePrompt(string prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        if (prompt.Length == 0)
        {
            throw new ArgumentException("Prompt must not be empty.", nameof(prompt));
        }

        if (prompt.Length > MaximumInputCharacters)
        {
            throw new ArgumentException("Prompt exceeds the supported input size.", nameof(prompt));
        }
    }

    private static ChatMessage[] PrepareMessages(IEnumerable<ChatMessage> messages, ChatOptions? chatOptions)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var prepared = messages.ToArray();
        if (prepared.Length == 0)
        {
            throw new ArgumentException("Provide at least one conversation message.", nameof(messages));
        }

        long characters = 0;
        foreach (var message in prepared)
        {
            if (message is null)
            {
                throw new ArgumentException("Conversation messages cannot contain null.", nameof(messages));
            }

            foreach (var content in message.Contents)
            {
                if (content is TextContent text)
                {
                    characters += text.Text.Length;
                }

                if (characters > MaximumInputCharacters)
                {
                    throw new ArgumentException("Conversation messages exceed the supported input size.", nameof(messages));
                }
            }
        }

        if (prepared.Any(message => message.Contents.Count == 0))
        {
            throw new ArgumentException("Every conversation message must contain at least one content part.", nameof(messages));
        }

        if (chatOptions?.MaxOutputTokens is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(chatOptions), "MaxOutputTokens must be positive.");
        }

        if (chatOptions?.Temperature is { } temperature && !float.IsFinite(temperature))
        {
            throw new ArgumentOutOfRangeException(nameof(chatOptions), "Temperature must be finite.");
        }

        return prepared;
    }

    private static ChatResponse NormalizeToolCallIds(ChatResponse response)
    {
        // Some protocols (notably Gemini functionCall parts) do not carry a call ID. Assign a local stable-for-this-
        // response ID so manual callers and the auto tool loop can correlate FunctionResultContent without losing
        // provider-supplied IDs.
        var changed = false;
        var missing = 0;
        foreach (var message in response.Messages)
        {
            if (message.Contents.IsReadOnly)
            {
                continue;
            }

            for (var i = 0; i < message.Contents.Count; i++)
            {
                if (message.Contents[i] is FunctionCallContent call && string.IsNullOrWhiteSpace(call.CallId))
                {
                    message.Contents[i] = new FunctionCallContent(
                        "synapse_call_" + Guid.NewGuid().ToString("N") + "_" + missing++,
                        call.Name,
                        call.Arguments)
                    {
                        InformationalOnly = call.InformationalOnly,
                        Exception = call.Exception
                    };
                    changed = true;
                }
            }
        }

        if (changed)
        {
            response.AdditionalProperties ??= new AdditionalPropertiesDictionary();
            response.AdditionalProperties["synapse.localCallIds"] = true;
        }

        return response;
    }

    private static void ValidateContextWindow(
        ModelDescriptor descriptor,
        ITokenEstimator estimator,
        IReadOnlyList<ChatMessage> messages,
        ChatOptions? chatOptions)
    {
        if (descriptor.ContextWindowTokens is not { } window)
        {
            return;
        }

        var input = Pricing.EstimateInputUpperBound(messages, chatOptions, estimator);
        var output = chatOptions?.MaxOutputTokens ?? 0;
        if (input > window || output > window || input + output > window)
        {
            throw new SynapseException(FailureKind.InvalidRequest,
                "The conservative input/output token bound exceeds the model registration's context window.");
        }
    }

    private static void AddRequestTools(ChatOptions options, IReadOnlyList<AIFunction>? functions)
    {
        if (functions is null || functions.Count == 0)
        {
            return;
        }

        if (functions.Count > 32)
        {
            throw new ArgumentException("At most 32 request functions can be forwarded.", nameof(functions));
        }

        if (options.Tools is null)
        {
            options.Tools = [];
        }

        var names = options.Tools.Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var function in functions)
        {
            ArgumentNullException.ThrowIfNull(function);
            if (!names.Add(function.Name))
            {
                throw new ArgumentException("Function names must be unique across request and ChatOptions tools.", nameof(functions));
            }

            options.Tools.Add(function.AsDeclarationOnly());
        }
    }

    private static bool CanCacheChatOptions(ChatOptions? options) => options is null ||
        (options.ConversationId is null && options.ContinuationToken is null && options.RawRepresentationFactory is null
         && options.ResponseFormat is null && options.Reasoning is null && options.Tools is not { Count: > 0 }
         && options.AdditionalProperties is not { Count: > 0 } && options.AllowBackgroundResponses is not true);

    private static string BuildCacheKey(
        ModelDescriptor descriptor,
        IReadOnlyList<ChatMessage> messages,
        SynapseRequestOptions options,
        ChatOptions? chatOptions)
    {
        var builder = new StringBuilder();
        void Append(string label, string? value)
        {
            builder.Append(label).Append(':');
            if (value is null)
            {
                builder.Append("~;");
            }
            else
            {
                builder.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value).Append(';');
            }
        }

        Append("tenant", options.CachePartition);
        Append("alias", descriptor.Alias);
        Append("provider", descriptor.Provider);
        Append("model", descriptor.ModelId);
        Append("endpoint", descriptor.EndpointId);
        Append("deployment", descriptor.Deployment);
        foreach (var message in messages)
        {
            Append("role", message.Role.Value);
            Append("author", message.AuthorName);
            foreach (var text in message.Contents.Cast<TextContent>())
            {
                Append("text", text.Text);
            }
        }

        if (chatOptions is not null)
        {
            Append("instructions", chatOptions.Instructions);
            Append("temperature", chatOptions.Temperature?.ToString("R", CultureInfo.InvariantCulture));
            Append("max", chatOptions.MaxOutputTokens?.ToString(CultureInfo.InvariantCulture));
            Append("topp", chatOptions.TopP?.ToString("R", CultureInfo.InvariantCulture));
            Append("topk", chatOptions.TopK?.ToString(CultureInfo.InvariantCulture));
            Append("frequency", chatOptions.FrequencyPenalty?.ToString("R", CultureInfo.InvariantCulture));
            Append("presence", chatOptions.PresencePenalty?.ToString("R", CultureInfo.InvariantCulture));
            Append("seed", chatOptions.Seed?.ToString(CultureInfo.InvariantCulture));
            Append("stop", chatOptions.StopSequences is null ? null : string.Join("\u001f", chatOptions.StopSequences));
            Append("multipleTools", chatOptions.AllowMultipleToolCalls?.ToString());
            Append("toolMode", chatOptions.ToolMode?.ToString());
        }

        Append("required", options.RequiredCapabilities.ToString());
        Append("policy", options.DataPolicy.ToString());
        Append("timeout", options.Timeout?.ToString());
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    private static bool TryEmbeddingReservation(
        ModelDescriptor descriptor,
        IReadOnlyList<string> values,
        SynapseRequestOptions options,
        out decimal amount,
        out string? reason)
    {
        amount = 0;
        reason = null;
        if (options.CostReservation is { } manual)
        {
            amount = manual;
            return true;
        }

        if (descriptor.EmbeddingPrice is not { } price)
        {
            reason = "The selected embedding model has no caller-supplied EmbeddingPrice.";
            return false;
        }

        var inputBytes = values.Sum(value => (long)Encoding.UTF8.GetByteCount(value) + 8);
        try
        {
            amount = inputBytes * price.Input / 1_000_000m;
            return amount > 0;
        }
        catch (OverflowException)
        {
            reason = "The embedding cost estimate overflowed.";
            return false;
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);

    private void RecordDenial(string alias, string kind)
    {
        Diagnostics.Denials.Add(1, new KeyValuePair<string, object?>("kind", kind), new KeyValuePair<string, object?>("alias", alias));
    }

    private static void RecordAttempt(string alias, FailureKind? failure, TimeSpan latency, bool retryable)
    {
        var tags = new TagList
        {
            { "alias", alias },
            { "outcome", failure is null ? "success" : "failure" },
            { "failure", failure?.ToString() ?? "none" },
            { "retryable", retryable }
        };
        Diagnostics.Attempts.Add(1, tags);
        Diagnostics.AttemptLatency.Record(latency.TotalMilliseconds, tags);
    }

    private static void RecordRequest(SynapseResponse result)
    {
        var tags = new TagList { { "alias", result.Alias }, { "status", result.Status.ToString() } };
        Diagnostics.Requests.Add(1, tags);
        Diagnostics.Duration.Record(result.Latency.TotalMilliseconds, tags);
        if (result.Usage.Source == UsageSource.Reported)
        {
            if (result.Usage.InputTokens is { } input)
            {
                Diagnostics.InputTokens.Add(input, new KeyValuePair<string, object?>("alias", result.Alias));
            }

            if (result.Usage.OutputTokens is { } output)
            {
                Diagnostics.OutputTokens.Add(output, new KeyValuePair<string, object?>("alias", result.Alias));
            }
        }

        if (result.Cost.Amount is { } cost && result.Cost.Currency == "USD")
        {
            Diagnostics.EstimatedCost.Add((double)cost, new KeyValuePair<string, object?>("alias", result.Alias));
        }
    }

    private static void RecordRequestFailure(string alias, FailureKind kind, TimeSpan elapsed)
    {
        var tags = new TagList { { "alias", alias }, { "status", kind.ToString() } };
        Diagnostics.Requests.Add(1, tags);
        Diagnostics.Duration.Record(elapsed.TotalMilliseconds, tags);
    }

    private sealed record SingleOutcome(SynapseResponse Response, StructuredOutputMode? StructuredMode);

    private sealed class RoutedChatClient(SynapseClient owner, SynapseRequestOptions? options) : IChatClient
    {
        public async Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? chatOptions = null,
            CancellationToken cancellationToken = default) =>
            (await owner.GenerateAsync(messages, options, chatOptions, cancellationToken).ConfigureAwait(false)).Response;

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? chatOptions = null,
            CancellationToken cancellationToken = default) =>
            owner.StreamRawAsync(messages, options, chatOptions, cancellationToken);

        public object? GetService(Type serviceType, object? serviceKey = null)
        {
            ArgumentNullException.ThrowIfNull(serviceType);
            if (serviceKey is not null)
            {
                return null;
            }

            if (serviceType.IsInstanceOfType(this))
            {
                return this;
            }

            return serviceType.IsInstanceOfType(owner) ? owner : null;
        }

        public void Dispose()
        {
            // The view never owns the Synapse client or its provider resources.
        }
    }
}
