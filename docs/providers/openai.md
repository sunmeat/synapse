# OpenAI

Module `Sunmeat.Synapse.OpenAI` inside the unified `Sunmeat.Synapse` 1.0.0 package uses official `OpenAI` 2.15.0 with `Microsoft.Extensions.AI.OpenAI` 11.1.0, Chat Completions wire format. SDK internal retry policy is explicitly `ClientRetryPolicy(0)`; Synapse owns retries. A null RetryPolicy would have meant "SDK default", so the code sets an explicit zero-retry policy.

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.OpenAI;
await using var ai = Synapse.Create()
    .UseOpenAI("primary", openAiKey, openAiModel, new OpenAIOptions
    {
        Price = new TokenPrice(input: 1m, output: 2m),
        MaxOutputTokens = 4096
    })
    .Default("primary").Build();
```

`OpenAIOptions` also accepts `Endpoint` (HTTPS or loopback HTTP, no userinfo/query/fragment), `Transport` (`HttpClient`, caller-owned), `OrganizationId`, `ProjectId`, `EmbeddingModel`, `EmbeddingPrice`, capability flags and limits. A custom endpoint is explicit trust; never set it from untrusted input. Default endpoint is the official OpenAI API and is classified remote. API keys are sent only to the constructed SDK client, not stored in descriptors.

Offline fixtures verify text, system+user roles, Unicode, usage, custom base path `/v1`, streaming SSE plus usage, manual tool declarations and `tool_calls`, native `json_schema` with strict hint, embeddings order by index, and sanitized 429 errors. Vision, reasoning parameters, Responses API, realtime/audio/images, fine-tuning and hosted tools are not claimed. OpenAI subscription/chat access is not an API entitlement.

The embeddings adapter orders response items by `index` and rejects duplicate/missing indices. Native structured output adds the adapter's documented `strict` additional-property hint; schema enforcement still depends on the selected model/API accepting strict mode.
