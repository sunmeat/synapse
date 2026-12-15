# Sunmeat.Synapse.DependencyInjection

Optional Microsoft.Extensions.DependencyInjection integration for [Sunmeat.Synapse](https://github.com/sunmeat/synapse).

```shell
dotnet add package Sunmeat.Synapse --version 1.0.0
dotnet add package Sunmeat.Synapse.DependencyInjection --version 1.0.0
```

```csharp
builder.Services.AddSynapse(synapse => synapse
    .UseOpenAI("primary", openAiKey, openAiModel)
    .Default("primary"));

app.MapPost("/ask", async (AskRequest request, ISynapseClient ai, CancellationToken ct) =>
    Results.Text(await ai.AskAsync(request.Prompt, cancellationToken: ct)));
```

The client and its provider resources are singleton and disposed by the container. The container never calls `BuildServiceProvider` during registration. Add authentication, request-size limits, and per-user usage controls around any public endpoint. See [dependency injection](https://github.com/sunmeat/synapse/blob/main/docs/dependency-injection.md).
