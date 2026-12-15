# Sessions

`CreateSession(model, options, retainedTurns)` creates an isolated in-memory text conversation bound to one `SynapseClient` snapshot. `retainedTurns` is 1–100 (default 16). Turns are serialized with a semaphore; the session stores only user/assistant text after a complete `Success`. Refusals, blocked/incomplete responses and exceptions do not append history. `ClearAsync` empties it; disposal clears memory and does not dispose the client.

```csharp
await using var session = ai.CreateSession(model: "primary", retainedTurns: 8);
await session.AskAsync("My project uses .NET.");
var reply = await session.AskAsync("Suggest a testing strategy.");
```

History trimming removes oldest complete user/assistant pairs when the configured retained-turn bound is exceeded. It never silently truncates a single message. System prompts/tool pairs are not preserved by 1.0.0 sessions because tools/structured output/auto execution are excluded from session options; use explicit `GenerateAsync` with your own history for those workflows. No automatic summarization, cross-provider conversation transfer, provider ID replay, persistence, profiling, background calls, export/import or secret storage is implemented. History lives only in process memory until disposal/restart.

Tenant isolation is the application's responsibility: one session per user/tenant, stored separately. Sessions never share mutable history. See [multi-tenancy](multi-tenancy.md).
