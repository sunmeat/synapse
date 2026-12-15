# Changelog

All notable changes are documented here. The format follows Keep a Changelog and the project uses SemVer.

## [Unreleased]

### Added

- Bilingual English/Ukrainian quick-start and reference docs.
- Release automation improvements pending after review.

## [1.0.0] - 2026-12-15 (repository review build, not published)

### Added

- `Sunmeat.Synapse` core with explicit alias registry, Microsoft.Extensions.AI interop, deterministic routing explanations, streaming, typed structured output with local JSON Schema validation, manual and approval-gated automatic tools, prompt templates, isolated sessions, exact-response cache, model comparison, and an interruptible local USD budget ledger.
- `Sunmeat.Synapse.OpenAI`, `Sunmeat.Synapse.Anthropic`, `Sunmeat.Synapse.Google`, `Sunmeat.Synapse.XAI`, `Sunmeat.Synapse.Ollama`, and `Sunmeat.Synapse.OpenAICompatible` provider modules with SDK-internal retries disabled and offline contract fixtures.
- `Sunmeat.Synapse.DependencyInjection` singleton and keyed registrations.
- `Sunmeat.Synapse.Testing` with a visibly synthetic scripted chat client and embedding generator.
- English and Ukrainian documentation, original Synapse icon, MIT license, funding metadata, examples, benchmarks, security/concurrency/provider contract tests and local package verification.

### Known limitations

- Provider adapters are fixture-verified in the default suite; no live account calls were made. See the capability matrix for the exact scope.
- Native AOT/trimming: core smoke path only; provider SDKs are not claimed AOT-verified.
- Budgets are process-local USD ledgers and admission controls, not provider invoice guarantees. Logs are not billing records.
- Rate limiting, semantic caching, distributed ledgers, multi-agent workflows, retrieval/RAG, and richer multimodal modules are roadmap items, not 1.0.0 features.
