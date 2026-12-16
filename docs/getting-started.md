# Getting started

Sunmeat.Synapse 1.0.0 is a repository review build, not a published NuGet release. Build the solution with .NET SDK 11.0.101, pack to `artifacts/`, then add the local package. The single Sunmeat.Synapse package compiles for net8.0, net9.0, net10.0 and net11.0 and includes every provider adapter, DI and Testing module.

## Offline first path

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

var fake = new ScriptedChatClient().Respond("Hello from a synthetic model.");
await using var ai = Synapse.FromChatClient(fake, ownsClient: true);
Console.WriteLine(await ai.AskAsync("Hello"));
```

No key is needed because `ScriptedChatClient` is a test double. It is never presented as a real model. Run the compiled `examples/QuickStart` with `dotnet run --project examples/QuickStart -c Release`.

## Local package install

```powershell
dotnet build Sunmeat.Synapse.sln -c Release
dotnet pack Sunmeat.Synapse.sln -c Release --no-build -o artifacts
dotnet add package Sunmeat.Synapse --version 1.0.0 --source ./artifacts
```

After a separately authorized NuGet publication use `dotnet add package Sunmeat.Synapse`. The package includes every adapter; there is no separate provider-package install. Local Ollama must already be running with an installed model; Synapse does not start servers or download models.

## Next steps

Read [providers](providers/overview.md), [routing](routing.md), [privacy](privacy.md), [budgets](budgets.md), and the [compatibility matrix](compatibility.md). Provider API usage may cost money independently of this MIT library.
