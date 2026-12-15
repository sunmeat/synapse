# Compatibility and evidence matrix

Snapshot date: **2026-12-15**. Verified below means offline deterministic tests at this snapshot, unless a live status is stated. No provider account, credential, model server or paid inference was used. Status words: Verified (offline), Limited, Experimental, Not tested, Unsupported, Planned. A transport fixture does not prove an account, model entitlement or production behavior.

## SDK / runtime environment

| Item | Observed |
| --- | --- |
| .NET SDK | 11.0.101 stable |
| Installed runtimes | .NET 9.0.11, 10.0.16, 11.0.1; no .NET 8 runtime locally |
| OS | Windows 11 x64 |
| Library TFMs | net8.0, net9.0, net10.0, net11.0 compiled in Release; no warnings |
| Runtime test TFMs | Locally net9.0, net10.0, net11.0 (net8 runtime not installed; build-only locally). GitHub Actions CI run [49604245160](https://github.com/sunmeat/synapse/actions/runs/49604245160) on commit a4dd026 passed tests on net8/net9/net10/net11 on Ubuntu, Windows and macOS. |
| Other OS | Local runs were Windows 11 x64 only. CI run 49604245160 above succeeded on ubuntu-latest, windows-latest and macos-latest. Optional benchmark/AOT/stress/live/publish workflows were not executed. |
| SDK packages | OpenAI 2.15.0 / Microsoft.Extensions.AI.OpenAI 11.1.0; Anthropic 13.21.0; Google.GenAI 2.5.0; Microsoft.Extensions.AI.Abstractions 11.1.0 |

## Provider and capability matrix

| Provider / adapter | Text | Stream | Structured output | Tools | Embeddings | Usage | Vision | Fixture status | Live status | AOT/trim |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| OpenAI official SDK adapter | Yes | Yes | Native schema (strict hint), JSON mode | Manual declarations & returned calls | Optional model, index-ordered | Nullable provider usage | Declared, not fixture-tested | Verified offline: chat/stream/tools/schema/embeddings/429 | Not tested live | Not verified |
| Anthropic official SDK adapter | Yes | Yes | PromptOnly explicit only; Native/JSON unsupported by package | Manual declarations & tool_use | Unsupported/not assumed | Nullable provider usage | Declared, not fixture-tested | Verified offline: chat/stream/tools/PromptOnly/401 | Not tested live | Not verified |
| Google GenAI SDK, Developer API | Yes | Yes | Native schema + JSON mode | Manual declarations/functionCall with local ID fallback | Optional model/batch | Nullable provider usage | Declared, not fixture-tested | Verified offline: chat/stream/tools/schema/embeddings/401 | Not tested live | Not verified |
| Ollama native HTTP | Yes | Yes NDJSON | Native `format` schema + JSON string mode | Manual declarations/native tool_calls | Optional model | prompt/eval counts only; total null | Declared, not fixture-tested | Verified offline: chat/NDJSON/tools/schema/embeddings/401/partial | Not tested live | Not verified |
| OpenAICompatible profile | Yes | Yes | Only if caller declares and server verifies | Only if caller declares | Only if configured/declared | Yes if server reports | Only if declared | Verified offline generic OpenAI-shape | Not tested live for a named server | Not verified |
| xAI profile | Yes | Yes | Profile declares native/JSON | Profile declares tools | Unsupported | Profile usage reported | Profile declares vision | Verified offline compatible fixture only | Not tested live | Not verified |

“Declared” is an adapter/profile capability, not proof for a specific model. Models vary. OpenAI Responses API, Anthropic embeddings, Vertex AI, Azure OpenAI, Bedrock, Mistral, DeepSeek, Groq, Together AI and Hugging Face adapters are not implemented in 1.0.0. XAI is a profile over OpenAICompatible, not a live-certified independent protocol implementation. Generic compatible servers (LM Studio, vLLM, LocalAI) are not individually certified.

## Synapse features

| Area | Status | Evidence |
| --- | --- | --- |
| Core API, immutability, aliases, registry, routing, LocalOnly | Verified | Core unit tests (65 total on net11) |
| Streaming typed updates and partial failure | Verified offline | Core/provider tests; no splicing |
| Structured output, schema validation, repair, budget | Verified offline | Core tests include native/strict/fallback/invalid/refusal/repair/cancel |
| Manual/Auto tools approval and bounds | Verified offline | Core/security tests |
| Embeddings OpenAI/Ollama/Google, cosine helper | Verified offline | Provider contract/core tests |
| USD budget atomicity/rollover/reconciliation | Verified offline | Core budget + concurrency tests |
| Exact cache tenant partition | Verified offline | Core/security tests; no cross-tenant |
| Prompt templates, sessions, isolated history | Verified offline | Core tests/examples |
| Compare, DI/keyed DI | Verified offline | Core/integration tests |
| Diagnostics | Implemented; tests pending/limited | ActivitySource/Meter code; not a full exporter integration suite |
| Local rate limiter, distributed budgets, consensus, semantic cache, RAG, MCP, rich multimodal, racing | Planned / not implemented | [roadmap](roadmap.md) |
| Native AOT core smoke | Verified win-x64 if recorded in release checklist |NativeAot example publish/run |
| Provider SDK AOT/trimming | Not tested | No claim |

The local unit counts above are evidence from local commands. GitHub Actions CI run [49604245160](https://github.com/sunmeat/synapse/actions/runs/49604245160) on commit a4dd026 passed format, Release build, all test projects/TFMs, QuickStart, README checks, pack and isolated package validation on Ubuntu, Windows and macOS. No credential/paid provider tests ran in that workflow. See [benchmarks](benchmarks.md) for performance and [release-checklist](release-checklist.md) for dates, skipped checks and remaining risks.
