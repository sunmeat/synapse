# The single Sunmeat.Synapse package

Sunmeat.Synapse **1.0.0** is one NuGet package for `net8.0`, `net9.0`, `net10.0` and `net11.0`. It is not a metapackage: there are no dependencies on `Sunmeat.Synapse.*` packages and no other Sunmeat package has to be installed. All modules below are included as assemblies, XML documentation and portable symbols inside the package.

```shell
dotnet add package Sunmeat.Synapse
```

## Assemblies inside the package

Each target framework contains the same nine DLLs and nine XML documentation files under `lib/{tfm}/`. The source projects remain modular and keep their original namespaces and public APIs.

| Assembly | Responsibility |
| --- | --- |
| `Sunmeat.Synapse.dll` | Core API: aliases, routing, privacy, rate limits, structured output, tools, prompts, sessions, cache, USD budgets, diagnostics and interop |
| `Sunmeat.Synapse.OpenAI.dll` | Official OpenAI SDK adapter over Chat Completions, embeddings |
| `Sunmeat.Synapse.Anthropic.dll` | Official Anthropic SDK adapter over Messages |
| `Sunmeat.Synapse.Google.dll` | Google.GenAI SDK adapter for Gemini Developer API, embeddings |
| `Sunmeat.Synapse.XAI.dll` | xAI profile over the shared OpenAI-compatible transport |
| `Sunmeat.Synapse.Ollama.dll` | Native Ollama HTTP adapter |
| `Sunmeat.Synapse.OpenAICompatible.dll` | Explicit OpenAI-compatible endpoint profile |
| `Sunmeat.Synapse.DependencyInjection.dll` | Optional `AddSynapse` singleton/keyed registration helper |
| `Sunmeat.Synapse.Testing.dll` | `ScriptedChatClient` and scripted embedding generator |

`Sunmeat.Synapse.Package` is the build-only packaging project; its assembly and PDB are not included. The symbols package contains portable PDBs for all nine assemblies with Source Link. The root contains README.md, README.uk.md, LICENSE, THIRD-PARTY-NOTICES.md, CHANGELOG.md and the `synapse.png` icon.

## Third-party dependencies

All four TFM dependency groups declare `Anthropic` 13.21.0, `Google.GenAI` 2.5.0, `Microsoft.Extensions.AI.Abstractions` 11.1.0, `Microsoft.Extensions.AI.OpenAI` 11.1.0 and `OpenAI` 2.15.0. `Microsoft.Extensions.DependencyInjection.Abstractions` 10.0.16 is declared for net8.0, net9.0 and net10.0; the net11.0 group omits that direct line because the SDK's dependency pruning considers it supplied for that target. The DI helper is still included in `lib/net11.0`, and a consumer using `AddSynapse` can add `Microsoft.Extensions.DependencyInjection.Abstractions` explicitly if their project does not already bring it transitively. The concrete `Microsoft.Extensions.DependencyInjection` container is **not** a dependency of the package; use your own DI setup.

No provider SDK is a dependency of core at source level, but all provider SDKs are third-party dependencies of the unified package because installing one package makes every adapter available. The package has no runtime dependency on ANTHROPIC's optional packages, vector databases, ASP.NET Core or OpenTelemetry. `Microsoft.SourceLink.GitHub` is build-only. Exact licenses and transitive notes are in THIRD-PARTY-NOTICES.md.

## Verification and local feed

`python scripts/pack-all.py artifacts` builds exactly `Sunmeat.Synapse.1.0.0.nupkg`, `Sunmeat.Synapse.1.0.0.snupkg` and `SHA256SUMS.txt`. `python scripts/check-package.py artifacts` checks package metadata, all nine assemblies/XML files and PDBs per TFM, dependency groups, Source Link, secret/local-path patterns, and restores the package into an isolated project outside the repository with only this Sunmeat package. The consumer runs offline fixture smoke tests on all four TFMs. See [compatibility](compatibility.md) and the [release checklist](release-checklist.md) for the latest evidence and package size.
