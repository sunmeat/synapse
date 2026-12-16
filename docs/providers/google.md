# Google Gemini Developer API

Module `Sunmeat.Synapse.Google` inside the unified `Sunmeat.Synapse` 1.0.0 package uses official `Google.GenAI` 2.5.0 with explicit `vertexAI: false`, `enterprise: false`. This is the Gemini Developer API only. Vertex AI differs in authentication, endpoints, regions, projects and terms; it is not configured by this package. `UseGemini` takes a bare model ID (without `models/` or `:generateContent`).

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

`GoogleGenAIOptions`: API key via method argument, optional trusted `Endpoint`, caller-owned `Transport` via SDK `HttpClientFactory`, embedding model/dimensions/prices, capabilities and limits. SDK retries are set to `Attempts = 1`. Custom endpoints require HTTPS except loopback. API key exposure in logs is prevented by not placing it into descriptors; the SDK uses `x-goog-api-key` or its standard transport.

Default capabilities: chat, streaming, tools, parallel tools, JSON mode, native JSON Schema, vision, reasoning, system role, usage reporting. Embeddings are added when configured. Offline fixtures verify system instruction and contents, usage/finish mapping, SSE streaming, function declarations and functionCall parsing with local synthetic call IDs when Gemini omits an ID, generationConfig response MIME/schema, embeddings batch shape and sanitized 401. Vision, grounding, Google Search, code execution, Live API and other model-specific features are not claimed. Some Google schemas can be translated to `parameters` or `parametersJsonSchema`; the fixture accepts whichever the official adapter emits.
