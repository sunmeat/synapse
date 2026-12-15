using System.Collections;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

/// <summary>Ranking strategy used after candidate policy filters.</summary>
public enum RoutingMode
{
    /// <summary>The configured ordered preference list.</summary>
    OrderedPreference,
    /// <summary>Locally classified candidates first, then other eligible candidates.</summary>
    LocalFirst,
    /// <summary>Lowest caller-supplied price, with unknown prices last and stable ties.</summary>
    LowestEstimatedCost
}

/// <summary>Immutable routing preference snapshot.</summary>
public sealed record RoutingPolicy(RoutingMode Mode, IReadOnlyList<string> Order);

/// <summary>Fluent deterministic routing preference builder.</summary>
public sealed class RoutingBuilder
{
    private readonly List<string> order = [];
    private RoutingMode mode = RoutingMode.OrderedPreference;

    /// <summary>Starts an ordered preference list with the first alias.</summary>
    public RoutingBuilder Prefer(string alias)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        order.Add(alias);
        mode = RoutingMode.OrderedPreference;
        return this;
    }

    /// <summary>Adds the next alias to an ordered preference list.</summary>
    public RoutingBuilder Then(string alias)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        order.Add(alias);
        mode = RoutingMode.OrderedPreference;
        return this;
    }

    /// <summary>Prefers explicitly local destinations, then other eligible destinations in registration order.</summary>
    public RoutingBuilder LocalFirst()
    {
        mode = RoutingMode.LocalFirst;
        return this;
    }

    /// <summary>
    /// Prefers the lowest sum of caller-supplied input and output rates. This is a price heuristic, not a quality or
    /// measured-cost ranking. Unknown prices sort last.
    /// </summary>
    public RoutingBuilder LowestEstimatedCost()
    {
        mode = RoutingMode.LowestEstimatedCost;
        return this;
    }

    internal RoutingPolicy Build() => new(mode, order.ToArray());
}

/// <summary>Immutable fallback policy snapshot.</summary>
public sealed record FallbackPolicy(IReadOnlyList<string> AllowedAliases, bool TransientOnly, int MaxAttempts);

/// <summary>Fluent builder for opt-in, bounded fallback across the listed aliases.</summary>
public sealed class FallbackBuilder
{
    private readonly List<string> aliases = [];
    private bool transientOnly = true;
    private int maxAttempts = 2;

    /// <summary>Sets the aliases that may participate in fallback, in order.</summary>
    public FallbackBuilder Allow(params string[] aliases)
    {
        ArgumentNullException.ThrowIfNull(aliases);
        this.aliases.Clear();
        foreach (var alias in aliases)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(alias);
            this.aliases.Add(alias);
        }

        return this;
    }

    /// <summary>Only transient transport, rate, availability, and timeout failures trigger another attempt.</summary>
    public FallbackBuilder OnTransientErrors()
    {
        transientOnly = true;
        return this;
    }

    /// <summary>Caps total provider submissions for one operation, including the first.</summary>
    public FallbackBuilder MaxAttempts(int attempts)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempts, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(attempts, 8);
        maxAttempts = attempts;
        return this;
    }

    internal FallbackPolicy Build() => new(aliases.ToArray(), transientOnly, maxAttempts);
}

/// <summary>Reason one alias was accepted or rejected during route evaluation.</summary>
public sealed record RouteDecision(string Alias, bool Eligible, string Reason);

/// <summary>Immutable, prompt-free route evaluation. A preview executes no inference and guarantees no future health or price.</summary>
public sealed record RouteExplanation(
    string? Selected,
    IReadOnlyList<RouteDecision> Candidates,
    string Policy,
    string Summary);

/// <summary>Immutable snapshot of registered model descriptors.</summary>
public sealed class ModelRegistry : IReadOnlyList<ModelDescriptor>
{
    private readonly IReadOnlyDictionary<string, ModelDescriptor> byAlias;
    private readonly IReadOnlyList<ModelDescriptor> ordered;

