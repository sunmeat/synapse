using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

public sealed partial class SynapseClient
{
    /// <summary>Compares two to eight explicitly selected aliases sequentially under the same policy.</summary>
    public async Task<IReadOnlyList<SynapseChatResult>> CompareAsync(string prompt, IReadOnlyList<string> aliases,
        SynapseRequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        ArgumentNullException.ThrowIfNull(aliases);
        var selection = aliases.ToArray();
        if (selection.Length is < 2 or > 8 || selection.Distinct(StringComparer.OrdinalIgnoreCase).Count() != selection.Length)
        {
            throw new ArgumentException("Supply two to eight distinct model aliases.", nameof(aliases));
        }

        options ??= new();
        using var deadline = Deadline(options, cancellationToken);
        var plans = selection.Select(alias => options with { Model = alias, FallbackModels = [], TransientRetries = 0 }).ToArray();
        foreach (var plan in plans)
        {
            _ = Routes(plan, ModelCapabilities.Chat);
        }

        var results = new List<SynapseChatResult>(plans.Length);
        foreach (var plan in plans)
        {
            results.Add(await ChatAsync([new(ChatRole.User, prompt)], plan, cancellationToken: deadline.Token).ConfigureAwait(false));
        }

        return results.AsReadOnly();
    }

    /// <summary>
    /// Runs a bounded, non-streaming function loop against a single tool-capable model.
    /// The application is responsible for tool authorization, argument validation and side effects.
    /// </summary>
    public async Task<SynapseChatResult> ChatWithFunctionsAsync(IEnumerable<ChatMessage> messages, IEnumerable<AIFunction> functions,
        SynapseRequestOptions? options = null, int maxRounds = 2, int maxCalls = 8, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(functions);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRounds, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxRounds, 8);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxCalls, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxCalls, 32);

        var allowed = functions.Take(33).ToDictionary(function => function.Name, StringComparer.Ordinal);
        if (allowed.Count is < 1 or > 32)
        {
            throw new ArgumentException("Supply one to 32 distinctly named functions.", nameof(functions));
        }

        options ??= new();
        options = options with
        {
            RequiredCapabilities = options.RequiredCapabilities | ModelCapabilities.Tools,
            FallbackModels = [],
            TransientRetries = 0
        };

        using var deadline = Deadline(options, cancellationToken);
        var history = messages.Select(message => message.Clone()).ToList();
        var usedCallIds = history.SelectMany(message => message.Contents).OfType<FunctionCallContent>()
            .Select(call => call.CallId).ToHashSet(StringComparer.Ordinal);
        var declarations = new ChatOptions { Tools = allowed.Values.Select(function => (AITool)function.AsDeclarationOnly()).ToList() };

        for (int round = 0; ; round++)
        {
            var result = await ChatAsync(history, options, declarations, deadline.Token).ConfigureAwait(false);
            var calls = result.Response.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>().ToArray();
            if (calls.Length == 0)
            {
                return result;
            }

            if (round >= maxRounds || calls.Length > maxCalls)
            {
                throw new SynapseException(FailureKind.Rejected, "The function-call limit was reached.");
            }

            foreach (var call in calls)
            {
                if (call.InformationalOnly || call.Exception is not null || !allowed.ContainsKey(call.Name) ||
                    string.IsNullOrWhiteSpace(call.CallId) || !usedCallIds.Add(call.CallId))
                {
                    throw new SynapseException(FailureKind.Rejected, "The model requested an unapproved or invalid function call.");
                }
            }

            maxCalls -= calls.Length;
            history.AddRange(result.Response.Messages);
            foreach (var call in calls)
            {
                deadline.Token.ThrowIfCancellationRequested();
                AIFunctionArguments args = call.Arguments is { } arguments ? new(arguments) : new();
                object? value = await allowed[call.Name].InvokeAsync(args, deadline.Token).ConfigureAwait(false);
                history.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(call.CallId, value)]));
            }
        }
    }
}
