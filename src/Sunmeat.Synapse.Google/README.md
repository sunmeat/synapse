# Sunmeat.Synapse.Google

Gemini Developer API adapter for [Sunmeat.Synapse](https://github.com/sunmeat/synapse), built on the official Google GenAI .NET SDK.

```shell
dotnet add package Sunmeat.Synapse --version 1.0.0
dotnet add package Sunmeat.Synapse.Google --version 1.0.0
```

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Google;

await using var ai = Synapse.Create()
    .UseGemini("gemini", Environment.GetEnvironmentVariable("GEMINI_API_KEY")!, "your-explicit-gemini-model-id")
    .Default("gemini")
    .Build();

Console.WriteLine(await ai.AskAsync("Explain dependency inversion in one sentence."));
```

This package selects the Gemini Developer API only. Vertex AI has different authentication, endpoint, and terms and is not configured by this adapter. Version 1.0.0 is repository-reviewed unless the NuGet page says it is published. See the [provider guide](https://github.com/sunmeat/synapse/blob/main/docs/providers/google.md).
