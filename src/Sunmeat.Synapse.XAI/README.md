# Sunmeat.Synapse.XAI

xAI/Grok endpoint profile for [Sunmeat.Synapse](https://github.com/sunmeat/synapse), reusing the shared OpenAI-compatible transport instead of copying an SDK.

```shell
dotnet add package Sunmeat.Synapse --version 1.0.0
dotnet add package Sunmeat.Synapse.XAI --version 1.0.0
```

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.XAI;

await using var ai = Synapse.Create()
    .UseXAI("grok", Environment.GetEnvironmentVariable("XAI_API_KEY")!, "your-explicit-grok-model-id")
    .Default("grok")
    .Build();
```

The default endpoint is `https://api.x.ai/v1`; the API key is sent only to the configured endpoint, and SDK retries are disabled. Capabilities describe the adapter profile and are verified offline only in this repository; xAI features, model IDs, account access and prices must be independently verified by the application. Version 1.0.0 is repository-reviewed unless the NuGet page says published. See the [provider guide](https://github.com/sunmeat/synapse/blob/main/docs/providers/xai.md).
