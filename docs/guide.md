# Synapse technical guide

## One installable package

`Sunmeat.Synapse` contains the public routing layer, protocol adapters, DI registration and offline fixtures in one DLL per target framework. The XML docs, two READMEs, MIT license and package icon are bundled. The separate `.snupkg` contains portable debug symbols. External dependencies consist of Microsoft AI and DI abstractions plus their dependencies.

```mermaid
flowchart LR
    App[Application or IChatClient consumer] --> Router[Synapse route and request policy]
    Router --> Budget[Concurrency and budget admission]
    Budget --> Standard[Existing IChatClient]
    Budget --> HTTP[Built-in HTTP protocol adapters]
    HTTP --> Cloud[OpenAI, Anthropic, Gemini or compatible service]
    HTTP --> Local[Ollama]
```

## Protocol coverage

| Adapter | HTTP API | Chat | Stream | Embeddings |
| --- | --- | --- | --- | --- |
| OpenAI | `/v1/chat/completions`, `/v1/embeddings` | Text, usage and finish reason | SSE | Configured model |
| Anthropic | `/v1/messages`, version `2023-06-01` | Text, usage and finish reason | SSE | — |
| Gemini Developer API | `v1beta` generateContent and streamGenerateContent | Text, usage and finish reason | SSE | — |
| Ollama | `/api/chat`, `/api/embed` | Text and usage | NDJSON | Configured model |
| OpenAI-compatible | caller-selected HTTPS base URL | Text schema fixture | SSE framing | OpenAI embedding schema |
| Application client | Microsoft.Extensions.AI | Supplied contract | Supplied contract | Optional supplied generator |

Protocol behavior is verified against offline fixtures. Protocol references include [OpenAI](https://platform.openai.com/docs/api-reference/chat), [Anthropic](https://platform.claude.com/docs/en/api/messages), [Gemini](https://ai.google.dev/api/generate-content) and [Ollama](https://docs.ollama.com/api/introduction). Endpoint authentication and model entitlement require live verification by the application. There is no automatic model probing or background request.

## Routing and security

Declare an alias per model, endpoint and credential. Built-in routes are remote except explicit HTTP loopback. Custom clients are trusted to honor their declared destination. A route plan uses the selected alias, explicit fallback aliases, an allowlist when given, and all required capabilities. Order is deterministic. `CompareAsync` validates every alias against the policy before sending any request; it calls each sequentially. Use separate sessions, budgets, configurations and credentials where tenants must remain isolated.

Built-in transports pin credentials to their configured endpoint, disable redirects and cookies, and cap responses at 4 MiB. Local HTTP disables proxies in the default transport. Only applications that control their transport should inject an `HttpClient`; its redirect, proxy, logging and handler policy then belongs to the caller. Do not accept endpoint configuration or API keys from untrusted prompt content. Use a trusted endpoint allowlist for application-level SSRF protection and configure egress controls when appropriate.

One deadline covers queueing and execution. Chat fallback and optional bounded retries apply only to normalized transient failures. They may incur another provider charge. Streams use one route and surface termination when a terminal protocol event is missing. Credentials, endpoint error bodies and prompts are absent from built-in exception messages. Optional activity spans carry operation names only. Complete operations and dispose streaming enumerators before disposing the owning client.

## Results, tools and costs

The opt-in exact text cache is bounded by capacity and TTL, partitioned by an application-verified tenant key and model alias, and keyed by a prompt digest. Route eligibility is checked before every lookup. Only successful text is retained. Concurrent misses may perform separate requests. Keep caching disabled for prompts and responses that should not stay in process memory.

`AskJsonAsync` checks a single JSON value against an application predicate. Provider schema enforcement is not emulated. Use a supplied tool-capable `IChatClient` for manual tool calls, or opt into `ChatWithFunctionsAsync` with explicit `AIFunction` declarations. It pins one route, limits rounds and calls, rejects duplicates and unknown names, and gives the model declarations without executable delegates. The application is responsible for tool argument validation and side effects. Built-in protocol adapters handle text only.

The ledger accounts in USD using application-provided token rates per million tokens. Reservation admission is atomic even when the ledger is shared across clients. Unknown usage, interruption or errors charge the reservation. Known actual costs may exceed it and block subsequent admissions. Compare and tool loops reserve separately for each provider call. Usage reports preserve missing values. This ledger neither caps provider invoices nor persists across process restarts.

## Build and verify

```bash
dotnet restore
dotnet format --verify-no-changes --no-restore
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
dotnet pack -c Release --no-build -o artifacts
bash scripts/check-package.sh artifacts
```

[Українська версія](https://github.com/sunmeat/synapse/blob/main/docs/uk/guide.md)