    internal ModelRegistry(IReadOnlyList<ModelDescriptor> descriptors)
    {
        ordered = descriptors;
        byAlias = descriptors.ToDictionary(descriptor => descriptor.Alias, StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public int Count => ordered.Count;

    /// <inheritdoc />
    public ModelDescriptor this[int index] => ordered[index];

    /// <summary>Gets a descriptor by alias. Aliases are matched case-insensitively.</summary>
    public ModelDescriptor Get(string alias)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        if (!byAlias.TryGetValue(alias, out var descriptor))
        {
            throw new KeyNotFoundException("No model registration exists for alias '" + alias + "'.");
        }

        return descriptor;
    }

    /// <summary>Returns every registered descriptor without executing inference.</summary>
    public IReadOnlyList<ModelDescriptor> All => ordered;

    /// <summary>Finds registered descriptors satisfying the explicit capability requirements.</summary>
    public IReadOnlyList<ModelDescriptor> Find(ModelRequirements requirements)
    {
        ArgumentNullException.ThrowIfNull(requirements);
        return ordered.Where(descriptor => RoutingEvaluation.Matches(descriptor, requirements, out _)).ToArray();
    }

    /// <inheritdoc />
    public IEnumerator<ModelDescriptor> GetEnumerator() => ordered.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Pure, deterministic route explanation over one immutable client snapshot.</summary>
public sealed class SynapseRouter
{
    private readonly SynapseClient owner;

    internal SynapseRouter(SynapseClient owner) => this.owner = owner;

    /// <summary>Explains capability and policy filters for a requested capability set without making network calls.</summary>
    public RouteExplanation Explain(ModelRequirements requirements, SynapseRequestOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(requirements);
        return owner.ExplainRoutes(requirements, options ?? new SynapseRequestOptions());
    }
}

internal static class RoutingEvaluation
{
    public static bool Matches(ModelDescriptor descriptor, ModelRequirements requirements, out string reason)
    {
        if (requirements.DataPolicy == DataPolicy.LocalOnly && descriptor.Destination != ModelDestination.Local)
        {
            reason = "Excluded by LocalOnly data policy";
            return false;
        }

        if (!Enum.IsDefined(requirements.DataPolicy) || requirements.DataPolicy != DataPolicy.Default && requirements.DataPolicy != DataPolicy.LocalOnly)
        {
            reason = "Unknown data policy; denied fail-closed";
            return false;
        }

        if (requirements.AllowedAliases is { } allowed && !allowed.Contains(descriptor.Alias, StringComparer.OrdinalIgnoreCase))
        {
            reason = "Excluded by the alias allowlist";
            return false;
        }

        var required = requirements.RequiredCapabilities;
        if (requirements.Streaming) required |= ModelCapabilities.Streaming;
        if (requirements.Tools) required |= ModelCapabilities.Tools;
        if (requirements.Embeddings) required |= ModelCapabilities.Embeddings;
        if (requirements.Vision) required |= ModelCapabilities.Vision;
        if (requirements.Reasoning) required |= ModelCapabilities.Reasoning;
        if (!descriptor.Supports(required))
        {
            reason = "Missing required capability: " + (required & ~descriptor.Capabilities);
            return false;
        }

        if (requirements.StructuredOutput && !descriptor.Supports(ModelCapabilities.NativeJsonSchema)
            && !descriptor.Supports(ModelCapabilities.JsonMode))
        {
            reason = "Missing structured-output capability";
            return false;
        }

        if (requirements.MinimumContextTokens is { } minimum)
        {
            if (descriptor.ContextWindowTokens is null)
            {
                reason = "Context window is unknown";
                return false;
            }

            if (descriptor.ContextWindowTokens < minimum)
            {
                reason = "Context window is below the required minimum";
                return false;
            }
        }

        reason = "Eligible";
        return true;
    }

    public static ModelRequirements ForRequest(SynapseRequestOptions options, ModelCapabilities required, bool structured = false)
    {
        var requiredCapabilities = required | options.RequiredCapabilities | ModelCapabilities.Chat;
        return new ModelRequirements
        {
            RequiredCapabilities = requiredCapabilities,
            DataPolicy = options.DataPolicy,
            AllowedAliases = options.AllowedAliases,
            StructuredOutput = structured
        };
    }

    public static int CompareByCost(ModelDescriptor left, ModelDescriptor right)
    {
        var leftPrice = left.Price is { } lp ? lp.Input + lp.Output : decimal.MaxValue;
        var rightPrice = right.Price is { } rp ? rp.Input + rp.Output : decimal.MaxValue;
        var byPrice = leftPrice.CompareTo(rightPrice);
        return byPrice != 0 ? byPrice : string.Compare(left.Alias, right.Alias, StringComparison.OrdinalIgnoreCase);
    }
}
