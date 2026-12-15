# Microsoft.Extensions.AI interoperability

Synapse uses the stable 11.1.0 abstractions. `IChatClient`, `ChatMessage`, `ChatRole`, `ChatOptions`, `ChatResponse`, `ChatResponseUpdate`, `AIContent`, `FunctionCallContent`, `FunctionResultContent`, `UsageContent`, `IEmbeddingGenerator<string, Embedding<float>>` and `AIFunction` remain the data plane. Synapse does not define another message class.

- `SynapseClient` implements `IChatClient`. `GetResponseAsync` returns the provider `ChatResponse`; rich Synapse metadata is available from `GenerateAsync`/`SynapseResponse`.
- `AsChatClient(options)` returns a non-owning routed view. Disposal of the view is a no-op; dispose the owning `SynapseClient`.
- `FromChatClient(existing, ownsClient)` wraps a supplied client as the `default` alias with conservative chat+streaming capabilities and `Remote` locality. For explicit capabilities/locality use `UseChatClient(descriptor, ...)`.
- `GetService(typeof(...))` on the routed view returns the view for its own type and the owning `SynapseClient` as applicable; it does not invent provider-specific services. Provider adapters may expose their SDK objects via their own `GetService`. Do not depend on raw HTTP request/response objects.
- Message roles, text/Unicode, tool-call IDs, function arguments/results, finish reason, usage, response/model IDs and Microsoft additional properties are preserved where the adapter supplies them. Missing call IDs (for example some Gemini functionCall responses) receive local `synapse_call_...` IDs for correlation and are marked with `AdditionalProperties["synapse.localCallIds"]`.

## Migration for existing IChatClient consumers

Keep your existing `IChatClient`; add Synapse only for the additional policy you need:

```csharp
var routed = Synapse.FromChatClient(existingClient, ownsClient: false);
var answer = await routed.AskAsync("Hello");
```

Or use `await ai.AsChatClient()` in code that expects `IChatClient`. Configure routing/policy with `SynapseRequestOptions` on Synapse APIs. If you already have `FunctionInvokingChatClient` or other middleware, do not select Synapse `ToolExecutionMode.Auto` at the same time; otherwise both layers could execute functions. Synapse does not automatically remove/double-apply middleware. This is not drop-in compatibility with every SDK feature; unsupported content/option combinations fail explicitly rather than being silently stringified.
