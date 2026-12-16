# Ollama (native API)

Module `Sunmeat.Synapse.Ollama` inside the unified `Sunmeat.Synapse` 1.0.0 package uses direct HTTP to native Ollama endpoints: `POST /api/chat`, `POST /api/embed`, and NDJSON streaming. It does not use a provider SDK. Install `Sunmeat.Synapse` and use an already running server with an already installed model. Synapse never starts Ollama, downloads weights or pulls models.

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Ollama;
await using var ai = Synapse.Create()
    .UseOllama("local", new Uri("http://localhost:11434"), localModel,
        new OllamaOptions { EmbeddingModel = embedModel })
    .Default("local").Build();
```

Default capabilities: chat, streaming, tools, JSON mode, native JSON Schema (`format`), image data input, system role, usage reporting; embeddings when configured. Supported wire mapping includes system/user/assistant/tool text, assistant `tool_calls`, function-result messages with `tool_name` resolution, image base64 from user `DataContent`, options (`temperature`, `num_predict`, top-p/top-k, seed, stop, penalties), tool declarations, JSON schema/JSON format and NDJSON events. Unsupported roles/content fail explicitly. Thinking text maps to `TextReasoningContent` when returned; no hidden chain-of-thought is requested.

Size limits: 8 MiB non-streaming response, 16 MiB stream, 10 MiB image input per part, one tool result per message (1 MiB adapter limit). HTTP response bodies are never echoed in errors. Redirects are disabled for the internally created HttpClient; a caller-supplied HttpClient owns redirect policy. Local classification is only for loopback endpoints; remote/cloud Ollama is `Remote`.

Offline fixtures verify text, NDJSON, tools, native structured format, embeddings, 401 sanitization and premature-stream `PartialStream`. No live local model was run. Memory/VRAM needs are model- and machine-dependent and not estimated by Synapse.
