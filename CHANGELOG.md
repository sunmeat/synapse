# Changelog

All notable changes are documented here. The format follows Keep a Changelog and the project uses SemVer.

## [Unreleased]

No unreleased feature changes are known. This section is reserved for the next version.

## [1.0.0] - 2026-12-16 (repository review build, not published)

### Added

- **One NuGet package:** `dotnet add package Sunmeat.Synapse` provides the core, all six provider adapters, OpenAI-compatible/xAI profiles, DI and Testing. The package includes nine module assemblies and XML docs per TFM and has no dependency on any `Sunmeat.Synapse.*` package.
- Core API with explicit alias registry, Microsoft.Extensions.AI interoperability, deterministic routing explanations, streaming, typed structured output with local JSON Schema validation, manual and approval-gated automatic tools, prompt templates, isolated sessions, exact-response cache, model comparison, and an atomic local USD budget ledger.
- OpenAI, Anthropic, Google Gemini Developer API, xAI, native Ollama and OpenAI-compatible provider adapters with SDK-internal retries disabled, offline contract fixtures, and provider vision/image plus reasoning fixtures where the adapter declares those capabilities.
- Safe opt-in local rate limiting: sliding-window request limits, per-provider and per-model scopes, simultaneous-attempt ceilings, optional caller-verified tenant partitions with a bounded partition count, deadline/cancellation handling, and accounting for retries, fallback, tool rounds, embeddings and streams.
- `AddSynapse` singleton and keyed registrations in the optional DependencyInjection module; `ScriptedChatClient` and the scripted embedding generator in Testing.
- English and Ukrainian documentation, original Synapse icon, MIT license, funding metadata, examples, benchmarks, security/concurrency/provider contract tests, single-package isolated verification and coverage checks.

### Changed

- Distribution consolidated from nine packages into one unified `Sunmeat.Synapse` package; internal source projects are non-packable and keep their existing DLL, namespace and public API boundaries.
- Tool approval callbacks now receive the operation deadline token, so caller cancellation and timeout stop a waiting approval. Automatic tool mode rejects a missing tool list before any provider call.
- `ScriptedChatClient.RespondStreamThenError` now emits its configured deltas before throwing, enabling real partial-stream tests.

### Fixed

- Provider request/response fixtures now cover HTTP 401/403/429/5xx, malformed responses, timeouts, caller cancellation and partial streaming; error messages stay sanitized.
- Local JSON Schema validation handles non-numeric validator values without throwing and remains bounded by depth and reported-error limits.

### Known limitations

- Provider adapters are fixture-verified in the default suite; no live account calls or paid inference were made. See the compatibility matrix for exact scope and model caveats.
- Native AOT/trimming: core smoke path only; provider SDKs and reflection-based user types are not claimed AOT-verified.
- Rate limits and budgets are process-local admission controls, not provider invoice guarantees. Distributed quotas, durable budgets, semantic caching, RAG, MCP, realtime and richer multimodal generation remain roadmap items.
