# Competitive analysis

Research date: **2026-12-15**. Versions were checked through NuGet registration/catalog metadata and the primary project documentation. This is a design comparison, not a benchmark of model quality. Prices and provider availability change and were not treated as permanent facts.

## Primary sources inspected

- [Microsoft.Extensions.AI documentation](https://learn.microsoft.com/en-us/dotnet/ai/microsoft-extensions-ai), [IChatClient](https://learn.microsoft.com/en-us/dotnet/ai/ichatclient), and [IEmbeddingGenerator](https://learn.microsoft.com/en-us/dotnet/ai/iembeddinggenerator).
- [Microsoft.Extensions.AI source](https://github.com/dotnet/extensions), [Microsoft Agent Framework](https://learn.microsoft.com/en-us/agent-framework/), and [Semantic Kernel](https://github.com/microsoft/semantic-kernel).
- [OpenAI official .NET SDK](https://github.com/openai/openai-dotnet), [OpenAI API docs](https://developers.openai.com/api/docs), [Anthropic docs](https://platform.claude.com/docs/), [Gemini docs](https://ai.google.dev/gemini-api/docs), [xAI docs](https://docs.x.ai/), and [Ollama API docs](https://docs.ollama.com/api).
- [LLMConnect](https://github.com/bargross/llm-connect), [LangChain.NET](https://github.com/tryAGI/LangChain), [LLamaSharp](https://github.com/SciSharp/LLamaSharp), [LiteLLM](https://github.com/BerriAI/litellm), and OpenRouter's gateway documentation. Gateway/pricing concepts were compared, not copied.

## Versions and licenses seen

| Component | Version | License / note |
| --- | --- | --- |
| Microsoft.Extensions.AI.Abstractions / Microsoft.Extensions.AI.OpenAI | 11.1.0 | MIT; official abstractions and OpenAI adapter |
| OpenAI .NET SDK | 2.15.0 | MIT; official SDK |
| Anthropic .NET SDK | 13.21.0 | Apache-2.0; official SDK with Microsoft.Extensions.AI adapter |
| Google.GenAI | 2.5.0 | Apache-2.0; official Gemini Developer API SDK with Microsoft.Extensions.AI adapters |
| .NET SDK used | 11.0.101 | stable SDK; runtimes 9/10/11 installed in review environment |

Transitive packages and their licenses are listed in [THIRD-PARTY-NOTICES.md](https://github.com/sunmeat/synapse/blob/main/THIRD-PARTY-NOTICES.md). Provider licenses do not change the library's MIT license. No third-party source was copied into Synapse.

## What Microsoft.Extensions.AI already provides

`IChatClient` and `IEmbeddingGenerator` provide portable chat/embedding contracts, rich `AIContent` types, function declarations, usage, streaming updates, middleware such as `DelegatingChatClient`, and official adapters for several providers. That is substantial: Synapse builds on it instead of inventing another message model. A plain single-provider text call is already well served by an `IChatClient`/SDK adapter and does not need an orchestration library.

## Comparative gaps addressed by Synapse 1.0.0

| Need | Ecosystem baseline | Synapse addition |
| --- | --- | --- |
| Explicit aliases, capabilities and endpoint locality | Adapter/setup code is provider-specific | `ModelDescriptor` snapshot with capability states, limits and data-policy classification |
| Deterministic routing with explanation | Usually application code or gateway configuration | `Routing(...)` + `Router.Explain` with rejection reasons and no inference |
| Local-only fail-closed boundary | Provider selection is usually application policy | `DataPolicy.LocalOnly` applied before cache/budget/fallback |
| Cost-aware admission | Some frameworks offer callbacks or gateways offer budgets | Process-local atomic USD reservation with reconciliations, known limits and strict unknown handling |
| Typed structured output with local validation | Provider-specific or framework-specific | One typed API, explicit enforcement mode/fallback warning, schema path errors and budgeted repair |
| Safe local tool opt-in | Agent frameworks offer broad loops/tools | Small allowlisted loop with approval callback and explicit limits |
| Offline deterministic tests | SDK fakes vary | `ScriptedChatClient`, scripted embeddings, offline provider HTTP contract fixtures |
| Optional DI, no gateway | Varies | Core has no DI dependency; DI helper is a separate module inside the same package |

Agent Framework and Semantic Kernel offer much broader agent/planning/memory features. Synapse deliberately does not compete with them as an agent runtime. LLMConnect, LiteLLM, OpenRouter and similar gateways/routers offer central routing/proxying and provider catalogs; Synapse keeps routing local in-process and requires no extra data recipient or account. LLamaSharp is focused on local llama.cpp bindings and is not a cloud routing/budget layer. Local LLM runners and gateways remain complementary.

## Consequences and limits

Synapse does not claim better model quality, lower latency or cheaper inference by itself. It does not replace provider SDK coverage for every feature. Capabilities describe a verified adapter subset, not all models. Gateway-hosted features such as central billing, multi-node budgets, semantic caching, automatic provider discovery and agent workflows are intentionally outside 1.0.0. See [roadmap](roadmap.md) for future work and [compatibility](compatibility.md) for evidence.
