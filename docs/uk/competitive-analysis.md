# Конкурентний аналіз

Дата дослідження: **2026-12-15**. Версії перевірено через метадані NuGet registration/catalog і первинну документацію проєктів. Це порівняння дизайну, а не бенчмарк якості моделей. Ціни й доступність постачальників змінюються й не вважалися сталими фактами.

## Переглянуті первинні джерела

- [Документація Microsoft.Extensions.AI](https://learn.microsoft.com/en-us/dotnet/ai/microsoft-extensions-ai), [IChatClient](https://learn.microsoft.com/en-us/dotnet/ai/ichatclient) та [IEmbeddingGenerator](https://learn.microsoft.com/en-us/dotnet/ai/iembeddinggenerator).
- [Microsoft.Extensions.AI source](https://github.com/dotnet/extensions), [Microsoft Agent Framework](https://learn.microsoft.com/en-us/agent-framework/) і [Semantic Kernel](https://github.com/microsoft/semantic-kernel).
- [Офіційний OpenAI .NET SDK](https://github.com/openai/openai-dotnet), [OpenAI API](https://developers.openai.com/api/docs), [Anthropic](https://platform.claude.com/docs/), [Gemini](https://ai.google.dev/gemini-api/docs), [xAI](https://docs.x.ai/), [Ollama](https://docs.ollama.com/api).
- [LLMConnect](https://github.com/bargross/llm-connect), [LangChain.NET](https://github.com/tryAGI/LangChain), [LLamaSharp](https://github.com/SciSharp/LLamaSharp), [LiteLLM](https://github.com/BerriAI/litellm) та документація OpenRouter. Концепції шлюзів/ціноутворення порівнювалися, але не копіювалися.

## Версії й ліцензії

| Компонент | Версія | Ліцензія / примітка |
| --- | --- | --- |
| Microsoft.Extensions.AI.Abstractions / .OpenAI | 11.1.0 | MIT; офіційні abstractions і OpenAI адаптер |
| OpenAI .NET SDK | 2.15.0 | MIT; офіційний SDK |
| Anthropic .NET SDK | 13.21.0 | Apache-2.0; офіційний SDK з адаптером Microsoft.Extensions.AI |
| Google.GenAI | 2.5.0 | Apache-2.0; офіційний SDK Gemini Developer API |
| .NET SDK | 11.0.101 | стабільний SDK; runtime 9/10/11 у середовищі рев’ю |

Транзитивні пакети й ліцензії перелічено в [THIRD-PARTY-NOTICES.md](https://github.com/sunmeat/synapse/blob/main/THIRD-PARTY-NOTICES.md). Ліцензії постачальників не змінюють MIT-ліцензію бібліотеки. Жоден сторонній код не копіювався.

## Що вже дає Microsoft.Extensions.AI

`IChatClient` та `IEmbeddingGenerator` дають переносні контракти чату/embeddings, багатий `AIContent`, оголошення функцій, usage, потокові оновлення, middleware `DelegatingChatClient` і офіційні адаптери. Це значна база: Synapse будується на ній, а не вигадує ще одну модель повідомлень. Простий одно-провайдерний текстовий виклик уже добре обслуговується `IChatClient`/SDK-адаптером без бібліотеки оркестрації.

## Порівняльні прогалини, які закриває Synapse 1.0.0

| Потреба | Базова екосистема | Додане Synapse |
| --- | --- | --- |
| Явні псевдоніми, можливості, локальність | Налаштування залежить від адаптера | Незмінний `ModelDescriptor` зі станами можливостей, лімітами й класифікацією |
| Детермінована маршрутизація з поясненням | Зазвичай код застосунку або конфіг шлюзу | `Routing(...)` + `Router.Explain` з причинами відхилення, без inference |
| Local-only закрита межа | Вибір постачальника зазвичай у коді застосунку | `DataPolicy.LocalOnly` до кешу/бюджету/fallback |
| Допуск із контролем вартості | Деякі frameworks/gateways мають callbacks/бюджети | Процес-локальна атомарна USD-резервація зі звіркою й суворим unknown |
| Типізований structured output із локальною перевіркою | Залежить від провайдера/фреймворку | Один API, явний режим, warning при зниженні, шлях помилки схеми, repair у бюджеті |
| Безпечний opt-in tool loop | Agent frameworks мають ширші цикли | Малий allowlist-цикл з approval callback і лімітами |
| Офлайн-тести | SDK fakes різняться | `ScriptedChatClient`, scripted embeddings, офлайн HTTP-фікстури |
| Необов’язковий DI, без шлюзу | Варіюється | Core без DI; DI-хелпер — окремий модуль у тому самому пакеті |

Agent Framework і Semantic Kernel мають значно ширші agent/planning/memory можливості; Synapse свідомо не конкурує як agent runtime. LLMConnect, LiteLLM, OpenRouter та подібні шлюзи дають центральне проксі/маршрутизацію; Synapse маршрутизує локально в процесі й не вимагає додаткового отримувача даних. LLamaSharp фокусується на локальних llama.cpp-біндингах, а не на хмарному routing/budget. Вони залишаються комплементарними.

## Наслідки й межі

Synapse не заявляє кращу якість моделей, нижчу затримку чи дешевший inference сам собою. Він не замінює покриття SDK для всіх функцій. Можливості описують перевірену підмножину адаптера, не всі моделі. Центральний білінг, багатовузлові бюджети, семантичний кеш, автоматичне discovery і agent workflows — поза 1.0.0. Див. [дорожню карту](roadmap.md) і [сумісність](compatibility.md).
