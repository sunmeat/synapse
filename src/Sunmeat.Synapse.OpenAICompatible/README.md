# Sunmeat.Synapse.OpenAICompatible

An explicit endpoint profile for a verified subset of OpenAI-compatible Chat Completions servers (for example LM Studio, vLLM, or LocalAI).

```shell
dotnet add package Sunmeat.Synapse --version 1.0.0
dotnet add package Sunmeat.Synapse.OpenAICompatible --version 1.0.0
```

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.OpenAICompatible;

await using var ai = Synapse.Create()
    .UseOpenAICompatible("local", new Uri("http://localhost:1234/v1"), "your-loaded-model",
        new OpenAICompatibleOptions { Capabilities = ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.UsageReporting })
    .Default("local")
    .Build();
```

The endpoint must be the complete API base; `/chat/completions` is appended by the OpenAI SDK. HTTPS is required except for loopback HTTP. Capabilities default conservatively to chat, streaming and usage reporting; declare tools, JSON, or embeddings only after verifying your server version. This adapter cannot guarantee compatibility with every server. See the [profile documentation](https://github.com/sunmeat/synapse/blob/main/docs/providers/openai-compatible.md).
