# Google Gemini Developer API

Модуль `Sunmeat.Synapse.Google` у єдиному пакеті `Sunmeat.Synapse` 1.0.0 використовує офіційний `Google.GenAI` 2.5.0 з явними `vertexAI: false`, `enterprise: false`. Це лише Gemini Developer API. Vertex AI має іншу автентифікацію, кінцеві точки, регіони, проєкти й умови; цей пакет його не налаштовує. `UseGemini` приймає голий ID моделі без `models/` чи `:generateContent`.

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Google;
await using var ai = Synapse.Create()
    .UseGemini("gemini", geminiKey, geminiModel, new GoogleGenAIOptions
    {
        Price = rates,
        EmbeddingModel = embedModel,
        EmbeddingDimensions = 768
    }).Default("gemini").Build();
```

`GoogleGenAIOptions`: ключ через аргумент методу, необов’язковий довірений `Endpoint`, `Transport` через `HttpClientFactory` SDK, embedding-модель/розмірність/ціни, можливості й ліміти. Повтори SDK: `Attempts = 1`. Власні кінцеві точки — HTTPS, крім loopback. Ключ не потрапляє в дескриптори.

Типові можливості: chat, streaming, tools, parallel tools, JSON mode, нативна JSON Schema, vision, reasoning, system role, usage reporting. Embeddings додаються при налаштуванні. Офлайн-фікстури перевіряють systemInstruction і contents, usage/finish, SSE, оголошення функцій і functionCall із локальними ID, якщо Gemini не дав ID, generationConfig MIME/schema, embeddings і 401. Vision, grounding, Google Search, code execution, Live API та інші функції конкретних моделей не заявляються. Схема може передаватися як `parameters` або `parametersJsonSchema` залежно від адаптера; фікстура приймає те, що формує офіційний адаптер.
