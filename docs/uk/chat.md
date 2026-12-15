# Чат і відповіді

`GenerateAsync` приймає `IEnumerable<ChatMessage>` або prompt, необов’язкові `SynapseRequestOptions`, Microsoft `ChatOptions` і `CancellationToken`. Повідомлення клонуються на кожну спробу; options викликача не змінюються. Порожній prompt, відсутність повідомлень, порожній вміст повідомлення, не-скінченна temperature, недодатний `MaxOutputTokens`, завеликий вхід і некоректні timeout/retry перевіряються до мережі.

```csharp
var result = await ai.GenerateAsync([
    new ChatMessage(ChatRole.System, "You are a concise C# tutor."),
    new ChatMessage(ChatRole.User, "Explain interfaces.")
], new SynapseRequestOptions { Model = "primary" }, new ChatOptions { Temperature = 0.2f, MaxOutputTokens = 300 });
```

Підтримувані ролі/вміст вбудованих адаптерів залежать від постачальника й описані на його сторінці; відмінності не згладжуються. Developer role приймається лише за підтримки. Не-текстовий Microsoft-вміст передається адаптеру, лише коли шлях його підтримує; інакше — явна помилка. Synapse не склеює повідомлення недовіреними роздільниками. Перевірка контексту використовує дескриптор і консервативну оцінку; невідоме вікно не probe-иться. Тихих скорочень немає.

Поля `SynapseResponse`: `RequestId` (локальний), `Alias`, `Model`, `Response`, `Status` (`Success`, `Refused`, `Incomplete`, `Blocked`, `Failed`, `Cancelled`), `Attempts`, nullable `Usage`, `Cost`, `Latency`, `Warnings`, `CacheHit`, `StructuredMode`, Microsoft `AdditionalProperties`. `ProviderRequestId` — з ID відповіді адаптера, коли доступний. `AskAsync` повертає текст лише для `Success`; для відмови, блокування, неповної чи помилкової відповіді кидає типізовану помилку. Багатий результат лишається доступним із `GenerateAsync`. Семантична відмова/фільтр не повторюються.
