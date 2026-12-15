using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Sunmeat.Synapse;

internal static class Diagnostics
{
    public const string Name = "Sunmeat.Synapse";
    public static readonly ActivitySource Source = new(Name, "1.0.0");
    private static readonly Meter Meter = new(Name, "1.0.0");

    public static readonly Counter<long> Requests = Meter.CreateCounter<long>("synapse.requests", "{request}",
        "Completed Synapse operations by outcome and trusted model alias.");
    public static readonly Counter<long> Attempts = Meter.CreateCounter<long>("synapse.attempts", "{attempt}",
        "Provider submissions by outcome, failure kind and retryability.");
    public static readonly Counter<long> Denials = Meter.CreateCounter<long>("synapse.denials", "{denial}",
        "Local budget or data-policy admission denials.");
    public static readonly Counter<long> CacheHits = Meter.CreateCounter<long>("synapse.cache.hits", "{hit}");
    public static readonly Counter<long> CacheMisses = Meter.CreateCounter<long>("synapse.cache.misses", "{miss}");
    public static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("synapse.duration", "ms");
    public static readonly Histogram<double> AttemptLatency = Meter.CreateHistogram<double>("synapse.attempt.duration", "ms");
    public static readonly Histogram<double> TimeToFirstUpdate = Meter.CreateHistogram<double>("synapse.stream.ttft", "ms",
        "Time from operation admission to the first visible streaming update.");
    public static readonly Counter<long> InputTokens = Meter.CreateCounter<long>("synapse.usage.input_tokens", "{token}");
    public static readonly Counter<long> OutputTokens = Meter.CreateCounter<long>("synapse.usage.output_tokens", "{token}");
    public static readonly Counter<double> EstimatedCost = Meter.CreateCounter<double>("synapse.cost.estimated", "USD",
        "Caller-priced local estimates when known; not a provider invoice.");
    public static readonly Counter<long> ToolRounds = Meter.CreateCounter<long>("synapse.tools.rounds", "{round}");
}
