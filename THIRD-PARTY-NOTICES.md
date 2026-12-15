# Third-party notices

Sunmeat.Synapse is MIT licensed. This file records the third-party packages used by the 1.0.0 build and the licenses reported by their NuGet registration metadata on 2026-12-15. It is not a substitute for the license files shipped in those packages. The provider terms, account agreements, model licenses and prices remain separate from the library's MIT license.

## Runtime dependencies

| Package | Resolved version in reviewed build | License | Used by |
| --- | --- | --- | --- |
| Microsoft.Extensions.AI.Abstractions | 11.1.0 | MIT | Core, all provider adapters, Testing |
| Microsoft.Extensions.AI.OpenAI | 11.1.0 | MIT | OpenAI, OpenAICompatible, XAI |
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.16 | MIT | DependencyInjection |
| OpenAI | 2.15.0 | MIT | OpenAI, OpenAICompatible, XAI |
| Anthropic | 13.21.0 | Apache-2.0 | Anthropic |
| Google.GenAI | 2.5.0 | Apache-2.0 | Google |

The following transitive packages were observed in the reviewed dependency graph and reported the corresponding license through NuGet metadata: `System.ClientModel` 1.16.0 (MIT), `System.Memory.Data` 10.0.10 (MIT), `Google.Apis` / `Google.Apis.Auth` / `Google.Apis.Core` 1.69.0 (Apache-2.0), `MimeTypes` 2.5.2 (Apache-2.0), `Newtonsoft.Json` 13.0.3 (MIT), `System.CodeDom` 7.0.0 (MIT), `System.Management` 7.0.2 (MIT), and Microsoft `Microsoft.Extensions.*` 10.0.x packages (MIT). Exact resolved versions vary by target framework and dependency graph; inspect each produced package's `.nuspec` for the authoritative dependency bounds.

## Development-only dependencies

xUnit 2.9.3 and its runner are used under their respective licenses (Apache-2.0 / MIT). BenchmarkDotNet 0.15.8 is MIT. Microsoft.NET.Test.Sdk 18.12.0 and coverlet.collector 6.0.4 are MIT. Microsoft.SourceLink.GitHub 10.0.405 and its build-only dependencies are MIT. These packages are not runtime dependencies of the shipped library assets.

## Attribution and trademarks

OpenAI, Anthropic, Claude, Gemini, Google, xAI, Grok, Ollama, Microsoft, .NET and other names are trademarks of their respective owners. They are used only to identify compatible services and packages. Synapse includes no provider logos and no proprietary provider SDK source. It does not grant access to any chat subscription, account, quota, model weight or proprietary connector. Users must comply with the terms and licenses of every provider, model, tokenizer, fixture and gateway they choose.

The library test fixtures are synthetic and are not copied model output. No model weights or tokenizers are redistributed by this repository.
