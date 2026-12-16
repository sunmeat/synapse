using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

public sealed partial class SynapseClient
{
    private async Task<SynapseResponse> GenerateWithToolsAsync(
        IReadOnlyList<ChatMessage> messages,
        SynapseRequestOptions options,
        ChatOptions? chatOptions,
        CancellationToken cancellationToken)
    {
        if (options.StructuredOutput is not null)
        {
            throw new SynapseException(FailureKind.InvalidRequest,
                "Structured output cannot be combined with automatic tool execution.");
        }

        if (options.CacheMode == CacheMode.Use)
        {
            throw new SynapseException(FailureKind.InvalidRequest, "Automatic tool execution cannot be cached.");
        }

        if (options.ApproveToolCall is null)
        {
            throw new SynapseException(FailureKind.Configuration,
                "Automatic tool execution requires an approval callback in SynapseRequestOptions.ApproveToolCall.");
        }

        if (chatOptions?.Tools is { Count: > 0 })
        {
            throw new SynapseException(FailureKind.InvalidRequest,
                "In automatic mode, declare functions only in SynapseRequestOptions.Tools so every call is governed by the approval policy.");
        }

        var functions = options.Tools;
        if (functions is null || functions.Count is < 1 or > 32)
        {
            throw new SynapseException(FailureKind.InvalidRequest, "Automatic tool execution requires one to 32 allowlisted functions.");
        }

        var allowed = new Dictionary<string, AIFunction>(StringComparer.Ordinal);
        foreach (var function in functions)
        {
            if (function is null || string.IsNullOrWhiteSpace(function.Name) || !allowed.TryAdd(function.Name, function))
            {
                throw new SynapseException(FailureKind.Configuration, "Automatic tool function names must be non-empty and unique.");
            }
        }

        using var operationDeadline = CreateDeadline(options.Timeout ?? DefaultTimeout, cancellationToken);
        var singleOptions = options with
        {
            Timeout = TimeSpan.FromDays(1),
            FallbackModels = [],
            TransientRetries = 0,
            ToolExecution = ToolExecutionMode.Manual,
            CacheMode = CacheMode.Bypass
        };
        var history = messages.Select(message => message.Clone()).ToList();
        var usedCallIds = history.SelectMany(message => message.Contents).OfType<FunctionCallContent>()
            .Select(call => call.CallId).Where(id => !string.IsNullOrWhiteSpace(id))
            .ToHashSet(StringComparer.Ordinal);
        var attempts = new List<SynapseAttempt>();
        var usages = new List<SynapseUsage>();
        var costs = new List<SynapseCost>();
        var warnings = new List<string>();
        var started = timeProvider.GetTimestamp();
        var totalCalls = 0;

        for (var round = 0; round < options.MaxToolRounds; round++)
        {
            SingleOutcome outcome;
            try
            {
                outcome = await GenerateSingleAsync(history, singleOptions, chatOptions, null,
                    allowConfiguredFallback: false, operationDeadline.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException("The tool operation was cancelled by the caller.", cancellationToken);
            }
            catch (OperationCanceledException) when (operationDeadline.IsCancellationRequested)
            {
                throw new SynapseException(FailureKind.Timeout, "The tool operation exceeded its total deadline.");
            }
            catch (SynapseException error)
            {
                throw error.WithAttempts(attempts.Concat(error.Attempts.Select(item => item with { Sequence = attempts.Count + item.Sequence })).ToArray());
            }

            var response = outcome.Response;
            usages.Add(response.Usage);
            costs.Add(response.Cost);
            foreach (var item in response.Attempts)
            {
                attempts.Add(item with { Sequence = attempts.Count + 1 });
            }

            warnings.AddRange(response.Warnings.Where(warning => !warnings.Contains(warning, StringComparer.Ordinal)));
            Diagnostics.ToolRounds.Add(1, new KeyValuePair<string, object?>("round", round + 1));
            if (response.Status != SynapseStatus.Success)
            {
                return AggregateToolResponse(response, usages, costs, attempts, warnings, timeProvider.GetElapsedTime(started));
            }

            var calls = response.Response.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>().ToArray();
            if (calls.Length == 0)
            {
                return AggregateToolResponse(response, usages, costs, attempts, warnings, timeProvider.GetElapsedTime(started));
            }

            if (round + 1 >= options.MaxToolRounds)
            {
                throw new SynapseException(FailureKind.ToolFailed, "The model requested a tool call after the configured tool-round limit.",
                    innerException: null).WithAttempts(attempts.ToArray());
            }

            if (totalCalls + calls.Length > options.MaxToolCalls)
            {
                throw new SynapseException(FailureKind.ToolFailed, "The model requested more tool calls than the configured limit.")
                    .WithAttempts(attempts.ToArray());
            }

            var validated = new List<(FunctionCallContent Call, AIFunction Function)>(calls.Length);
            foreach (var call in calls)
            {
                if (call.InformationalOnly || call.Exception is not null || !allowed.TryGetValue(call.Name, out var function)
                    || string.IsNullOrWhiteSpace(call.CallId) || !usedCallIds.Add(call.CallId)
                    || call.Arguments is null)
                {
                    throw new SynapseException(FailureKind.ToolFailed,
                        "The model requested an unapproved, duplicate, or malformed tool call.").WithAttempts(attempts.ToArray());
                }

                if (!JsonValueConversion.TryToElement(call.Arguments, out var arguments))
                {
                    throw new SynapseException(FailureKind.ToolFailed,
                        "The model's function arguments could not be represented as JSON.").WithAttempts(attempts.ToArray());
                }

                var violations = JsonSchemaValidator.Validate(arguments, function.JsonSchema);
                if (violations.Count > 0)
                {
                    throw new SynapseException(FailureKind.ToolFailed,
                        "The model's function arguments failed the declared JSON Schema at " + violations[0].Path + ".")
                        .WithAttempts(attempts.ToArray());
                }

                validated.Add((call, function));
            }

            // Collect every approval before any side effect in this model turn is executed.
            foreach (var pair in validated)
            {
                bool approved;
                try
                {
                    approved = await options.ApproveToolCall(new ToolApprovalRequest(pair.Call, pair.Function, round), operationDeadline.Token)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException("The tool approval request was cancelled by the caller.", cancellationToken);
                }
                catch (OperationCanceledException) when (operationDeadline.IsCancellationRequested)
                {
                    throw new SynapseException(FailureKind.Timeout, "The tool approval wait exceeded the operation deadline.")
                        .WithAttempts(attempts.ToArray());
                }
                catch (SynapseException error)
                {
                    throw error.WithAttempts(attempts.ToArray());
                }
                catch (Exception)
                {
                    throw new SynapseException(FailureKind.ToolFailed, "The tool approval callback failed.")
                        .WithAttempts(attempts.ToArray());
                }

                if (!approved)
                {
                    throw new SynapseException(FailureKind.ToolFailed, "A local tool call was not approved by the application.")
                        .WithAttempts(attempts.ToArray());
                }
            }

            foreach (var message in response.Response.Messages)
            {
                history.Add(message.Clone());
            }

            foreach (var pair in validated)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (operationDeadline.IsCancellationRequested)
                {
                    throw new SynapseException(FailureKind.Timeout, "The tool operation exceeded its total deadline.")
                        .WithAttempts(attempts.ToArray());
                }

                object? value;
                try
                {
                    value = await pair.Function.InvokeAsync(new AIFunctionArguments(pair.Call.Arguments), operationDeadline.Token)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException("The tool invocation was cancelled by the caller.", cancellationToken);
                }
                catch (OperationCanceledException) when (operationDeadline.IsCancellationRequested)
                {
                    throw new SynapseException(FailureKind.Timeout, "The local tool exceeded the operation deadline.")
                        .WithAttempts(attempts.ToArray());
                }
                catch (Exception)
                {
                    // Deliberately omit the exception and its message: tool arguments and results may be sensitive.
                    throw new SynapseException(FailureKind.ToolFailed, "A local tool invocation failed.")
                        .WithAttempts(attempts.ToArray());
                }

                string sizeText;
                try
                {
                    sizeText = SerializeToolResultSize(pair.Function, value);
                }
                catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException)
                {
                    throw new SynapseException(FailureKind.ToolFailed,
                        "The local tool result could not be serialized for the model.").WithAttempts(attempts.ToArray());
                }

                if (Encoding.UTF8.GetByteCount(sizeText) > options.MaxToolResultBytes)
                {
                    throw new SynapseException(FailureKind.ToolFailed,
                        "The local tool result exceeded the configured byte limit.").WithAttempts(attempts.ToArray());
                }

                history.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(pair.Call.CallId, value)]));
            }

            totalCalls += validated.Count;
        }

        throw new SynapseException(FailureKind.ToolFailed, "The automatic tool loop ended without a final response.")
            .WithAttempts(attempts.ToArray());
    }

    private static string SerializeToolResultSize(AIFunction function, object? value)
    {
        if (JsonValueConversion.TryToElement(value, out var element))
        {
            return element.GetRawText();
        }

        if (value is null)
        {
            return "null";
        }

        // The function's metadata may use source-generated JSON contracts. Serialize through the non-generic
        // JsonTypeInfo overload so the core tool loop stays free of reflection annotations.
        var typeInfo = function.JsonSerializerOptions.GetTypeInfo(value.GetType());
        return JsonSerializer.Serialize(value, typeInfo);
    }

    private SynapseResponse AggregateToolResponse(
        SynapseResponse last,
        IReadOnlyList<SynapseUsage> usages,
        IReadOnlyList<SynapseCost> costs,
        IReadOnlyList<SynapseAttempt> attempts,
        IReadOnlyList<string> warnings,
        TimeSpan latency) =>
        last with
        {
            Attempts = attempts.ToArray(),
            Usage = SynapseUsage.Sum(usages),
            Cost = AggregateCost(costs),
            Latency = latency,
            Warnings = warnings.ToArray()
        };
}
