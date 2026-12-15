# Chat and responses

`GenerateAsync` accepts `IEnumerable<ChatMessage>` or a prompt string, optional `SynapseRequestOptions`, optional Microsoft `ChatOptions`, and a `CancellationToken`. Messages are cloned per attempt; caller options are not mutated. Input is materialized once per operation. Empty prompt, no messages, an empty-content message, non-finite temperature, non-positive `MaxOutputTokens`, oversized input and invalid timeout/retry ranges fail before a provider call.

```csharp
var result = await ai.GenerateAsync([
    new ChatMessage(ChatRole.System, "You are a concise C# tutor."),
    new ChatMessage(ChatRole.User, "Explain interfaces.")
], new SynapseRequestOptions { Model = "primary" }, new ChatOptions { Temperature = 0.2f, MaxOutputTokens = 300 });
```

Supported built-in adapter roles/content are provider-specific and documented in each provider page; role differences are not flattened. A developer role is only accepted when the adapter/model supports it. Non-text Microsoft content is passed to the adapter only when its declared path supports it; otherwise it fails explicitly. Synapse never joins messages with untrusted delimiters as a fallback. Context-window checks use the configured descriptor and conservative token estimator; unknown window is not probed. No silent truncation occurs.

`SynapseResponse` fields: `RequestId` (local), `Alias`, `Model`, `Response`, `Status` (`Success`, `Refused`, `Incomplete`, `Blocked`, `Failed`, `Cancelled`), `Attempts`, nullable `Usage`, `Cost`, `Latency`, `Warnings`, `CacheHit`, `StructuredMode` and preserved Microsoft `AdditionalProperties`. `ProviderRequestId` comes from the adapter response ID when exposed. `AskAsync` returns text only for `Success`; it throws typed failures for refusal, blocked, incomplete or error output. A non-success rich result remains available from `GenerateAsync` for caller inspection. No response is retried on semantic refusal/content filtering.
