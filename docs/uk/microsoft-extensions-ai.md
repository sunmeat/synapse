# Сумісність із Microsoft.Extensions.AI

Synapse використовує стабільні abstractions 11.1.0. `IChatClient`, `ChatMessage`, `ChatRole`, `ChatOptions`, `ChatResponse`, `ChatResponseUpdate`, `AIContent`, `FunctionCallContent`, `FunctionResultContent`, `UsageContent`, `IEmbeddingGenerator<string, Embedding<float>>`, `AIFunction` лишаються площиною даних. Synapse не визначає інший клас повідомлень.

- `SynapseClient` реалізує `IChatClient`. `GetResponseAsync` повертає `ChatResponse`; багаті метадані — з `GenerateAsync`/`SynapseResponse`.
- `AsChatClient(options)` повертає неволодіюче маршрутизоване подання; його dispose нічого не робить, звільняйте власний `SynapseClient`.
- `FromChatClient(existing, ownsClient)` створює псевдонім `default` з обережними chat+streaming і `Remote`. Для явних можливостей/локальності — `UseChatClient(descriptor, ...)`.
- `GetService(...)` подання повертає його самого або власний `SynapseClient`; provider-specific сервіси не вигадуються. Адаптери можуть відкривати SDK-об’єкти через власний `GetService`. Не покладайтеся на сирі HTTP-об’єкти.
- Ролі, Unicode, ID інструментів, аргументи/результати, finish, usage, response/model IDs й additional properties зберігаються, де адаптер їх надає. Відсутні ID (наприклад, Gemini functionCall) отримують локальні `synapse_call_...` для кореляції й позначку `AdditionalProperties["synapse.localCallIds"]`.

## Міграція для наявних споживачів IChatClient

Залиште наявний `IChatClient`; додайте Synapse лише для потрібної політики:

```csharp
var routed = Synapse.FromChatClient(existingClient, ownsClient: false);
var answer = await routed.AskAsync("Hello");
```

Або використайте `await ai.AsChatClient()` там, де очікується `IChatClient`. Політики задавайте в `SynapseRequestOptions`. Якщо вже є `FunctionInvokingChatClient`, не вмикайте одночасно Synapse `ToolExecutionMode.Auto`: два шари можуть виконати функції двічі. Synapse не прибирає й не дублює middleware автоматично. Це не drop-in сумісність із кожною функцією SDK; непідтримувані комбінації явно відхиляються.
