using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

internal sealed record StructuredSpec(
    System.Text.Json.JsonElement Schema,
    string Name,
    string? Description,
    StructuredOutputOptions Options);

internal sealed record RouteCandidate(ModelRegistration Registration, StructuredOutputMode? StructuredMode);

internal sealed record RoutePlan(RouteExplanation Explanation, IReadOnlyList<RouteCandidate> ExecutableCandidates);

public sealed partial class SynapseClient
{
    internal RouteExplanation ExplainRoutes(ModelRequirements requirements, SynapseRequestOptions options)
    {
        ArgumentNullException.ThrowIfNull(requirements);
        ArgumentNullException.ThrowIfNull(options);
        ThrowIfDisposed();
        var allowed = IntersectAliases(requirements.AllowedAliases, options.AllowedAliases);
        var merged = requirements with
        {
            RequiredCapabilities = requirements.RequiredCapabilities | options.RequiredCapabilities,
            DataPolicy = requirements.DataPolicy == DataPolicy.LocalOnly || options.DataPolicy == DataPolicy.LocalOnly
                ? DataPolicy.LocalOnly : requirements.DataPolicy,
            AllowedAliases = allowed
        };
        return PlanRoutes(options, merged, null, includeConfiguredFallback: true).Explanation;
    }

    private RoutePlan PlanRoutes(
        SynapseRequestOptions options,
        ModelRequirements requirements,
        StructuredSpec? structured,
        bool includeConfiguredFallback)
    {
        var explicitModel = options.Model is not null;
        var routingOrder = explicitModel || routing is null || routing.Mode != RoutingMode.OrderedPreference
            ? [] : routing.Order;
        var authorizedFallback = options.FallbackModels.Count > 0
            ? options.FallbackModels
            : includeConfiguredFallback && fallbackPolicy is not null ? fallbackPolicy.AllowedAliases : [];

        var requested = new List<string>();
        if (explicitModel)
        {
            requested.Add(options.Model!);
            requested.AddRange(options.FallbackModels);
        }
        else
        {
            requested.AddRange(routingOrder);
            requested.Add(primary);
            requested.AddRange(options.FallbackModels);
            if (includeConfiguredFallback && options.FallbackModels.Count == 0 && fallbackPolicy is not null)
            {
                requested.AddRange(fallbackPolicy.AllowedAliases);
            }
        }

        // Ordered/preference and global ranking strategies may consider every registered alias. With no routing
        // strategy only the default, explicit fallback, and configured fallback aliases are candidates.
        var routingIncludesAll = routing is not null && (routing.Mode != RoutingMode.OrderedPreference || routing.Order.Count > 0);
        var declaredInPreference = new HashSet<string>(routingOrder, StringComparer.OrdinalIgnoreCase);
        var decisionOrder = explicitModel
            ? requested.Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            : routingOrder.Count > 0
                ? routingOrder.Concat(requested).Concat(registrations.Select(r => r.Descriptor.Alias))
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                : routingIncludesAll
                    ? registrations.Select(r => r.Descriptor.Alias).Concat(requested)
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                    : requested.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var evaluations = new List<Evaluation>();
        var unknown = new List<Evaluation>();
        var registrationIndex = registrations.Select((registration, index) => (registration, index))
            .ToDictionary(pair => pair.registration.Descriptor.Alias, pair => pair.index, StringComparer.OrdinalIgnoreCase);
        foreach (var alias in decisionOrder)
        {
            if (!models.TryGetValue(alias, out var registration))
            {
                unknown.Add(new Evaluation(alias, null, -1, false, "Unknown alias"));
                continue;
            }

            var inPreference = !explicitModel && routingOrder.Count > 0 && declaredInPreference.Contains(alias);
            string? rejection = null;
            if (!explicitModel && routingOrder.Count > 0 && !inPreference && !authorizedFallback.Contains(alias, StringComparer.OrdinalIgnoreCase))
            {
                rejection = "Not included in ordered routing preference";
            }

            StructuredOutputMode? effective = null;
            if (rejection is null)
            {
                var matched = RoutingEvaluation.Matches(registration.Descriptor, requirements, out var matchReason);
                if (!matched)
                {
                    rejection = matchReason;
                }
            }

            if (rejection is null && structured is not null)
            {
                effective = ChooseStructuredMode(registration.Descriptor, structured);
                if (effective is null)
                {
                    rejection = "Missing requested structured-output enforcement mode";
                }
            }

            var rank = explicitModel
                ? IndexOfIgnoreCase(requested, alias)
                : routingOrder.Count > 0
                    ? inPreference ? IndexOfIgnoreCase(routingOrder, alias) : 10_000 + registrationIndex[alias]
                    : string.Equals(alias, primary, StringComparison.OrdinalIgnoreCase)
                        ? -1
                        : registrationIndex[alias];
            var evaluation = new Evaluation(alias, registration, rank, rejection is null, rejection ?? "Eligible")
            {
                StructuredMode = effective
            };
            if (!explicitModel && routing is not null && routing.Mode == RoutingMode.LocalFirst && evaluation.Eligible)
            {
                evaluation.Rank = registration.Descriptor.Destination == ModelDestination.Local ? 0 : 1;
            }

            evaluations.Add(evaluation);
        }

        if (!explicitModel && routing is { Mode: RoutingMode.LowestEstimatedCost })
        {
            evaluations = evaluations.Where(item => item.Eligible).OrderBy(item => item.Registration!.Descriptor,
                    Comparer<ModelDescriptor>.Create(RoutingEvaluation.CompareByCost))
                .Concat(evaluations.Where(item => !item.Eligible)).ToList();
            for (var i = 0; i < evaluations.Count; i++)
            {
                evaluations[i].Rank = i;
            }
        }
        else if (!explicitModel && routing is { Mode: RoutingMode.LocalFirst })
        {
            var eligible = evaluations.Where(item => item.Eligible).OrderBy(item => item.Rank)
                .ThenBy(item => string.Equals(item.Alias, primary, StringComparison.OrdinalIgnoreCase) ? -1 : registrationIndex[item.Alias]).ToList();
            evaluations = eligible.Concat(evaluations.Where(item => !item.Eligible)).ToList();
        }
        else
        {
            evaluations = evaluations.OrderBy(item => item.Rank).ThenBy(item => registrationIndex.GetValueOrDefault(item.Alias, int.MaxValue)).ToList();
        }

        // Ordered decisions are stable: eligible candidates first, then rejected candidates, with unknown aliases last.
        var eligibleOrdered = evaluations.Where(item => item.Eligible).ToList();
        if (explicitModel)
        {
            eligibleOrdered = eligibleOrdered.OrderBy(item => IndexOfIgnoreCase(requested, item.Alias)).ToList();
        }

        var selected = eligibleOrdered.FirstOrDefault();
        var fallbackSet = authorizedFallback.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var executable = new List<RouteCandidate>();
        if (selected is not null)
        {
            executable.Add(new(selected.Registration!, selected.StructuredMode));
            foreach (var candidate in eligibleOrdered.Skip(1))
            {
                if (fallbackSet.Contains(candidate.Alias))
                {
                    executable.Add(new(candidate.Registration!, candidate.StructuredMode));
                }
            }
        }

        var decisions = eligibleOrdered.Select(item => new RouteDecision(item.Alias, true, "Eligible"))
            .Concat(evaluations.Where(item => !item.Eligible).Select(item => new RouteDecision(item.Alias, false, item.Reason)))
            .Concat(unknown.Select(item => new RouteDecision(item.Alias, false, item.Reason)))
            .ToArray();
        var policyName = explicitModel ? "ExplicitAlias" : routing?.Mode.ToString() ?? "DefaultAlias";
        var summary = selected is null
            ? "No registered model satisfies this request policy."
            : "Selected '" + selected.Alias + "' using " + policyName + ".";
        var explanation = new RouteExplanation(selected?.Alias, decisions, policyName, summary);
        return new RoutePlan(explanation, executable);
    }

