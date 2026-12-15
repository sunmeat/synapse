# Dependency injection

`Sunmeat.Synapse.DependencyInjection` is optional and depends only on `Microsoft.Extensions.DependencyInjection.Abstractions` + core. `services.AddSynapse(synapse => configureBuilder)` registers:
- one singleton `SynapseClient` built on first resolution via the supplied `Action<SynapseBuilder>`;
- `ISynapseClient` and `IChatClient` resolving to the same singleton;
- container disposes the singleton and Synapse disposes only explicitly owned provider resources once.

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.DependencyInjection;
builder.Services.AddSynapse(synapse => synapse
    .UseOpenAI("primary", serverSideKey, serverSideModel)
    .Default("primary"));
```

Keyed form: `services.AddSynapse("fast", synapse => ...)`; resolve `GetRequiredKeyedService<ISynapseClient>("fast")` or keyed `IChatClient`. Keyed clients are independent snapshots with separate budgets/caches. Configuration executes lazily at first resolution; no `BuildServiceProvider` call during registration. Avoid capturing scoped services in the singleton builder; request-specific tool context/tenant should be supplied per call using trusted `SynapseRequestOptions`, not stored in singleton state. Resolve one client per lifetime scope only if your policy intends separate budgets; do not accidentally dispose a shared client twice.

No automatic IHttpClientFactory integration or dynamic named HttpClient provider configuration is implemented in 1.0.0. Built-in provider adapters manage their SDK/transport clients; caller-owned HttpClients can be passed explicitly and must be managed by caller. Add authentication/authorization, body limits and per-user controls at the web boundary; DI registration alone is not a security policy. See `examples/AspNetCore`.
