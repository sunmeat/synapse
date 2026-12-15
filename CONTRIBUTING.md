# Contributing to Sunmeat.Synapse

Thank you for helping improve Synapse. Discuss substantial API or architecture changes in an issue first. Be respectful and follow the [code of conduct](CODE_OF_CONDUCT.md). Never post real credentials, private prompts or provider responses in an issue.

## Development

Prerequisites for the full target matrix are .NET SDK 11.0.101 and runtimes for .NET 8, 9, 10 and 11. The reviewed environment had SDK 11.0.101, runtimes 9/10/11, and no .NET 8 runtime; the .NET 8 test leg is therefore a build leg here unless your machine installs that runtime.

```powershell
dotnet restore Sunmeat.Synapse.sln
dotnet build Sunmeat.Synapse.sln -c Release --no-restore
dotnet test tests/Sunmeat.Synapse.Tests -c Release -f net11.0 --no-build
dotnet test tests/Sunmeat.Synapse.ProviderContractTests -c Release -f net11.0 --no-build
dotnet test tests/Sunmeat.Synapse.SecurityTests -c Release -f net11.0 --no-build
dotnet test tests/Sunmeat.Synapse.ConcurrencyTests -c Release -f net11.0 --no-build
dotnet test tests/Sunmeat.Synapse.IntegrationTests -c Release -f net11.0 --no-build
dotnet format Sunmeat.Synapse.sln --verify-no-changes --no-restore
```

Default tests are offline and use only synthetic fixtures. Never add a paid live call to the default suite. Live provider checks belong in the separately dispatched workflow, must be explicitly authorized, and must use the smallest configured request and cost cap. Do not download models or start local inference servers from tests or build scripts.

## Style and design

- Nullable reference types are enabled. Warnings are errors, including NuGet audit warnings; do not suppress warnings globally.
- Keep public API small and explicit. Aliases identify one endpoint/model/deployment/credential configuration. No hidden paid model or cloud fallback.
- Preserve Microsoft.Extensions.AI content types, tool-call IDs and finish metadata. Do not build a second incompatible message model.
- New provider capabilities require a real protocol fixture and honest documentation of what was verified. Model-specific claims must not be inferred from adapter-level defaults.
- Async APIs accept `CancellationToken`. Avoid sync-over-async, unbounded queues, shared mutable options and disposal of caller-owned clients.
- Never commit secrets, `.env` files, raw private provider responses or private prompts. Fixtures must be synthetic.

## Pull requests

Keep changes focused and update English/Ukrainian docs, examples, tests and the changelog when behavior changes. Report what you actually ran and any skipped environment. Package checks and local consumer installs must be repeated after pack-affecting changes. Do not bump the 1.0.0 version or publish a release without separate maintainer authorization. By contributing you agree that your contribution is licensed under the repository MIT license.
