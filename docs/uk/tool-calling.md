# Виклик інструментів

`SynapseRequestOptions.Tools` приймає `AIFunction`. Ручний режим (типово) надсилає лише оголошення й повертає `FunctionCallContent`; делегат не виконується. Provider-hosted tools відрізняються від локальних функцій і доступні лише через adapter.

```csharp
var tools = new[] { AIFunctionFactory.Create(GetOrderStatusAsync) };
var manual = await ai.GenerateAsync("Check order A-100", new SynapseRequestOptions
{
    Tools = tools,
    ToolExecution = ToolExecutionMode.Manual
});
```

Auto mode потребує непорожній allowlist (1–32 унікальних імен), `ApproveToolCall`, `MaxToolRounds` (1–8, типово 4), `MaxToolCalls` (1–32, типово 8), `MaxToolResultBytes` (64 KiB). Оголошення передаються як `AsDeclarationOnly()`; Synapse сам викликає allowlist-функцію. Перед раундом перевіряються всі виклики: унікальні ID в історії, дозволене ім’я, аргументи, JSON Schema, відсутність informational/exception. Усі схвалення раунду запитуються до побічних ефектів. Відмова, некоректні аргументи, виняток callback/функції, завеликий результат → `ToolFailed` без наступних викликів. Виконання послідовне; паралельне локальне вимкнено. Кожен схвалений виклик — один раз. Auto вимикає fallback/retry; кожен раунд проходить бюджет/конкурентність. Гарантії durable exactly-once немає: збій після побічного ефекту не повторюється, застосунок звіряє стан.

Якщо використовується `FunctionInvokingChatClient`, не вмикайте Synapse Auto: обидва шари можуть виконати tools. Ніколи не відкривайте shell/filesystem/SQL/HTTP tools типово. Усе від моделі — недовірене. Синтетичні ID призначаються лише за відсутності; наявні зберігаються.
