using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

public sealed partial class SynapseClient
{
    /// <summary>Streams typed updates from one route. Streams are never retried, failed over, or spliced.</summary>
    public async IAsyncEnumerable<SynapseStreamUpdate> StreamAsync(
        string prompt,
        SynapseRequestOptions? options = null,
        ChatOptions? chatOptions = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ValidatePrompt(prompt);
        await foreach (var update in StreamAsync([new ChatMessage(ChatRole.User, prompt)], options, chatOptions, cancellationToken)
            .ConfigureAwait(false))
        {
            yield return update;
        }
    }

    /// <summary>Streams typed updates from one route. A fault after visible output raises PartialStream.</summary>
    public async IAsyncEnumerable<SynapseStreamUpdate> StreamAsync(
        IEnumerable<ChatMessage> messages,
        SynapseRequestOptions? options = null,
        ChatOptions? chatOptions = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        options ??= new SynapseRequestOptions();
        RequestValidation.Validate(options);
        if (options.ToolExecution == ToolExecutionMode.Auto)
        {
            throw new SynapseException(FailureKind.CapabilityUnsupported, "Automatic tool execution is not supported with streaming.");
        }

        if (options.CacheMode == CacheMode.Use)
        {
            throw new SynapseException(FailureKind.InvalidRequest, "Streaming operations do not use the exact-response cache.");
        }

        var prepared = PrepareMessages(messages, chatOptions);
        var plan = PlanRoutes(options, RoutingEvaluation.ForRequest(options, ModelCapabilities.Chat | ModelCapabilities.Streaming),
            null, includeConfiguredFallback: true);
        if (plan.ExecutableCandidates.Count == 0)
        {
            RecordDenial(options.Model ?? primary, "policy");
            throw NoRouteException(plan, options);
        }

        var registration = plan.ExecutableCandidates[0].Registration;
        var descriptor = registration.Descriptor;
        var binding = registration.Binding;
        using var deadline = CreateDeadline(options.Timeout ?? DefaultTimeout, cancellationToken);
        using var activity = Diagnostics.Source.StartActivity("stream");
        using var attemptDeadline = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        if (options.AttemptTimeout is { } attemptTimeout)
        {
            attemptDeadline.CancelAfter(attemptTimeout);
        }

        await WaitForAdmissionAsync(deadline.Token, cancellationToken).ConfigureAwait(false);
        BudgetLedger.Reservation? reservation = null;
        IDisposable? rateLease = null;
        var started = timeProvider.GetTimestamp();
        try
        {
            rateLease = await AcquireRateLimitAsync(descriptor, options.RateLimitPartition, deadline.Token, cancellationToken)
                .ConfigureAwait(false);
            var attemptOptions = chatOptions?.Clone() ?? new ChatOptions();
            AddRequestTools(attemptOptions, options.Tools);
            ValidateContextWindow(descriptor, binding.TokenEstimator, prepared, attemptOptions);
            if (budget is not null && budgetPolicy is not null)
            {
                if (!Pricing.TryReserve(descriptor, prepared, attemptOptions, options, binding.TokenEstimator,
                        budgetPolicy, out var amount, out var reason))
                {
                    if (budgetPolicy.RejectUnknownCost)
                    {
                        RecordDenial(descriptor.Alias, "budget");
                        throw new SynapseException(FailureKind.BudgetExceeded, "Stream cost cannot be bounded before inference: " + reason);
                    }
                }
                else
                {
                    reservation = budget.Reserve(amount, budgetPolicy.MaxPerRequest ?? decimal.MaxValue);
                }
            }

            SynapseUsage? usage = null;
            ChatFinishReason? finish = null;
            var visible = false;
            TimeSpan? firstUpdate = null;
            await using var enumerator = binding.Chat.GetStreamingResponseAsync(
                prepared.Select(message => message.Clone()).ToArray(), attemptOptions, attemptDeadline.Token)
                .GetAsyncEnumerator(attemptDeadline.Token);
            while (true)
            {
                ChatResponseUpdate update;
                try
                {
                    if (!await enumerator.MoveNextAsync().ConfigureAwait(false))
                    {
                        break;
                    }

                    update = enumerator.Current;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException("The stream was cancelled by the caller.", cancellationToken);
                }
                catch (Exception exception)
                {
                    var mapped = exception is OperationCanceledException && !cancellationToken.IsCancellationRequested
                        ? new SynapseException(FailureKind.Timeout, "The stream exceeded its deadline or idle timeout.", innerException: exception)
                        : ExceptionNormalizer.Normalize(exception, binding.ErrorTranslator, cancellationToken);
                    if (mapped.Kind == FailureKind.Cancelled)
                    {
                        throw new OperationCanceledException("The stream was cancelled by the caller.", exception, cancellationToken);
                    }

                    var latency = timeProvider.GetElapsedTime(started);
                    var attempt = new SynapseAttempt(1, descriptor.Alias, false, visible ? FailureKind.PartialStream : mapped.Kind,
                        latency, descriptor.ModelId, null, null, reservation is not null, mapped.IsTransient);
                    RecordAttempt(descriptor.Alias, attempt.Failure, latency, false);
                    RecordRequestFailure(descriptor.Alias, attempt.Failure!.Value, latency);
                    if (visible)
                    {
                        throw new SynapseException(FailureKind.PartialStream,
                            "The stream failed after user-visible output; partial output must not be retried or spliced automatically.",
                            innerException: mapped).WithAttempts([attempt]);
                    }

                    throw mapped.WithAttempts([attempt]);
                }

                cancellationToken.ThrowIfCancellationRequested();
                foreach (var part in update.Contents.OfType<UsageContent>())
                {
                    var addition = SynapseUsage.From(part.Details);
                    usage = usage is null ? addition : SynapseUsage.Sum([usage, addition]);
                }

                finish = update.FinishReason ?? finish;
                var hasVisibleContent = update.Contents.Any(content => content is not UsageContent)
                    || !string.IsNullOrEmpty(update.Text);
                if (hasVisibleContent)
                {
                    visible = true;
                    firstUpdate ??= timeProvider.GetElapsedTime(started);
                }

                yield return new SynapseStreamUpdate(
                    descriptor.Alias,
                    update.Text,
                    update.Contents.ToArray(),
                    update.FinishReason,
                    false,
                    null,
                    timeProvider.GetElapsedTime(started),
                    firstUpdate)
                {
                    RawUpdate = update
                };
            }

            var status = finish switch
            {
                null => SynapseStatus.Incomplete,
                var reason when reason == ChatFinishReason.ContentFilter => SynapseStatus.Blocked,
                var reason when reason == ChatFinishReason.Length => SynapseStatus.Incomplete,
                _ => SynapseStatus.Success
            };
            var finalUsage = usage ?? SynapseUsage.Unavailable;
            var cost = Pricing.Estimate(descriptor.Price, finalUsage);
            if (reservation is not null)
            {
                reservation.Complete(cost.Amount);
            }

            var totalLatency = timeProvider.GetElapsedTime(started);
            RecordAttempt(descriptor.Alias, null, totalLatency, false);
            Diagnostics.Requests.Add(1, new KeyValuePair<string, object?>("alias", descriptor.Alias),
                new KeyValuePair<string, object?>("status", status.ToString()));
            Diagnostics.Duration.Record(totalLatency.TotalMilliseconds, new KeyValuePair<string, object?>("alias", descriptor.Alias));
            if (firstUpdate is { } ttft)
            {
                Diagnostics.TimeToFirstUpdate.Record(ttft.TotalMilliseconds, new KeyValuePair<string, object?>("alias", descriptor.Alias));
            }

            if (finalUsage.InputTokens is { } input)
            {
                Diagnostics.InputTokens.Add(input, new KeyValuePair<string, object?>("alias", descriptor.Alias));
            }

            if (finalUsage.OutputTokens is { } output)
            {
                Diagnostics.OutputTokens.Add(output, new KeyValuePair<string, object?>("alias", descriptor.Alias));
            }

            yield return new SynapseStreamUpdate(
                descriptor.Alias,
                null,
                [],
                finish,
                true,
                status,
                totalLatency,
                firstUpdate)
            {
                Usage = finalUsage
            };
            activity?.SetTag("synapse.model.alias", descriptor.Alias);
        }
        finally
        {
            rateLease?.Dispose();
            reservation?.Dispose();
            concurrency.Release();
        }
    }

    private async IAsyncEnumerable<ChatResponseUpdate> StreamRawAsync(
        IEnumerable<ChatMessage> messages,
        SynapseRequestOptions? options,
        ChatOptions? chatOptions,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var sawUsage = false;
        await foreach (var update in StreamAsync(messages, options, chatOptions, cancellationToken).ConfigureAwait(false))
        {
            if (update.RawUpdate is { } raw)
            {
                sawUsage |= raw.Contents.Any(content => content is UsageContent);
                yield return raw;
                continue;
            }

            var final = new ChatResponseUpdate(null, [])
            {
                FinishReason = update.FinishReason
            };
            if (!sawUsage && update.Usage is { } usage && usage.Source == UsageSource.Reported)
            {
                final.Contents.Add(new UsageContent(new UsageDetails
                {
                    InputTokenCount = usage.InputTokens,
                    OutputTokenCount = usage.OutputTokens,
                    TotalTokenCount = usage.TotalTokens,
                    CachedInputTokenCount = usage.CachedInputTokens,
                    ReasoningTokenCount = usage.ReasoningTokens
                }));
                sawUsage = true;
            }

            yield return final;
        }
    }
}
