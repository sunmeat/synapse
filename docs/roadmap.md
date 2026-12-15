# Roadmap and scope boundaries

1.0.0 is a working core + explicit provider modules, not a claim that every AI feature is present. Items below are **not implemented** unless a page says otherwise. No empty NuGet packages are reserved for roadmap concepts.

## Later, in priority order

1. Live verification runbook for operator-authorized, per-provider, capped live smoke tests; record exact model/SDK/date/cost. This is a release gate before calling adapters live-verified, not an automatic paid workflow.
2. Provider adapters only after real verification: Azure OpenAI/Foundry (deployment+credential/identity distinction), Amazon Bedrock (SigV4), Mistral, DeepSeek, Groq, Together AI, Hugging Face, Vertex AI. No fictional wrappers that only change a URL.
3. Local rate limiting and fair queueing with bounded admission, token/request windows, per-tenant/user policy and fake-time tests. Distributed coordination remains separate.
4. Optional persistent/multi-process budget and usage ledger with explicit transaction contract; current USD ledger is in-memory only.
5. Additional structured-output schema keywords/provider-specific schemas where verified; source-generated tool metadata/AOT coverage for provider adapters.
6. Opt-in bounded model racing and user-defined consensus/evaluator with disagreement/abstention, explicit budget/privacy and no tools by default; probabilistic judging is not factual truth.
7. Optional caching single-flight/dedup, explicit cacheability/byte budgets, semantic cache only after privacy review; provider prompt caching mapping where safe.
8. Rich multimodal modules (audio/image/video), realtime sessions, hosted/MCP tools, retrieval/RAG with provenance and vector-store adapters. These require separate licenses/security/size limits and should not be claimed as 1.0.0.
9. Durable orchestration/agent workflows, gateway/UI, remote prompt registry/plugins. Synapse remains a library, not a hosted proxy or agent framework.

Completed for 1.0.0: core immutable builder, Microsoft AI interop, offline scripted client, OpenAI/Anthropic/Google/Ollama/OpenAICompatible/xAI profile adapters, typed structured output, manual/auto tools, templates, sessions, deterministic routing, privacy, bounded fallback/retry, usage/pricing/budget, cache, comparison, DI, diagnostics, testing kit, bilingual docs, examples, benchmarks/fixtures, local packages/CI. Three-OS GitHub Actions CI (run 49604245160) passed; release remains blocked until authorized live tests, addressing the documented coverage/hardening gaps and separate publication authorization (see [release checklist](release-checklist.md)).
