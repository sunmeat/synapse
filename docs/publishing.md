# Publishing and release

**Do not publish 1.0.0 without separate explicit authorization.** This repository review produced local NuGet packages only. No NuGet publish, GitHub release, version bump, secret creation, billing change or external provider call is authorized by this task. Version remains exactly 1.0.0.

Local review workflow:

```powershell
dotnet restore Sunmeat.Synapse.sln
dotnet build Sunmeat.Synapse.sln -c Release --no-restore
dotnet test Sunmeat.Synapse.sln -c Release -f net11.0 --no-build  # when all tests target net11
dotnet pack Sunmeat.Synapse.sln -c Release --no-build -o artifacts
python scripts/check-readme.py
python scripts/check-package.py artifacts
```

Actual package tests use isolated consumer projects and an isolated NuGet cache; see [release checklist](release-checklist.md). The package check validates nuspec metadata/version, license, README/icon/notices, TFM assemblies/XML docs, symbol SourceLink, dependency groups and offline consumer behavior. It does not claim a NuGet listing or reserved prefix.

Before an authorized publication, maintainers should: review final diff and release checklist; confirm NuGet ID ownership/2FA and organization policy; use a protected `publish` workflow dispatched manually (not push/tag), OIDC/Trusted Publishing if configured; no long-lived package API key in repository; least-permission `id-token: write` only in the protected publish job; artifacts produced by reviewed commit; environment protection/approval; verify `.nupkg` hashes and package pages afterward; never publish from untrusted PR context. If NuGet Trusted Publishing is not configured, do not invent a token or claim it works.

The `publish.yml` workflow in this repository is a manual, protected-environment template and may require account-side NuGet setup before use. A failed/pending publish must be reported as such. No GitHub release should be created until packages are verified and separately approved. See [release-checklist](release-checklist.md) for outstanding blockers.
