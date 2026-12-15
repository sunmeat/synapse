# Sunmeat.Synapse.Ollama

Native Ollama HTTP adapter for [Sunmeat.Synapse](https://github.com/sunmeat/synapse): NDJSON streaming, tool declarations, structured JSON format, image content, and embeddings.

```shell
dotnet add package Sunmeat.Synapse --version 1.0.0
dotnet add package Sunmeat.Synapse.Ollama --version 1.0.0
```

Start the Ollama server and install the selected model yourself before running live code. Synapse never starts Ollama, downloads models, or opens a listener.

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Ollama;

await using var ai = Synapse.Create()
    .UseOllama("local", new Uri("http://localhost:11434"), "your-installed-model")
    .Default("local")
    .Build();

Console.WriteLine(await ai.AskAsync("Say hello locally."));
```

The endpoint is classified `Local` only for loopback. HTTPS remote endpoints are `Remote`; no local privacy is inferred from the package name. Version 1.0.0 is repository-reviewed unless the NuGet page says published. See the [provider guide](https://github.com/sunmeat/synapse/blob/main/docs/providers/ollama.md).
