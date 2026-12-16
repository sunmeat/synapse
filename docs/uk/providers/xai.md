# xAI

Модуль `Sunmeat.Synapse.XAI` у єдиному пакеті `Sunmeat.Synapse` 1.0.0 — профіль над `Sunmeat.Synapse.OpenAICompatible`, що використовує задокументовану OpenAI-сумісну кінцеву точку xAI `https://api.x.ai/v1`. Він не копіює OpenAI SDK і не заявляє xAI-специфічні функції поза сумісною підмножиною.

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.XAI;
await using var ai = Synapse.Create()
    .UseXAI("grok", xaiKey, xaiModel, new XAIOptions { Price = rates })
    .Default("grok").Build();
```

`XAIOptions` приймає необов’язковий `Endpoint` (явна довіра; HTTPS, крім loopback), `Transport` викликача, `Headers` для окремого транспорту, ціну, ліміти й можливості. Типова кінцева точка remote. Типові можливості профілю: chat, streaming, tools, JSON mode, нативна JSON Schema, vision, reasoning, system role, usage reporting. Embeddings не надаються. Це опис профілю, а не сертифікація кожної моделі Grok.

Перевірка: офлайн-тест використовує локальну сумісну фікстуру й перевіряє повторне використання транспорту. Живих запитів xAI не було. Доступ акаунта, strictness structured output, tools, reasoning, ціни, ліміти й умови даних слід перевірити за актуальною документацією xAI. Ключ прив’язуйте лише до налаштованої xAI-кінцевої точки.
