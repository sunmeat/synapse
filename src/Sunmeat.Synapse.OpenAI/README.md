# Sunmeat.Synapse.OpenAI

Official OpenAI .NET SDK adapter for [Sunmeat.Synapse](https://github.com/sunmeat/synapse).

```shell
dotnet add package Sunmeat.Synapse --version 1.0.0
dotnet add package Sunmeat.Synapse.OpenAI --version 1.0.0
```

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.OpenAI;

await using var ai = Synapse.Create()
    .UseOpenAI("primary", Environment.GetEnvironmentVariable("OPENAI_API_KEY")!, "your-explicit-model-id")
    .Default("primary")
    .Build();

Console.WriteLine(await ai.AskAsync("Explain interfaces in one sentence."));
```

Version 1.0.0 is a repository-reviewed build unless the NuGet page says it is published. No live provider call is made by this package. Capabilities are application declarations; see the [provider guide](https://github.com/sunmeat/synapse/blob/main/docs/providers/openai.md).
