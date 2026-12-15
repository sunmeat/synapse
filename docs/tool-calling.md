# Tool calling

`SynapseRequestOptions.Tools` accepts `AIFunction` values. Manual mode (default) forwards declarations only and returns `FunctionCallContent` to the caller; no delegate is invoked. Provider-hosted tools are different from local functions and are only available if the underlying adapter exposes them.

```csharp
var tools = new[] { AIFunctionFactory.Create(GetOrderStatusAsync) };
var manual = await ai.GenerateAsync("Check order A-100", new SynapseRequestOptions
{
    Tools = tools,
    ToolExecution = ToolExecutionMode.Manual
});
```

Auto mode requires a non-empty allowlist (1–32 uniquely named functions), `ApproveToolCall`, and `MaxToolRounds` (1–8, default 4), `MaxToolCalls` (1–32, default 8), `MaxToolResultBytes` (default 64 KiB). Function declarations are passed as `AsDeclarationOnly()` so the provider adapter does not receive executable delegates; Synapse itself invokes the allowlisted function. Before executing a round, all calls are validated: non-empty unique call IDs across history, allowlisted name, argument dictionary, JSON Schema validation, no informational/exception call. All approvals for a round are requested before any side effect. Denial, invalid args, callback exception, function exception or oversize result becomes `ToolFailed` without executing later calls. Execution is sequential; parallel local execution is off. Each approved call is invoked once. Auto tool operations disable fallback/retries, and their model rounds each pass budget/concurrency admission. No durable exactly-once claim: if a tool itself fails after a side effect, Synapse does not retry it, and the application must reconcile.

If using a supplied `FunctionInvokingChatClient`, do not enable Synapse Auto mode; both layers could execute tools. Never expose shell/filesystem/SQL/HTTP tools by default. Treat everything the model supplies as untrusted, even if the function is allowlisted. Synthetic call IDs are assigned only when a provider omits them; existing IDs are preserved.
