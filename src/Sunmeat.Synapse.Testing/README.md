# Sunmeat.Synapse.Testing

Deterministic, visibly synthetic test doubles for [Sunmeat.Synapse](https://github.com/sunmeat/synapse). No API keys, network, or paid inference.

```shell
dotnet add package Sunmeat.Synapse --version 1.0.0
dotnet add package Sunmeat.Synapse.Testing --version 1.0.0
```

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

var fake = new ScriptedChatClient().Respond("Hello from the test model.");
await using var ai = Synapse.FromChatClient(fake, ownsClient: true);
Console.WriteLine(await ai.AskAsync("Hello"));
```

`ScriptedChatClient` supports queued unary responses, deterministic streaming deltas, errors, partial streams, synthetic usage, and opt-in request-content capture. Request content is redacted by default. `ScriptedEmbeddingGenerator` supplies queued finite vector batches. See the [testing guide](https://github.com/sunmeat/synapse/blob/main/docs/testing.md).
