# Custom providers

The smallest custom provider is an existing `IChatClient` plus an explicit `ModelDescriptor`. No inheritance or provider SDK is required. `DataDestination` must be honest: an unverified/LAN endpoint is `Remote`; do not mark it `Local` merely because a model runs nearby.

```csharp
using Microsoft.Extensions.AI;
using Sunmeat.Synapse;

var descriptor = new ModelDescriptor("my-local", "my-server", "my-model-id", ModelDestination.Local,
    ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.Tools)
{
    ContextWindowTokens = 32_768,
    MaxOutputTokens = 4_096,
    Price = new TokenPrice(0m, 0m), // explicit zero only if the application really means it
    Provenance = "application-owned server and model",
    LastVerified = DateTimeOffset.UtcNow
};

await using var ai = Synapse.Create()
    .UseChatClient(descriptor, myChatClient, ownsClient: false,
        embeddings: myEmbeddingGenerator, ownsEmbeddings: false)
    .Default("my-local").Build();
```

Capability flags must be explicit; unknown means absent. `IChatClient` handles the provider protocol, including content/roles/tool IDs/finish reasons. To customize error classification, the public `UseChatClient` accepts an optional `Func<Exception, SynapseException?>` translator. `ITokenEstimator` can replace the conservative UTF-8 byte upper bound if your model has a known tokenizer. Interfaces are intentionally small: `IChatClient`, `IEmbeddingGenerator<string, Embedding<float>>`, `ITokenEstimator`, plus descriptor/policy types. Route ranking/pricing/cache stores are not external plugin contracts in 1.0.0; contributions should start with an issue.

Ownership: set `ownsClient`/`ownsEmbeddings` only when Synapse should dispose them. The same object is disposed once even if used for both roles. Do not pass a client that already runs function tools while using Synapse Auto tool mode; that could duplicate execution. For provider-native features outside capabilities use the provider SDK directly; preserve `RawRepresentation`/`AdditionalProperties` only through your adapter.
