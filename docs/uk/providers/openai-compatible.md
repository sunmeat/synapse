# OpenAI-сумісні кінцеві точки

Модуль `Sunmeat.Synapse.OpenAICompatible` у єдиному пакеті `Sunmeat.Synapse` 1.0.0 підтримує явно перевірену підмножину Chat Completions через офіційний транспорт OpenAI SDK (повтори вимкнено). Це не гарантія для кожного OpenAI-сумісного сервера.

```csharp
using Sunmeat.Synapse.OpenAICompatible;
await using var ai = Synapse.Create()
    .UseOpenAICompatible("local", new Uri("http://localhost:1234/v1"), localModel,
        new OpenAICompatibleOptions
        {
            Capabilities = ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.UsageReporting
        }).Default("local").Build();
```

Кінцева точка — повна база API, наприклад `https://host.example/v1`; `/chat/completions` і `/embeddings` додає SDK. Хелпери відхиляють HTTP поза loopback, userinfo, query/fragment, дубльований `/v1/v1` та шлях із завершальною операцією. Шлюз — додатковий отримувач даних: його upstream і політика зберігання Synapse невідомі. Не вважайте його просто транспортом.

Типові можливості обережні: chat, streaming, usage reporting. Tools, JSON mode, нативна schema, vision, reasoning, system/developer roles й embeddings треба заявити явно після тестування сервера/моделі. Embeddings використовують ту саму базу й OpenAI `/embeddings`. Ключ прив’язаний лише до цієї точки; якщо його немає, офіційний SDK вимагає інертний нетаємний placeholder (`not-required`), і локальний сервер має ігнорувати заголовок. Для автентифікації краще явний ключ або власний транспорт. `Transport` і `Headers` взаємовиключні; додані заголовки застосовуються до окремого no-redirect HttpClient, створеного Synapse. HttpClient викликача не звільняється.

Фікстури: стандартна відповідь на `/v1`, відмова за обережними можливостями, placeholder auth, повторне використання xAI. Сумісність із LM Studio, vLLM, LocalAI чи іншими версіями не заявлена живою. Створіть власну контрактну фікстуру для сервера/моделі.
