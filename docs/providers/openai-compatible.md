# OpenAI-compatible endpoints

Module `Sunmeat.Synapse.OpenAICompatible` inside the unified `Sunmeat.Synapse` 1.0.0 package supports an explicitly verified subset of Chat Completions servers using the official OpenAI SDK transport (with retries disabled). It is not a guarantee that every OpenAI-compatible server works.

```csharp
using Sunmeat.Synapse.OpenAICompatible;
await using var ai = Synapse.Create()
    .UseOpenAICompatible("local", new Uri("http://localhost:1234/v1"), localModel,
        new OpenAICompatibleOptions
        {
            Capabilities = ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.UsageReporting
        }).Default("local").Build();
```

The endpoint must be the complete API base, for example `https://host.example/v1`; `/chat/completions` and `/embeddings` are appended by the SDK. Helpers reject plain HTTP outside loopback, userinfo, query/fragment, duplicated `/v1/v1`, and endpoints already ending in an operation suffix. A gateway is an additional data recipient: its upstream provider and retention policy are not known to Synapse. Do not treat it as a simple transport.

Capabilities default conservatively to chat, streaming and usage reporting. Tools, JSON mode, native schema, vision, reasoning, system/developer roles and embedding-model support must be declared explicitly after testing the actual server and model version. Embeddings use the same endpoint base and OpenAI `/embeddings` schema. Optional API key is bound only to that endpoint; if omitted, the official SDK requires an inert non-secret credential placeholder (`not-required`) and local servers must ignore that header. Prefer an explicit API key or caller-owned transport with headers when auth is needed. `Transport` and `Headers` are mutually exclusive; custom headers are applied to a dedicated no-redirect HttpClient only when Synapse creates it. Caller-owned HttpClient is not disposed and owns redirect/cookie/TLS settings.

Offline fixture coverage: standard chat response at a custom `/v1` path, conservative capability rejection, optional auth placeholder, xAI shared-profile reuse. Compatibility with LM Studio, vLLM, LocalAI or other servers across versions is not claimed as live-verified. Create a dedicated contract fixture for your server/model before production.
