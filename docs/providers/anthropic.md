# Anthropic

Module `Sunmeat.Synapse.Anthropic` inside the unified `Sunmeat.Synapse` 1.0.0 package uses official `Anthropic` SDK 13.21.0 and its Microsoft.Extensions.AI adapter over the Messages API. The SDK `MaxRetries` is explicitly zero and the adapter owns the SDK client.

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Anthropic;
await using var ai = Synapse.Create()
    .UseAnthropic("claude", anthropicKey, claudeModel, new AnthropicOptions { Price = rates })
    .Default("claude").Build();
```

`AnthropicOptions`: `Price`, `Endpoint` (optional trusted base URL), `Transport` (caller-owned HttpClient), `DefaultMaxOutputTokens`, capability flags and limits. System messages are mapped by the adapter to Anthropic's system field/content blocks, not silently turned into user text. Tool calls use `tool_use`/`tool_result` content. Usage is taken from message events. Official error types are mapped to sanitized `SynapseException` categories.

Default capabilities: chat, streaming, tools, parallel tools, vision, reasoning, system role, usage reporting. `JsonMode`, `NativeJsonSchema`, and embeddings are **not** declared. Structured output must explicitly select `PromptOnly` (which adds a schema instruction as a system message and validates locally); the default strict `NativeSchema` request fails before network. This can be widened only by explicit caller declaration after independent verification.

Offline fixtures verify text/system/Unicode/usage, SSE deltas and stop/output usage, tool declarations and tool_use blocks, explicit PromptOnly structured output, and sanitized 401 classification. They do not prove every Anthropic model feature, prompt-caching fields, adaptive thinking or redacted reasoning metadata coverage. No live request was made and no account-specific model ID is hard-coded.