    private static StructuredOutputMode? ChooseStructuredMode(ModelDescriptor descriptor, StructuredSpec spec)
    {
        var mode = spec.Options.Mode;
        if (descriptor.Supports(ModelCapabilities.NativeJsonSchema) && mode == StructuredOutputMode.NativeSchema)
        {
            return StructuredOutputMode.NativeSchema;
        }

        if (mode is StructuredOutputMode.NativeSchema or StructuredOutputMode.JsonMode)
        {
            if (descriptor.Supports(ModelCapabilities.JsonMode) && (mode == StructuredOutputMode.JsonMode || spec.Options.AllowFallback))
            {
                return StructuredOutputMode.JsonMode;
            }

            return spec.Options.AllowFallback && descriptor.Supports(ModelCapabilities.Chat)
                ? StructuredOutputMode.PromptOnly
                : null;
        }

        return descriptor.Supports(ModelCapabilities.Chat) ? StructuredOutputMode.PromptOnly : null;
    }

    private static SynapseException NoRouteException(RoutePlan plan, SynapseRequestOptions options)
    {
        var decisions = plan.Explanation.Candidates;
        var kind = decisions.Any(decision => !decision.Eligible && decision.Reason.Contains("LocalOnly", StringComparison.OrdinalIgnoreCase))
            ? FailureKind.DataPolicyDenied
            : decisions.Any(decision => decision.Reason == "Unknown alias") && decisions.All(decision => !decision.Eligible)
                ? FailureKind.Configuration
                : FailureKind.CapabilityUnsupported;
        return new SynapseException(kind, "No configured model satisfies the request policy.");
    }

    private static IReadOnlyCollection<string>? IntersectAliases(IReadOnlyCollection<string>? left, IReadOnlyCollection<string>? right)
    {
        if (left is null)
        {
            return right;
        }

        if (right is null)
        {
            return left;
        }

        return left.Where(alias => right.Contains(alias, StringComparer.OrdinalIgnoreCase)).ToArray();
    }

    private static int IndexOfIgnoreCase(IReadOnlyList<string> values, string alias)
    {
        for (var i = 0; i < values.Count; i++)
        {
            if (string.Equals(values[i], alias, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return int.MaxValue;
    }

    private sealed class Evaluation(string alias, ModelRegistration? registration, int rank, bool eligible, string reason)
    {
        public string Alias { get; } = alias;
        public ModelRegistration? Registration { get; } = registration;
        public int Rank { get; set; } = rank;
        public bool Eligible { get; } = eligible;
        public string Reason { get; } = reason;
        public StructuredOutputMode? StructuredMode { get; init; }
    }
}
