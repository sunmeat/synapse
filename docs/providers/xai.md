# xAI

Module `Sunmeat.Synapse.XAI` inside the unified `Sunmeat.Synapse` 1.0.0 package is a profile over `Sunmeat.Synapse.OpenAICompatible`, using the documented OpenAI-compatible xAI endpoint `https://api.x.ai/v1`. It does not copy the OpenAI SDK and does not claim xAI-specific API features beyond the compatible subset.

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.XAI;
await using var ai = Synapse.Create()
    .UseXAI("grok", xaiKey, xaiModel, new XAIOptions { Price = rates })
    .Default("grok").Build();
```

`XAIOptions` accepts optional `Endpoint` (explicit trust; HTTPS except loopback), caller-owned `Transport`, `Headers` for a dedicated transport, price, limits and capability declarations. Default endpoint is remote. Default profile capabilities are chat, streaming, tools, JSON mode, native JSON Schema, vision, reasoning, system role and usage reporting. Embeddings are not provided. These defaults describe the profile, not a certification that every Grok model supports them.

Verification: offline contract tests use a local compatible endpoint fixture and assert that the profile reuses the shared transport. No live xAI request was made. Account entitlement, structured-output strictness, tool behavior, reasoning fields, pricing, rate limits and data terms must be verified against current xAI documentation before production use. Keep the API key bound only to the configured xAI endpoint; never reuse it with an arbitrary compatible URL.
