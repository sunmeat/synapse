# OpenAI

Модуль `Sunmeat.Synapse.OpenAI` у єдиному пакеті `Sunmeat.Synapse` 1.0.0 використовує офіційний `OpenAI` 2.15.0 і `Microsoft.Extensions.AI.OpenAI` 11.1.0, формат Chat Completions. Внутрішні повтори SDK явно вимкнені `ClientRetryPolicy(0)`; повторами керує Synapse. `RetryPolicy = null` означав би типову політику SDK, тому встановлено явний нуль.

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.OpenAI;
await using var ai = Synapse.Create()
    .UseOpenAI("primary", openAiKey, openAiModel, new OpenAIOptions
    {
        Price = new TokenPrice(input: 1m, output: 2m),
        MaxOutputTokens = 4096
    })
    .Default("primary").Build();
```

`OpenAIOptions` приймає `Endpoint` (HTTPS або loopback HTTP, без userinfo/query/fragment), `Transport` (`HttpClient`, володіє викликач), `OrganizationId`, `ProjectId`, `EmbeddingModel`, `EmbeddingPrice`, прапорці можливостей і ліміти. Власна кінцева точка — явна довіра; ніколи не беріть її з недовіреного входу. Типова — офіційний OpenAI API, класифікується remote. API-ключ передається лише створеному SDK-клієнту й не зберігається в дескрипторах.

Офлайн-фікстури перевіряють текст, роли system+user, Unicode, usage, власний шлях `/v1`, SSE з usage, ручні tools і `tool_calls`, нативну `json_schema` зі strict hint, порядок embeddings за `index`, очищену помилку 429. Vision, reasoning-параметри, Responses API, realtime/audio/images, fine-tuning і hosted tools не заявлені. Підписка ChatGPT не є API-кредитами.

Адаптер embeddings сортує елементи за `index` і відхиляє дублікати/пропуски. Нативний structured output додає задокументований `strict` hint; примусовість усе ще залежить від моделі/API.
