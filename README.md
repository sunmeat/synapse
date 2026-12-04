# Sunmeat.Synapse

[![Sunmeat.Synapse](https://raw.githubusercontent.com/sunmeat/synapse/main/docs/synapse.png)](https://github.com/sunmeat/synapse)

**One API. Every intelligence.**

Synapse brings cloud and local AI models into one .NET API. Use built-in HTTP adapters or an existing `IChatClient`, choose where prompts may go, and apply an application-side budget.

[Українська](https://github.com/sunmeat/synapse/blob/main/README.uk.md)

## Install

Version **1.0.0** is available as a local build artifact for review. The single `Sunmeat.Synapse` package includes routing, all built-in adapters, dependency injection and test doubles.

```bash
dotnet pack src/Sunmeat.Synapse -c Release -o artifacts
dotnet add package Sunmeat.Synapse --version 1.0.0 --no-restore
dotnet restore --source /absolute/path/to/artifacts --source https://api.nuget.org/v3/index.json
```

When using a feed that already contains the package, run `dotnet add package Sunmeat.Synapse --version 1.0.0`. Microsoft AI and DI abstractions restore as ordinary NuGet dependencies. No provider SDK, gateway, or database is required.

## Offline quick start

```csharp
using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

using var fixture = new ScriptedChatClient((_, _, _) =>
    Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Hello from an offline fixture."))));

await using var ai = Synapse.FromChatClient(fixture);
Console.WriteLine(await ai.AskAsync("Hello!"));
```

Run the same example with `dotnet run --project examples/QuickStart`. It uses an explicit test double.

## Providers

| Adapter | Text | Streaming | Embeddings | Verification |
| --- | --- | --- | --- | --- |
| OpenAI Chat Completions | Yes | SSE | Explicit embedding model | Offline fixtures |
| Anthropic Messages | Yes | SSE | — | Offline fixtures |
| Gemini Developer API | Yes | SSE | — | Offline fixtures |
| Ollama native API | Yes | NDJSON | Explicit embedding model | Offline fixtures |
| OpenAI-compatible | Compatible text schema | Compatible SSE | Compatible embeddings schema | Generic offline fixtures |

Start with `Synapse.Create().UseOpenAI(alias, apiKey, model)` or use `UseAnthropic`, `UseGemini`, `UseOllama`, or `UseOpenAICompatible`. Call `Default(alias)` when configuring multiple aliases. Supply model IDs and credentials explicitly. Built-in adapters never start or install an Ollama model.

## Routing and application policy

- `Explain` shows which explicitly selected aliases are eligible. `LocalOnly` and the optional allowlist are evaluated before transport.
- `ChatAsync` returns the chosen model, response, and attempts. Retry and fallback require explicit options and are disabled for tool and continuation calls. A stream stays on one route.
- `UsdBudget` admits concurrent requests using an explicit USD reservation, then uses token usage and caller-supplied pricing when both counts and prices are available. Unknown or interrupted requests charge the reservation. Actual provider charges can exceed a reservation.
- `AskJsonAsync` parses and validates output locally. Use `ConversationSession` for bounded in-memory text history and `PromptTemplate` for literal variable substitution.
- Enable `WithTextCache` and call `AskCachedAsync` for bounded exact-response reuse under an application-verified tenant partition.
- Pass a custom `IChatClient` for advanced provider capabilities, including tool calls. Use `ChatWithFunctionsAsync` for a bounded opt-in function loop and `CompareAsync` for a policy-checked comparison. Use `AsChatClient` to consume the routed client from Microsoft.Extensions.AI. Optional DI registration is available through `AddSynapse`.

## Compatibility and limitations

Targets .NET 8, 9, 10, and 11. Built-in adapters implement text-only requests; native schema enforcement and built-in provider tool calling, image/audio inputs, explicit xAI certification, durable budgets and model racing are outside this build. The built-in adapters are verified using HTTP fixtures. Live accounts, local models, and Native AOT require separate verification.

- [Technical guide](https://github.com/sunmeat/synapse/blob/main/docs/guide.md)
- [Release checklist](https://github.com/sunmeat/synapse/blob/main/docs/release-checklist.md)
- [Security policy](https://github.com/sunmeat/synapse/blob/main/SECURITY.md)
- [MIT license](https://github.com/sunmeat/synapse/blob/main/LICENSE)

---

## Sunmeat ecosystem

Independent .NET libraries with a shared philosophy: simple APIs, modularity and open source.

| Library | Purpose | NuGet / Status |
| --- | --- | --- |
| [Sunmeat.Prism](https://github.com/sunmeat/prism) | Serialization and format conversion | [NuGet](https://www.nuget.org/packages/Sunmeat.Prism) |
| [Sunmeat.Pulse](https://github.com/sunmeat/pulse) | Structured logging | [NuGet](https://www.nuget.org/packages/Sunmeat.Pulse) |
| [Sunmeat.Nexus](https://github.com/sunmeat/nexus) | HTTP requests and API communication | [NuGet](https://www.nuget.org/packages/Sunmeat.Nexus) |
| [Sunmeat.Lens](https://github.com/sunmeat/lens) | Code analysis and architecture visualization | [NuGet](https://www.nuget.org/packages/Sunmeat.Lens) · [Roslyn](https://www.nuget.org/packages/Sunmeat.Lens.Roslyn) · [Raster](https://www.nuget.org/packages/Sunmeat.Lens.Raster) |
| [Sunmeat.Guard](https://github.com/sunmeat/guard) | Validation and argument checks | [NuGet](https://www.nuget.org/packages/Sunmeat.Guard) |
| [Sunmeat.Diff](https://github.com/sunmeat/diff) | Data comparison and patches | [NuGet](https://www.nuget.org/packages/Sunmeat.Diff) |
| [Sunmeat.Morph](https://github.com/sunmeat/morph) | Object mapping and transformation | [NuGet](https://www.nuget.org/packages/Sunmeat.Morph) |
| [Sunmeat.Forge](https://github.com/sunmeat/forge) | Synthetic data and test fixtures | [NuGet](https://www.nuget.org/packages/Sunmeat.Forge) |
| [Sunmeat.Signal](https://github.com/sunmeat/signal) | Multichannel notifications | [NuGet](https://www.nuget.org/packages/Sunmeat.Signal) · [Extensions.DependencyInjection](https://www.nuget.org/packages/Sunmeat.Signal.Extensions.DependencyInjection) |
| [Sunmeat.Vault](https://github.com/sunmeat/vault) | Cryptography and secret storage | [NuGet](https://www.nuget.org/packages/Sunmeat.Vault) |
| [Sunmeat.Portal](https://github.com/sunmeat/portal) | File systems, storage and backups | [NuGet](https://www.nuget.org/packages/Sunmeat.Portal/) |
| [Sunmeat.Scribe](https://github.com/sunmeat/scribe) | Document generation and processing | In development |
| [Sunmeat.Flux](https://github.com/sunmeat/flux) | In-process Mediator, CQRS and Event Bus | In development |
| [Sunmeat.Synapse](https://github.com/sunmeat/synapse) **(this project)** | Unified AI API and model routing | In development |

[All published packages](https://www.nuget.org/profiles/sunmeat) · [Ecosystem website](https://sunmeat.dev/)

---

## ❤️ Support the project

Voluntary support helps fund development, testing, documentation and new open-source .NET libraries.

[![Support development](https://img.shields.io/badge/Support_development-EA4AAA?style=for-the-badge&logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)
[![Patreon](https://img.shields.io/badge/Patreon-000000?style=for-the-badge&logo=patreon&logoColor=white)](https://www.patreon.com/sunmeat)
[![Monobank](https://img.shields.io/badge/Monobank-181717?style=for-the-badge&logoColor=white)](https://send.monobank.ua/2YRyvEGWAn)
[![Star on GitHub](https://img.shields.io/badge/Star_on_GitHub-181717?style=for-the-badge&logo=github&logoColor=white)](https://github.com/sunmeat/synapse)
[![Developer website](https://img.shields.io/badge/sunmeat.dev-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://sunmeat.dev/)

---

**Built with curiosity. Shared with the community.**

Copyright © 2026 Oleksandr Zahoruiko · [sunmeat.dev](https://sunmeat.dev/)
