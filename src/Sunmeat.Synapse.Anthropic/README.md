# Sunmeat.Synapse.Anthropic

Official Anthropic .NET SDK adapter for [Sunmeat.Synapse](https://github.com/sunmeat/synapse), using the Messages API through Microsoft.Extensions.AI.

```shell
dotnet add package Sunmeat.Synapse --version 1.0.0
dotnet add package Sunmeat.Synapse.Anthropic --version 1.0.0
```

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Anthropic;

await using var ai = Synapse.Create()
    .UseAnthropic("claude", Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")!, "your-explicit-claude-model-id")
    .Default("claude")
    .Build();

Console.WriteLine(await ai.AskAsync("Explain dependency inversion in one sentence."));
```

Embeddings are not assumed. Structured output requires an explicitly selected `JsonMode` or `PromptOnly` mode for this adapter. Version 1.0.0 is repository-reviewed unless the NuGet page says it is published. See the [provider guide](https://github.com/sunmeat/synapse/blob/main/docs/providers/anthropic.md).
