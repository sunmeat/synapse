# Streaming

`StreamAsync` returns `IAsyncEnumerable<SynapseStreamUpdate>` with `Alias`, `TextDelta`, raw `Contents`, `FinishReason`, `IsFinal`, `Status`, elapsed time and time-to-first-update. The final synthetic update has `IsFinal = true`, `Status`, aggregated `Usage` and no delta. Provider updates keep their original Microsoft content through `Contents`; the IChatClient view preserves provider `ChatResponseUpdate` objects and metadata.

```csharp
await foreach (var update in ai.StreamAsync("Write a short C# example."))
{
    if (update.TextDelta is { } text) Console.Write(text);
}
```

The operation plans one route, acquires one concurrency permit, reserves budget before the request, and holds both until completion, cancellation, disposal or consumer break. The provider stream is lazily enumerated once. No unbounded queue is used. A consumer that stops early must dispose the enumerator (`await foreach` does it automatically). A provider's continued work after disconnect is outside Synapse's control; billing may still occur.

No stream retry, failover, cache replay or repair happens. If MoveNext fails after user-visible text/tool content, `SynapseException.Kind` is `PartialStream` and includes attempts; before visible content a typed timeout/provider error is raised. Finish reason `Length` yields final `Incomplete`; content filter yields `Blocked`; missing terminal finish yields `Incomplete`. Usage comes only from provider `UsageContent`, never invented. Empty final status must be inspected; text-only convenience streaming does not substitute for checking status. SSE/NDJSON fragmentation, CRLF, Unicode, comments/heartbeats, unknown events, malformed payloads, premature EOF and bounded bytes are covered by provider fixtures and parser limits; invalid sequences fail explicitly.
