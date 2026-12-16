# Ollama (нативний API)

Модуль `Sunmeat.Synapse.Ollama` у єдиному пакеті `Sunmeat.Synapse` 1.0.0 використовує прямий HTTP до нативних endpoint: `POST /api/chat`, `POST /api/embed`, NDJSON streaming. Він не використовує SDK постачальника. Установіть `Sunmeat.Synapse` і використовуйте вже запущений сервер із уже встановленою моделлю. Synapse ніколи не запускає Ollama, не завантажує ваги й не pull-ить моделі.

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Ollama;
await using var ai = Synapse.Create()
    .UseOllama("local", new Uri("http://localhost:11434"), localModel,
        new OllamaOptions { EmbeddingModel = embedModel })
    .Default("local").Build();
```

Типові можливості: chat, streaming, tools, JSON mode, нативна JSON Schema (`format`), вхід зображень, system role, usage reporting; embeddings при налаштуванні. Підтримка включає system/user/assistant/tool, assistant `tool_calls`, tool-результати з `tool_name`, base64-зображення з `DataContent`, options, tool declarations, schema/JSON format і NDJSON. Непідтримувані ролі/вміст явно відхиляються. `thinking` перетворюється на `TextReasoningContent`, коли повернене; прихований chain-of-thought не запитується.

Ліміти: 8 MiB non-streaming, 16 MiB stream, 10 MiB зображення, один tool-результат на повідомлення (1 MiB адаптера). Тіла HTTP-помилок не повторюються в повідомленнях. Власний HttpClient вимикає redirects; наданий клієнтом — керує політикою сам. `Local` лише для loopback; remote/cloud Ollama — `Remote`.

Офлайн-фікстури перевіряють текст, NDJSON, tools, structured format, embeddings, 401 і `PartialStream`. Жива локальна модель не запускалась. Потреби пам’яті/VRAM залежать від моделі й машини.
