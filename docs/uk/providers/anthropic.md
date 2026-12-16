# Anthropic

Модуль `Sunmeat.Synapse.Anthropic` у єдиному пакеті `Sunmeat.Synapse` 1.0.0 використовує офіційний `Anthropic` SDK 13.21.0 і його адаптер Microsoft.Extensions.AI над Messages API. `MaxRetries` SDK явно нульовий, адаптер володіє SDK-клієнтом.

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Anthropic;
await using var ai = Synapse.Create()
    .UseAnthropic("claude", anthropicKey, claudeModel, new AnthropicOptions { Price = rates })
    .Default("claude").Build();
```

`AnthropicOptions`: `Price`, `Endpoint` (необов’язкова довірена база), `Transport` (HttpClient викликача), `DefaultMaxOutputTokens`, можливості й ліміти. Системні повідомлення адаптер передає в system-поле/блоки Anthropic, а не непомітно в user-текст. Інструменти — `tool_use`/`tool_result`. Usage береться з подій. Офіційні помилки перетворюються на очищені категорії `SynapseException`.

Типові можливості: chat, streaming, tools, parallel tools, vision, reasoning, system role, usage reporting. `JsonMode`, `NativeJsonSchema` й embeddings **не** заявляються. Structured output потребує явного `PromptOnly` (додає інструкцію схеми як system-повідомлення й перевіряє локально); суворий NativeSchema відхиляється до мережі. Розширювати можливості можна лише явною декларацією після незалежної перевірки.

Офлайн-фікстури перевіряють текст/system/Unicode/usage, SSE-дельти й usage, tools і tool_use, PromptOnly structured та очищену 401. Вони не доводять усі можливості моделей Anthropic, prompt caching, adaptive thinking чи redacted reasoning. Живих запитів не було; ID моделей акаунта не зашиті.
