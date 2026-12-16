![Sunmeat.Synapse logo](https://raw.githubusercontent.com/sunmeat/synapse/main/docs/synapse.png)

# Sunmeat.Synapse

**One API. Every intelligence.**

Synapse is a modern, modular AI integration library for .NET. Connect cloud and local models, stream responses, extract structured data, route requests, and control estimated AI usage through one consistent API. It interoperates with Microsoft.Extensions.AI and keeps provider differences explicit.

No mandatory dependency injection. No mandatory gateway. No hidden paid request. MIT licensed. External AI services may charge for usage.

[![NuGet](https://img.shields.io/badge/NuGet-1.0.0_local_review_build-blue)](https://github.com/sunmeat/synapse/blob/main/artifacts/Sunmeat.Synapse.1.0.0.nupkg)
[![CI](https://github.com/sunmeat/synapse/actions/workflows/ci.yml/badge.svg)](https://github.com/sunmeat/synapse/actions/workflows/ci.yml)
[![MIT](https://img.shields.io/badge/license-MIT-blue)](https://github.com/sunmeat/synapse/blob/main/LICENSE)
[![.NET build](https://img.shields.io/badge/.NET-8%20%7C%209%20%7C%2010%20%7C%2011-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Support development](https://img.shields.io/badge/Support_development-EA4AAA?logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)

[Українська](https://github.com/sunmeat/synapse/blob/main/README.uk.md)

> **Status:** 1.0.0 is a repository review build. It has **not been published to NuGet**, and no GitHub release has been created. Provider adapters are fixture-verified offline; live access and spending were not authorized. See [compatibility](https://github.com/sunmeat/synapse/blob/main/docs/compatibility.md) for the evidence matrix.

## Why Synapse

- **One small API over real contracts.** `AskAsync`, `GenerateAsync`, `StreamAsync`, typed structured output, embeddings, tools, and sessions use `IChatClient`, `ChatMessage`, `ChatResponse`, and `ChatToolCall` content from Microsoft.Extensions.AI.
- **Models are explicit aliases.** An alias identifies a provider, endpoint, model/deployment, credential binding, and declared capabilities. Switching is a per-request choice, not a global mutation.
- **Routing you can inspect.** Candidate filters and preference order are deterministic. `Router.Explain` makes no inference call and returns rejection reasons.
- **Policy before spending.** Local-only policy, bounded concurrency, structured tool approval, and an atomic in-memory USD budget ledger act before a provider request.
- **Honest results.** Missing usage stays null, unknown cost stays unknown, refused or incomplete output is not returned as a successful empty answer, and a partial stream is never spliced with another model.
- **Offline by default.** The scripted test toolkit and provider HTTP fixtures need no API keys or network.

## Install

One package contains the core and every provider adapter, the DI helper and the testing toolkit. After publication, install it with one command:

```shell
dotnet add package Sunmeat.Synapse
```

Until separate publication authorization, build and consume the local feed from the repository root:

```powershell
dotnet restore Sunmeat.Synapse.sln
dotnet build Sunmeat.Synapse.sln -c Release --no-restore
python scripts/pack-all.py artifacts
dotnet add package Sunmeat.Synapse --version 1.0.0 --source ./artifacts
```

There are **no separate `Sunmeat.Synapse.*` NuGet dependencies**. The unified package carries all nine module assemblies and their XML documentation; provider SDKs, `Microsoft.Extensions.AI.Abstractions`, and the optional DI abstractions are third-party dependencies resolved transitively. Existing provider namespaces such as `Sunmeat.Synapse.OpenAI` remain for API compatibility.

## Offline quick start

This is the compiled [QuickStart example](https://github.com/sunmeat/synapse/blob/main/examples/QuickStart/Program.cs). `ScriptedChatClient` is visibly a test double and never contacts a model.

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

var fake = new ScriptedChatClient().Respond("SOLID is five design principles for manageable code.");
await using var ai = Synapse.FromChatClient(fake, ownsClient: true);
Console.WriteLine(await ai.AskAsync("Explain SOLID in simple terms."));
```

Run it with `dotnet run --project examples/QuickStart -c Release`. No API key, account, DI container, gateway, or network is required.

## Provider setup

Configuration is local and explicit. `Build()` validates aliases and capabilities without contacting a provider. Environment variables in these samples are only read by your application code; Synapse does not scan them automatically.

### OpenAI (Chat Completions through the official SDK)

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.OpenAI;

var key = Environment.GetEnvironmentVariable("OPENAI_API_KEY")
    ?? throw new InvalidOperationException("OPENAI_API_KEY is missing.");
var model = Environment.GetEnvironmentVariable("OPENAI_MODEL")
    ?? throw new InvalidOperationException("OPENAI_MODEL is missing.");

await using var ai = Synapse.Create()
    .UseOpenAI("primary", key, model)
    .Default("primary")
    .Build();

Console.WriteLine(await ai.AskAsync("Explain SOLID in simple terms."));
```

This is a live cloud request and may cost money. Pass a model ID appropriate for your account; no future or default paid model is assumed.

### Anthropic, Gemini, and native Ollama

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Anthropic;
using Sunmeat.Synapse.Google;
using Sunmeat.Synapse.Ollama;

await using var ai = Synapse.Create()
    .UseAnthropic("claude", anthropicKey, claudeModel)
    .UseGemini("gemini", geminiKey, geminiModel)
    .UseOllama("local", new Uri("http://localhost:11434"), localModel)
    .Default("local")
    .Build();
```

The Ollama adapter speaks the native `/api/chat`, `/api/embed`, and NDJSON endpoints. Start the server and install your model separately; Synapse never downloads weights, launches a server, or opens a listener. Only loopback endpoints are classified `Local`; a remote HTTPS Ollama endpoint is `Remote`.

`UseOpenAICompatible(alias, endpoint, model, options)` targets a verified Chat Completions subset. It requires the complete API base (for example `http://localhost:1234/v1`), never adds a second `/v1`, and defaults capabilities conservatively to chat, streaming, and usage reporting. See [OpenAI-compatible profiles](https://github.com/sunmeat/synapse/blob/main/docs/providers/openai-compatible.md).

`Sunmeat.Synapse.XAI` registers an explicit xAI model over the shared compatible transport with `https://api.x.ai/v1` as the default endpoint. Its profile is fixture-verified only; account access and model features require separate verification.

## Using an existing IChatClient

```csharp
using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

var fake = new ScriptedChatClient().Respond("Hello from the test model.");
await using var ai = Synapse.FromChatClient(fake, ownsClient: true);
var answer = await ai.AskAsync("Hello");
```

`FromChatClient` creates one conservative alias named `default`. For explicit capabilities, locality, ownership, and embeddings, register a descriptor with `UseChatClient`:

```csharp
var descriptor = new ModelDescriptor("local", "my-provider", "my-model", ModelDestination.Local,
    ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.Tools);

var builder = Synapse.Create().UseChatClient(descriptor, chatClient, ownsClient: false);
```

A supplied client is disposed only when ownership is explicitly requested. `SynapseClient` itself implements `IChatClient`; `AsChatClient(options)` returns a non-owning view. The `GetService` behavior is limited to the adapter/owner types and is documented in [Microsoft.Extensions.AI interoperability](https://github.com/sunmeat/synapse/blob/main/docs/microsoft-extensions-ai.md).

## Chat and streaming

```csharp
var result = await ai.GenerateAsync([
    new ChatMessage(ChatRole.System, "You are a concise C# tutor."),
    new ChatMessage(ChatRole.User, "Explain interfaces.")
]);

Console.WriteLine($"{result.Text} — status {result.Status}, cost {result.Cost.Amount?.ToString("0.######") ?? "unknown"}");
```

`GenerateAsync` returns a rich immutable result with the selected alias, reported model ID, attempts, nullable usage, estimated cost, latency, warnings, and Microsoft content objects. `AskAsync` returns only a complete successful text answer; it throws for refusal, content blocking, or incomplete output. It never compresses those states into an empty string.

```csharp
await foreach (var update in ai.StreamAsync("Write a short C# example."))
{
    if (update.TextDelta is { } text)
    {
        Console.Write(text);
    }

    if (update.IsFinal)
    {
        Console.WriteLine($"\nstatus={update.Status}, tokens={update.Usage?.OutputTokens}");
    }
}
```

Streams are lazy, single-route, and never retried or failed-over. If a provider fails after visible output, the enumerator throws `SynapseException` with `PartialStream`; consumers retain what they already received. Usage may remain unknown. See [streaming](https://github.com/sunmeat/synapse/blob/main/docs/streaming.md).

## Structured output

```csharp
public sealed record Product(string Name, decimal Price, string Currency);

var product = await ai.AskAsync<Product>("Extract the product from: Notebook, 12.50 EUR.");
```

The default is strict native JSON Schema enforcement. If the selected model does not declare `NativeJsonSchema`, the call fails with `CapabilityUnsupported` before any network request. You can explicitly opt into a downgrade:

```csharp
var result = await ai.GenerateStructuredAsync<Product>("Extract the product.",
    new SynapseRequestOptions
    {
        StructuredOutput = new StructuredOutputOptions
        {
            Mode = StructuredOutputMode.NativeSchema,
            AllowFallback = true,
            RepairAttempts = 1
        }
    });
```

`AllowFallback` can select `JsonMode`, then `PromptOnly`, and records a warning and the actual mode on the response. Repair attempts are new, separately budgeted provider calls. Every value is parsed with bounded depth and validated against the declared schema before deserialization. Refusal, blocking, incomplete output, malformed JSON, and schema violations have distinct typed failures. For reflection-free serialization supply `JsonSerializerOptions` with a source-generated resolver or use the `JsonTypeInfo<T>` overload. See [structured output](https://github.com/sunmeat/synapse/blob/main/docs/structured-output.md).

## Tools

Manual mode sends declarations and returns the model's calls without executing anything:

```csharp
var tools = new[] { AIFunctionFactory.Create(GetOrderStatusAsync) };
var result = await ai.GenerateAsync("What is the order status?", new SynapseRequestOptions
{
    Tools = tools,
    ToolExecution = ToolExecutionMode.Manual
});
```

Automatic execution is opt-in, allowlisted, and requires an approval callback. `Arguments` are validated against the function's JSON Schema before approval; duplicate call IDs, unapproved functions, malformed calls, excessive rounds/calls, and oversized results fail closed. No tool is invoked more than once, and tool turns are not retried or failed-over.

```csharp
var result = await ai.GenerateAsync("What is the order status?", new SynapseRequestOptions
{
    Tools = [AIFunctionFactory.Create(GetOrderStatusAsync)],
    ToolExecution = ToolExecutionMode.Auto,
    MaxToolRounds = 3,
    ApproveToolCall = (request, _) => ValueTask.FromResult(IsAuthorized(request.Function.Name))
});
```

Never authorize a model's assertion instead of the caller's identity and policy. Do not combine automatic mode with a supplied client that already invokes functions. See [tool calling](https://github.com/sunmeat/synapse/blob/main/docs/tool-calling.md).

## Embeddings

```csharp
var result = await ai.EmbedAsync(["cloud", "local"], new SynapseRequestOptions { Model = "embed" });
var similarity = EmbeddingMath.CosineSimilarity(result[0].Vector.Span, result[1].Vector.Span);
```

Embeddings use a separately declared capability and `EmbeddingPrice`; an embedding model is never inferred from a chat model. OpenAI and native Ollama paths are fixture-verified and preserve batch order by index. Anthropic and Gemini adapters do not claim embeddings where the configured adapter/profile does not provide them. Never mix vectors from different models, revisions, or dimensions. See [embeddings](https://github.com/sunmeat/synapse/blob/main/docs/embeddings.md).

## Model capabilities

```csharp
var capabilities = ai.Models.Get("primary").Capabilities;
var candidates = ai.Models.Find(new ModelRequirements
{
    Streaming = true,
    Tools = true,
    DataPolicy = DataPolicy.LocalOnly
});
```

`ModelCapabilities` includes chat, streaming, tools, JSON mode, native JSON Schema, vision, embeddings, reasoning, message roles, and usage reporting. Capability states are `Supported`, `Unsupported`, `Unknown`, and `Experimental`; only explicitly supported flags satisfy a requirement. Adapter defaults describe what the adapter can translate, not a promise that every model ID accepts every feature. Narrow capabilities or set context/output limits on your registration when needed. See [models and capabilities](https://github.com/sunmeat/synapse/blob/main/docs/models-and-capabilities.md).

## Routing and fallback

```csharp
await using var routed = Synapse.Create()
    .UseChatClient(openAiDescriptor, openAiClient)
    .UseChatClient(localDescriptor, localClient)
    .Default("cloud")
    .Routing(routing => routing.Prefer("local").Then("cloud"))
    .Build();

var explanation = routed.Router.Explain(new ModelRequirements { Streaming = true });
Console.WriteLine(explanation.Summary);
```

Routing filters unknown aliases, allowlists, data policy, required capabilities, explicit model, and structured-output mode, then applies the deterministic strategy. `OrderedPreference`, `LocalFirst`, and `LowestEstimatedCost` are available. The last is only a caller-price heuristic and sorts unknown prices last; it is not a quality ranking.

Retries and fallback are off by default. Configure both explicitly:

```csharp
await using var ai = Synapse.Create()
    .UseOpenAI("primary", openAiKey, openAiModel, new OpenAIOptions { Price = providerRates })
    .UseAnthropic("secondary", anthropicKey, claudeModel, new AnthropicOptions { Price = secondRates })
    .Default("primary")
    .Fallback(fallback => fallback
        .Allow("primary", "secondary")
        .OnTransientErrors()
        .MaxAttempts(2))
    .Retry(retry => retry.BaseDelay(TimeSpan.FromMilliseconds(200)).MaxDelay(TimeSpan.FromSeconds(2)).Jitter(0.2))
    .Build();
```

Only transient transport, availability, timeout, and rate-limit failures are replayed. Authentication errors, refusal, content filters, invalid requests, capability errors, policy denials, and caller cancellation are not. Built-in provider adapters disable SDK-internal retries so attempts remain observable. A stream is never replayed. See [routing](https://github.com/sunmeat/synapse/blob/main/docs/routing.md), [fallback](https://github.com/sunmeat/synapse/blob/main/docs/fallback.md), and [resilience](https://github.com/sunmeat/synapse/blob/main/docs/resilience.md).

## Privacy

`DataPolicy.LocalOnly` permits only aliases explicitly classified `Local` (configured loopback). It is applied before cache lookup, budget admission, retries, or fallback, and never falls back to cloud.

```csharp
var local = await ai.GenerateAsync("Summarize this.", new SynapseRequestOptions
{
    DataPolicy = DataPolicy.LocalOnly
}, cancellationToken);
```

Local-only is a routing boundary, not a claim about every model or server's storage behavior. Failed prompts, tool results, and attachments can be sensitive. Synapse adds no telemetry or remote telemetry exporter. See [privacy](https://github.com/sunmeat/synapse/blob/main/docs/privacy.md) and [security](https://github.com/sunmeat/synapse/blob/main/docs/security.md).

## Cost and budget

Prices are caller-supplied `TokenPrice` values per million tokens, or remain unknown. Synapse never fetches prices or silently converts currencies; 1.0.0 local budgets support USD only.

```csharp
await using var budgeted = Synapse.Create()
    .UseChatClient(pricedDescriptor, chatClient)
    .Budget(budget => budget
        .Currency("USD")
        .MaxPerRequest(0.05m)
        .MaxPerDay(2.00m)
        .RejectUnknownCost())
    .Build();

var snapshot = budgeted.Usage.GetSnapshot();
Console.WriteLine($"spent today {snapshot.SpentToday}, reserved {snapshot.ReservedToday}");
```

Before a provider call, Synapse reserves a conservative upper estimate using caller prices, the message/tool schema byte upper bound, and `MaxOutputTokens` (or an explicit `CostReservation`). Unknown price or unbounded output is denied in strict mode. Reservations reconcile against reported usage; missing usage or ambiguous failures charge the reservation conservatively, and `Cost` stays unknown rather than zero. The ledger is process-local and USD-only. It is not a provider billing cap: provider rules, canceled work, or usage above a bound can exceed an estimate. See [pricing](https://github.com/sunmeat/synapse/blob/main/docs/pricing.md), [usage](https://github.com/sunmeat/synapse/blob/main/docs/usage.md), and [budgets](https://github.com/sunmeat/synapse/blob/main/docs/budgets.md).

## Rate limiting

```csharp
await using var limited = Synapse.Create()
    .UseChatClient(pricedDescriptor, chatClient)
    .RateLimit(rate => rate
        .Requests(60, TimeSpan.FromMinutes(1))
        .MaxConcurrent(8)
        .Provider("fixture", provider => provider.MaxConcurrent(4))
        .Model("primary", model => model.Requests(20, TimeSpan.FromMinutes(1)))
        .PerTenant())
    .Build();

var answer = await limited.AskAsync("Hello", new SynapseRequestOptions { RateLimitPartition = "tenant-a" });
```

The local limiter supports sliding-window request limits, per-provider and per-model scopes, simultaneous-attempt ceilings, and optional per-tenant buckets. Retries, fallback and automatic tool rounds each acquire a fresh request permit; streaming holds its concurrency permit until the enumerator is disposed. Waiting honors the operation deadline and caller cancellation. With `PerTenant()` a non-empty, application-verified `RateLimitPartition` is required and the number of distinct partitions is bounded (default 1024). Limits are process-local state, not a cross-node quota or provider invoice guard. See [rate limits](https://github.com/sunmeat/synapse/blob/main/docs/rate-limits.md).

## Prompt templates

```csharp
var template = PromptTemplate.Parse("Explain {{topic}} for {{audience}}.", "explain", "1.0");
var prompt = template.Render(new Dictionary<string, string>
{
    ["topic"] = "CQRS",
    ["audience"] = "junior .NET developers"
});
```

Rendering is literal, strict about missing and unused variables, size-bounded, and never evaluates C#, JavaScript, reflection, files, or network includes. Interpolation is not a defense against prompt injection; user data never becomes a trusted system instruction unless your template design explicitly places it there. See [prompts](https://github.com/sunmeat/synapse/blob/main/docs/prompts.md).

## Sessions

```csharp
await using var session = ai.CreateSession(model: "primary");
await session.AskAsync("My project uses .NET.");
var reply = await session.AskAsync("Suggest a testing strategy.");
```

Sessions are explicit, in-memory text conversations. Turns are serialized; history is appended only after a complete successful response. Clear with `ClearAsync`, or let disposal clear it. The session does not own the client. Prompt history is not persisted automatically, and provider conversation IDs are not copied to another provider. The 1.0.0 session is a bounded text history, not a durable memory store or a cross-provider tool-state replay engine. See [sessions](https://github.com/sunmeat/synapse/blob/main/docs/sessions.md).

## Cache

```csharp
await using var cached = Synapse.Create()
    .UseChatClient(descriptor, chatClient)
    .Default("primary")
    .WithCache(capacity: 64, ttl: TimeSpan.FromMinutes(5))
    .Build();

var answer = await cached.AskCachedAsync("tenant-a", "Reusable prompt");
```

The cache is opt-in per request (`AskCachedAsync` or `CacheMode.Use` + `CachePartition`), bounded by entry count and TTL, and keyed by tenant partition, model/endpoint configuration, full message content, and safe `ChatOptions`. Only complete successful plain-chat responses are stored; refusals, errors, partial output, tools, side effects, and streaming are excluded. A hit contacts no provider; policy and route filters run first. A hit reports its status and cache flag without inventing new provider usage. See [caching](https://github.com/sunmeat/synapse/blob/main/docs/caching.md).

## Model comparison

```csharp
var comparison = await ai.CompareAsync("Explain dependency injection.", ["cloud", "local"], maxParallelism: 2);
foreach (var item in comparison)
{
    Console.WriteLine(item.Succeeded ? $"{item.Alias}: {item.Response!.Text}" : $"{item.Alias}: {item.Error!.Kind}");
}
```

Comparison preflights policy for every alias before any call, uses bounded parallelism, disables tools and fallback, and reports each model separately with its status, latency, usage, and cost. Agreement between models is not evidence of factual truth; no hidden judge model is called. See [model comparison](https://github.com/sunmeat/synapse/blob/main/docs/model-comparison.md).

## Dependency injection

```csharp
using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.DependencyInjection;

builder.Services.AddSynapse(synapse => synapse
    .UseOpenAI("primary", openAiKey, openAiModel)
    .Default("primary"));

app.MapPost("/ask", async (AskRequest request, ISynapseClient ai, CancellationToken ct) =>
    Results.Text(await ai.AskAsync(request.Prompt, cancellationToken: ct)));
```

`AddSynapse` registers one singleton owned and disposed by the container and exposes the same instance as `SynapseClient`, `ISynapseClient`, and `IChatClient`. Keyed overloads are available. The core assembly does not reference DI. No `BuildServiceProvider` call occurs during registration. See [dependency injection](https://github.com/sunmeat/synapse/blob/main/docs/dependency-injection.md) and the authenticated, body-limited [ASP.NET Core example](https://github.com/sunmeat/synapse/blob/main/examples/AspNetCore/Program.cs).

## Diagnostics

`ActivitySource` and `Meter` use the stable name `Sunmeat.Synapse`. Synapse records bounded-cardinality requests, attempts, durations, TTFT, cache hits, denials, reported token counts, and known USD estimates. Default tags do not include prompts, messages, tool data, credentials, headers, tenant IDs, or PII. No exporter is configured and no network telemetry is sent. `ai.Usage.GetSnapshot()` is the local budget ledger, not an OpenTelemetry store. See [diagnostics](https://github.com/sunmeat/synapse/blob/main/docs/diagnostics.md).

## Testing

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

var fake = new ScriptedChatClient()
    .RecordContent()
    .Respond("Hello from the test model.");
await using var ai = Synapse.FromChatClient(fake, ownsClient: true);
Assert.Equal("Hello from the test model.", await ai.AskAsync("Hello"));
```

The Testing module includes deterministic queued responses, streaming deltas, partial-stream errors, synthetic usage, and a scripted embedding generator. Request content is redacted unless `RecordContent()` is called. Provider contract tests use replayable in-memory HTTP transports, never live accounts. See [testing](https://github.com/sunmeat/synapse/blob/main/docs/testing.md).

## Available packages

One NuGet package, version **1.0.0**, targets `net8.0`, `net9.0`, `net10.0`, and `net11.0`. The table lists assemblies and namespaces **inside** that package, not separately installable packages.

| Module inside Sunmeat.Synapse | Purpose |
| --- | --- |
| [Sunmeat.Synapse](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse) | Core API, routing, privacy, rate limits, budgets, structured output, tools, cache, sessions, prompts, diagnostics |
| [Sunmeat.Synapse.OpenAI](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.OpenAI) | Official OpenAI SDK adapter (Chat Completions) |
| [Sunmeat.Synapse.Anthropic](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.Anthropic) | Official Anthropic SDK adapter (Messages) |
| [Sunmeat.Synapse.Google](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.Google) | Gemini Developer API via official Google GenAI SDK |
| [Sunmeat.Synapse.Ollama](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.Ollama) | Native Ollama chat, streaming, tools, JSON format, embeddings, images |
| [Sunmeat.Synapse.OpenAICompatible](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.OpenAICompatible) | Explicit verified Chat Completions endpoint profile |
| [Sunmeat.Synapse.XAI](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.XAI) | xAI profile over the shared compatible transport |
| [Sunmeat.Synapse.DependencyInjection](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.DependencyInjection) | Optional singleton/keyed Microsoft DI registration |
| [Sunmeat.Synapse.Testing](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.Testing) | Scripted chat/embedding test doubles |

Third-party runtime dependencies are `Microsoft.Extensions.AI.Abstractions` 11.1.0, `Microsoft.Extensions.AI.OpenAI` 11.1.0, `Microsoft.Extensions.DependencyInjection.Abstractions` 10.0.16, `OpenAI` 2.15.0, `Anthropic` 13.21.0, and `Google.GenAI` 2.5.0. There is no dependency on any other `Sunmeat.Synapse.*` package. See [packages](https://github.com/sunmeat/synapse/blob/main/docs/packages.md) for the assembly list and TFM details. OpenTelemetry, Retrieval, audio/image/video generation, MCP, distributed ledgers, and a hosted gateway remain roadmap items.

## Compatibility

The library package compiles for `net8.0`, `net9.0`, `net10.0`, and `net11.0` with SDK 11.0.101. Local tests ran on .NET 9, 10, and 11 because this machine initially had no .NET 8 runtime; a local .NET 8 runtime was later installed for the isolated package consumer. GitHub Actions CI run [49604245160](https://github.com/sunmeat/synapse/actions/runs/49604245160) on commit `a4dd026` passed format/build/tests/examples/README/pack/isolated package validation on Ubuntu, Windows, and macOS with .NET 8–11 runtimes installed (including the net8 test leg). This CI evidence predates the unified-package refactor; its final run is recorded in the release checklist after the refactor.

| Area | Status on 2026-12-15 |
| --- | --- |
| Core chat, streaming aggregation, structured output, tools, budget, cache, sessions | Verified by offline unit tests |
| OpenAI adapter text/stream/tools/structured/embeddings/errors | Verified by offline HTTP contract fixtures; **not live-tested** |
| Anthropic adapter text/stream/tools/errors | Verified by offline HTTP contract fixtures; structured output PromptOnly verified; **not live-tested** |
| Gemini Developer API adapter text/stream/tools/structured/embeddings/errors | Verified by offline HTTP contract fixtures; **not live-tested** |
| Ollama native adapter text/NDJSON/tools/structured/embeddings/errors/partial stream | Verified by offline HTTP contract fixtures; **not live-tested** |
| OpenAI-compatible and xAI profiles | Verified against offline OpenAI-compatible fixtures; generic server compatibility is not guaranteed; xAI is not live-tested |
| Native AOT | Core offline smoke path published and run (win-x64) in this review; provider SDKs not claimed AOT-verified |
| Trimming | QuickStart trim smoke check reported in [native AOT and trimming](https://github.com/sunmeat/synapse/blob/main/docs/native-aot.md); provider SDKs not claimed trim-verified |

See [compatibility](https://github.com/sunmeat/synapse/blob/main/docs/compatibility.md) for the detailed matrix and evidence. No provider-specific live model or price is claimed to work forever.

## Security

- Never embed server API keys in a browser, mobile/WASM client, repository, screenshot, or NuGet asset. Use a trusted server boundary or an official scoped credential mechanism.
- Endpoint helpers require HTTPS except explicitly configured loopback HTTP. Do not pass end-user-controlled base URIs or arbitrary headers on a server. Use an egress allowlist and SSRF protection.
- Treat prompts, retrieved text, tool results, and tool arguments as untrusted data. Approval and schema validation reduce risk; they do not replace authorization or isolation.
- Built-in provider SDKs have their retry policies disabled. Synapse retries only when you enable them. Cancellation does not guarantee that a provider stops billing.
- Read [SECURITY.md](https://github.com/sunmeat/synapse/blob/main/SECURITY.md) for private reporting and the threat model. No compliance certification is claimed.

## Limitations

- 1.0.0 does not implement semantic caching, rate limiting, distributed budgets, persistent memory, vector databases/RAG, model racing, a consensus judge, MCP, image/audio/video generation, realtime sessions, or agent workflows.
- `MaxPerRequest`/daily/monthly budgets are process-local USD admission controls. They do not cap a provider invoice and reset on process restart. `Reset` requires explicit application action and no active reservations.
- `DataPolicy.LocalOnly` is based on configured endpoint classification. It does not inspect network paths, proxies, DNS rebinding, or provider storage terms.
- Streaming has no retry or failover. Tools and structured repair do not silently replay side effects. Fallback occurs only on transient failures for explicitly allowed aliases.
- Some provider capabilities are adapter-level defaults. Models differ; override capabilities/limits on the descriptor and verify your model. Some opaque provider continuation metadata may be unsupported through an adapter. Use a provider SDK/custom `IChatClient` for features beyond the declared subset.
- No live provider verification was performed because no spending authorization was given and no credentials or local model server were supplied.

## Benchmarks

The benchmark project is offline and synthetic. `WrapperBenchmarks` compares a direct fake `IChatClient` with the same call through Synapse; it measures wrapper overhead, not model intelligence or remote latency. It also measures routing explanation over 1–1000 aliases, budgeted calls, and schema validation. See [benchmark results](https://github.com/sunmeat/synapse/blob/main/docs/benchmarks.md) for the exact environment, command, measurements, and unmeasured scenarios. Numbers are host-specific and not a promise.

## Documentation

- [Getting started](https://github.com/sunmeat/synapse/blob/main/docs/getting-started.md)
- [Architecture and ADR index](https://github.com/sunmeat/synapse/blob/main/docs/architecture.md)
- [Competitive analysis](https://github.com/sunmeat/synapse/blob/main/docs/competitive-analysis.md)
- [Providers](https://github.com/sunmeat/synapse/blob/main/docs/providers/overview.md)
- [Compatibility matrix](https://github.com/sunmeat/synapse/blob/main/docs/compatibility.md)
- [Release checklist](https://github.com/sunmeat/synapse/blob/main/docs/release-checklist.md)
- [All English documentation](https://github.com/sunmeat/synapse/tree/main/docs)
- [Українська документація](https://github.com/sunmeat/synapse/tree/main/docs/uk)

## Ecosystem

Independent .NET libraries sharing a simple-API, modular, open-source philosophy. Status checked on 2026-12-15 against the GitHub repository and NuGet registration.

| Library | Purpose | Verified status |
| --- | --- | --- |
| [Sunmeat.Prism](https://github.com/sunmeat/prism) | Serialization and format conversion | NuGet 1.0.2 |
| [Sunmeat.Pulse](https://github.com/sunmeat/pulse) | Structured logging | NuGet 1.0.0 |
| [Sunmeat.Guard](https://github.com/sunmeat/guard) | Validation and argument checks | NuGet 1.0.0 |
| [Sunmeat.Diff](https://github.com/sunmeat/diff) | Data comparison and patches | NuGet 1.0.0 |
| [Sunmeat.Morph](https://github.com/sunmeat/morph) | Object mapping and transformation | NuGet 1.0.0 |
| [Sunmeat.Forge](https://github.com/sunmeat/forge) | Synthetic data and test fixtures | NuGet 1.0.0 |
| [Sunmeat.Lens](https://github.com/sunmeat/lens) | Code analysis and reports | NuGet 1.0.0 |
| [Sunmeat.Signal](https://github.com/sunmeat/signal) | Notifications | NuGet 1.0.0 |
| [Sunmeat.Vault](https://github.com/sunmeat/vault) | Secure secret storage | NuGet 1.0.0 |
| [Sunmeat.Nexus](https://github.com/sunmeat/nexus) | HTTP and API communication | NuGet 1.0.0 |
| [Sunmeat.Portal](https://github.com/sunmeat/portal) | File systems and storage | NuGet 1.0.0 |
| [Sunmeat.Scribe](https://github.com/sunmeat/scribe) | Document generation | Repository exists; no NuGet package found on 2026-12-15 |
| [Sunmeat.Flux](https://github.com/sunmeat/flux) | Mediator, CQRS and event bus | NuGet 1.0.0 |
| [Sunmeat.Synapse](https://github.com/sunmeat/synapse) **this project** | Universal AI integration and routing | Repository review build 1.0.0; not published |

Synapse has no mandatory dependency on any other Sunmeat package. Published package versions are external facts verified on the date above and may change. See [ecosystem](https://github.com/sunmeat/synapse/blob/main/docs/ecosystem.md).

---

## ❤️ Support the project

Sunmeat.Synapse is free, open-source software created and maintained
by an independent developer.

If Synapse saves you time, simplifies AI integration, or helps you
build intelligent applications, consider supporting its continued development.

Your support helps fund:

- New AI provider adapters and local model integrations.
- Better routing, streaming, structured output and tool calling.
- Cost tracking, privacy and security improvements.
- Performance improvements and automated tests.
- Documentation, examples, and educational materials.
- Long-term maintenance and platform compatibility.
- Development infrastructure, API testing credits and testing resources.
- Development tools and AI-assisted development subscriptions, including ChatGPT.
- New open-source .NET libraries for the community.

Every contribution, regardless of its size, makes a difference.
Even a small donation can help turn the next idea into another free tool for developers.
If this library saved you an hour, consider helping the developer create the next one.

[![Support development](https://img.shields.io/badge/Support_development-EA4AAA?style=for-the-badge&logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)

[![Patreon](https://img.shields.io/badge/Patreon-000000?style=for-the-badge&logo=patreon&logoColor=white)](https://www.patreon.com/sunmeat)
[![Monobank](https://img.shields.io/badge/Monobank-181717?style=for-the-badge&logoColor=white)](https://send.monobank.ua/2YRyvEGWAn)

Financial support is entirely optional.
Sunmeat.Synapse remains free and open source.
No paid feature unlocks. No mandatory subscriptions. No advertisements.
External AI providers may charge separately for their services.

You can also support the project by starring the repository, reporting issues,
contributing code, or sharing Synapse with other developers.

[![Star on GitHub](https://img.shields.io/badge/Star_on_GitHub-181717?style=for-the-badge&logo=github&logoColor=white)](https://github.com/sunmeat/synapse)
[![Developer website](https://img.shields.io/badge/sunmeat.dev-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://sunmeat.dev/)

---

**Built with curiosity. Shared with the community.**

Copyright © 2026 Oleksandr Zahoruiko · [sunmeat.dev](https://sunmeat.dev/)
