# Сумісність і матриця доказів

Дата знімка: **2026-12-15**. «Перевірено» — офлайн детерміновані тести цього знімка, якщо не вказано живе. Акаунти, credentials, модельний сервер чи платний inference не використовувалися. Статуси: Verified (offline), Limited, Experimental, Not tested, Unsupported, Planned. Транспортна фікстура не доводить доступ акаунта, entitlement чи продакшн-поведінку.

## Середовище SDK / runtime

| Пункт | Спостережено |
| --- | --- |
| .NET SDK | 11.0.101 stable |
| Встановлені runtimes | .NET 9.0.11, 10.0.16, 11.0.1; .NET 8 runtime локально відсутній |
| ОС | Windows 11 x64 |
| TFM бібліотек | net8.0, net9.0, net10.0, net11.0 компілюються Release без попереджень |
| Runtime тести | net9.0, net10.0, net11.0 (net8 — локально лише build; CI налаштовано встановлювати 8) |
| Інші ОС | Linux/macOS — у CI; локально не запускалися |
| SDK-пакети | OpenAI 2.15.0 / Microsoft.Extensions.AI.OpenAI 11.1.0; Anthropic 13.21.0; Google.GenAI 2.5.0; Microsoft.Extensions.AI.Abstractions 11.1.0 |

## Матриця постачальників

| Постачальник/адаптер | Текст | Stream | Structured | Tools | Embeddings | Usage | Vision | Фікстури | Живі | AOT/trim |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| OpenAI official SDK | Так | Так | Native schema (strict hint), JSON mode | Manual calls | Optional model, index order | Nullable provider usage | Заявлено, не тестовано | Verified: chat/stream/tools/schema/embeddings/429 | Not tested live | Not verified |
| Anthropic official SDK | Так | Так | Лише PromptOnly; Native/JSON не підтримує пакет | Manual declarations/tool_use | Не підтримується | Nullable usage | Заявлено, не тестовано | Verified: chat/stream/tools/PromptOnly/401 | Not tested live | Not verified |
| Google GenAI SDK, Developer API | Так | Так | Native schema + JSON | Manual declarations/functionCall, local ID fallback | Optional model/batch | Nullable usage | Заявлено, не тестовано | Verified: chat/stream/tools/schema/embeddings/401 | Not tested live | Not verified |
| Ollama native HTTP | Так | Так NDJSON | Native `format` + JSON mode | Manual/native tool_calls | Optional model | prompt/eval; total null | Заявлено, не тестовано | Verified: chat/NDJSON/tools/schema/embeddings/401/partial | Not tested live | Not verified |
| OpenAICompatible | Так | Так | Лише якщо оголошено й перевірено | Лише якщо оголошено | Лише якщо налаштовано | Якщо сервер звітує | Лише якщо оголошено | Verified generic OpenAI-shape | Not tested live for named server | Not verified |
| xAI profile | Так | Так | Профіль native/JSON | Профіль tools | Не підтримується | Профіль usage | Профіль vision | Verified лише compatible fixture | Not tested live | Not verified |

«Заявлено» — можливість адаптера/профілю, не доказ для конкретної моделі. OpenAI Responses API, Anthropic embeddings, Vertex AI, Azure OpenAI, Bedrock, Mistral, DeepSeek, Groq, Together AI, Hugging Face не реалізовані в 1.0.0. XAI — профіль над OpenAICompatible, не live-certified протокол. LM Studio/vLLM/LocalAI окремо не сертифіковані.

## Функції Synapse

| Область | Статус | Доказ |
| --- | --- | --- |
| Core API, незмінність, aliases, registry, routing, LocalOnly | Verified | Core unit tests (65 на net11) |
| Typed stream/partial failure | Verified offline | Core/provider; без splicing |
| Structured output/schema/repair/budget | Verified offline | Core tests |
| Manual/Auto tools approval/bounds | Verified offline | Core/security |
| Embeddings OpenAI/Ollama/Google, cosine | Verified offline | Provider/core |
| USD budget atomicity/rollover/reconciliation | Verified offline | Core budget/concurrency |
| Exact cache tenant partition | Verified offline | Core/security |
| Prompt templates/sessions | Verified offline | Core/examples |
| Compare/DI/keyed DI | Verified offline | Core/integration |
| Diagnostics | Реалізовано; тести обмежені | ActivitySource/Meter; не повний exporter integration suite |
| Local rate limiter, distributed budgets, consensus, semantic cache, RAG, MCP, rich multimodal, racing | Planned / not implemented | [roadmap](roadmap.md) |
| Native AOT core smoke | Verified win-x64, якщо в чеклісті | NativeAot example |
| Provider SDK AOT/trim | Not tested | Без заяв |

Кількості unit-тестів — локальні докази, не заява про успіх CI. Конфігурація CI надана, але результат workflow тут не заявляється. Див. [бенчмарки](benchmarks.md) і [чекліст релізу](release-checklist.md).
