using System.Globalization;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.Anthropic;
using Sunmeat.Synapse.Google;
using Sunmeat.Synapse.Ollama;
using Sunmeat.Synapse.OpenAI;
using Sunmeat.Synapse.OpenAICompatible;
using Sunmeat.Synapse.XAI;

// Explicit opt-in live smoke harness. Never referenced by default tests or workflows with untrusted PR context.
if (Environment.GetEnvironmentVariable("SYNAPSE_LIVE_TESTS_AUTHORIZED") != "1")
{
    Console.Error.WriteLine("Refusing live inference: SYNAPSE_LIVE_TESTS_AUTHORIZED must be explicitly set to 1.");
    return 2;
}

var provider = (args.Length > 0 ? args[0] : Environment.GetEnvironmentVariable("SYNAPSE_LIVE_PROVIDER") ?? string.Empty).Trim().ToLowerInvariant();
var model = Environment.GetEnvironmentVariable("SYNAPSE_LIVE_MODEL");
if (string.IsNullOrWhiteSpace(provider) || string.IsNullOrWhiteSpace(model))
{
    Console.Error.WriteLine("Set SYNAPSE_LIVE_PROVIDER and SYNAPSE_LIVE_MODEL explicitly. No default model is assumed.");
    return 2;
}

var capText = Environment.GetEnvironmentVariable("SYNAPSE_LIVE_COST_CAP_USD") ?? "0.01";
if (!decimal.TryParse(capText, NumberStyles.Number, CultureInfo.InvariantCulture, out var cap) || cap <= 0m || cap > 1m)
{
    Console.Error.WriteLine("SYNAPSE_LIVE_COST_CAP_USD must be a positive local reservation no greater than 1 USD.");
    return 2;
}

var endpointOverride = Environment.GetEnvironmentVariable("SYNAPSE_LIVE_ENDPOINT");
var builder = Synapse.Create();
switch (provider)
{
    case "openai":
        builder.UseOpenAI("live", Require("OPENAI_API_KEY"), model,
            new OpenAIOptions { Endpoint = endpointOverride is null ? null : new Uri(endpointOverride) });
        break;
    case "anthropic":
        builder.UseAnthropic("live", Require("ANTHROPIC_API_KEY"), model,
            new AnthropicOptions { Endpoint = endpointOverride is null ? null : new Uri(endpointOverride) });
        break;
    case "google":
        builder.UseGemini("live", Require("GEMINI_API_KEY"), model,
            new GoogleGenAIOptions { Endpoint = endpointOverride is null ? null : new Uri(endpointOverride) });
        break;
    case "xai":
        builder.UseXAI("live", Require("XAI_API_KEY"), model,
            new XAIOptions { Endpoint = endpointOverride is null ? null : new Uri(endpointOverride) });
        break;
    case "ollama":
        builder.UseOllama("live", new Uri(endpointOverride ?? "http://localhost:11434"), model);
        break;
    case "openai-compatible":
        if (endpointOverride is null)
        {
            throw new InvalidOperationException("SYNAPSE_LIVE_ENDPOINT is required for openai-compatible.");
        }

        builder.UseOpenAICompatible("live", new Uri(endpointOverride), model,
            new OpenAICompatibleOptions { ApiKey = Environment.GetEnvironmentVariable("SYNAPSE_COMPAT_API_KEY") });
        break;
    default:
        throw new InvalidOperationException("Unsupported SYNAPSE_LIVE_PROVIDER: " + provider);
}

await using var ai = builder.Default("live")
    .Budget(budget => budget.Currency("USD").MaxPerRequest(cap).RejectUnknownCost(true))
    .Build();

Console.WriteLine($"Live smoke: provider={provider}, model={model}, local reservation cap={cap.ToString(CultureInfo.InvariantCulture)} USD, one request. Provider billing may differ from this local cap.");
var result = await ai.GenerateAsync("Reply with exactly: Sunmeat.Synapse live smoke OK",
    new SynapseRequestOptions { CostReservation = cap, Timeout = TimeSpan.FromSeconds(60) },
    new ChatOptions { MaxOutputTokens = 32 });
Console.WriteLine($"status={result.Status}; alias={result.Alias}; reportedModel={result.ActualModelId}; inputTokens={result.Usage.InputTokens?.ToString(CultureInfo.InvariantCulture) ?? "unknown"}; outputTokens={result.Usage.OutputTokens?.ToString(CultureInfo.InvariantCulture) ?? "unknown"}; attempts={result.Attempts.Count}");
Console.WriteLine("LIVE_SMOKE_COMPLETED");
return result.Status == SynapseStatus.Success ? 0 : 1;

static string Require(string name) =>
    Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value
        : throw new InvalidOperationException(name + " is required for this live provider.");
