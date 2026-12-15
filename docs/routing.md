# Routing and explanation

An alias is a concrete registration. Candidate filters run in deterministic order: known alias, allowlist, `DataPolicy.LocalOnly`, required capability flags, explicit model selection, structured-output mode, and ordered-preference membership. Then ranking uses `OrderedPreference`, `LocalFirst`, or `LowestEstimatedCost`. Ties are stable by registration/alias order. Without a routing policy, only the default (plus explicit/configured fallback aliases) is a candidate; adding other registered aliases does not silently make them routable.

```csharp
await using var ai = Synapse.Create()
    .UseChatClient(cloudDescriptor, cloudClient)
    .UseChatClient(localDescriptor, localClient)
    .Default("cloud")
    .Routing(r => r.Prefer("local").Then("cloud"))
    .Build();

var explanation = ai.Router.Explain(new ModelRequirements { Streaming = true });
Console.WriteLine(explanation.Selected);
```

`Router.Explain(modelRequirements, options)` returns selected alias, ordered candidate decisions `(Alias, Eligible, Reason)`, policy name and summary. It executes no inference, performs no network discovery, and may include unknown requested aliases as rejected. A route preview does not guarantee future health or price. `ai.Explain(options)` is the convenience chat explanation. Explicit `options.Model` overrides the ordered preference for that request without mutating the client; `options.FallbackModels` authorizes alternate aliases only after transient failures. Builder `.Routing` preference changes selection eligibility, not automatic replay. Builder `.Fallback` explicitly authorizes fallback aliases. `LowestEstimatedCost` is a price heuristic, not measured cost or quality. Round-robin/weighted routing and prompt-semantic LLM classification are not implemented and not hidden.
