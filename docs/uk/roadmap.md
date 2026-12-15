# Дорожня карта й межі обсягу

1.0.0 — робочий core + явні модулі постачальників, а не заява про всі AI-функції. Нижче **не реалізовано**, якщо сторінка не каже інше. Порожні NuGet-пакети для концепцій не резервуються.

## Пізніше, за пріоритетом

1. Live verification runbook для авторизованих оператором, per-provider, обмежених smoke-тестів; фіксувати модель/SDK/дату/вартість. Це gate перед називанням адаптерів live-verified, не автоматичний платний workflow.
2. Адаптери лише після реальної перевірки: Azure OpenAI/Foundry (deployment+credential/identity), Amazon Bedrock (SigV4), Mistral, DeepSeek, Groq, Together AI, Hugging Face, Vertex AI. Без фіктивних обгорток лише зі зміненим URL.
3. Локальні rate limiter/fair queueing із bounded admission, token/request windows, per-tenant/user політикою, fake-time тестами. Розподілена координація окремо.
4. Опційний persistent/multi-process бюджет і usage ledger із явним transaction contract; поточний USD ledger лише in-memory.
5. Додаткові keywords structured-output/provider-схеми після перевірки; source-generated tool metadata/AOT для адаптерів.
6. Opt-in обмежений model racing і user-defined consensus/evaluator із disagreement/abstention, явним budget/privacy, без tools типово; ймовірнісне суддівство — не факт.
7. Опційні single-flight/dedup, явна cacheability/byte budgets, semantic cache лише після privacy review; provider prompt caching, де безпечно.
8. Rich multimodal (audio/image/video), realtime, hosted/MCP tools, retrieval/RAG із provenance/vector-store адаптерами. Потрібні окремі ліцензії/безпека/ліміти; не заявляйте як 1.0.0.
9. Durable orchestration/agent workflows, gateway/UI, remote prompt registry/plugins. Synapse лишається бібліотекою, не hosted proxy/agent framework.

Завершено для 1.0.0: core immutable builder, Microsoft AI interop, offline scripted client, OpenAI/Anthropic/Google/Ollama/OpenAICompatible/xAI профіль, typed structured, manual/auto tools, templates, sessions, routing, privacy, bounded fallback/retry, usage/pricing/budget, cache, comparison, DI, diagnostics, testing kit, двомовні docs, examples, benchmarks/фікстури, local packages/CI. Три-ОС GitHub Actions CI (run 49604245160) пройшов; реліз заблоковано до авторизованих live-тестів, усунення задокументованих прогалин покриття/hardening і окремого дозволу на публікацію (див. [чекліст релізу](release-checklist.md)).
