# Packages

All packages share version **1.0.0**, target `net8.0;net9.0;net10.0;net11.0`, and are licensed MIT. They are repository build artifacts in this review, not published NuGet releases. Local pack output is `artifacts/<PackageId>.1.0.0.nupkg` and `.snupkg`.

| Package | Scope | Direct runtime dependency |
| --- | --- | --- |
| Sunmeat.Synapse | Core API, registry, routing, policies, budget, cache, sessions, prompts, structured output, tools | Microsoft.Extensions.AI.Abstractions 11.1.0 |
| Sunmeat.Synapse.OpenAI | Official OpenAI SDK Chat Completions and embedding adapter | OpenAI 2.15.0, Microsoft.Extensions.AI.OpenAI 11.1.0, core |
| Sunmeat.Synapse.Anthropic | Messages protocol adapter | Anthropic 13.21.0, core |
| Sunmeat.Synapse.Google | Gemini Developer API adapter | Google.GenAI 2.5.0, core |
| Sunmeat.Synapse.XAI | xAI profile over the compatible transport | Core and OpenAICompatible (which brings OpenAI SDK) |
| Sunmeat.Synapse.Ollama | Native Ollama HTTP adapter | Core and AI abstractions (no provider SDK) |
| Sunmeat.Synapse.OpenAICompatible | Explicit verified Chat Completions subset | OpenAI 2.15.0, Microsoft.Extensions.AI.OpenAI 11.1.0, core |
| Sunmeat.Synapse.DependencyInjection | Optional Microsoft DI helper | Microsoft.Extensions.DependencyInjection.Abstractions, core |
| Sunmeat.Synapse.Testing | Scripted test doubles | Core and AI abstractions |

Core does not pull any provider SDK, ASP.NET Core, hosting, vector database, or DI package. Provider protocol details live in provider assemblies. `Sunmeat.Synapse.OpenTelemetry`, `.Prompts`, and `.Retrieval` are intentionally not shipped as empty 1.0.0 packages; diagnostics and templates are in core, retrieval is roadmap.

Each module package includes its own package README and a root `synapse.png`. Source Link, XML docs, and symbols are verified by the local package script. See [compatibility](compatibility.md) and [licensing](licensing.md).
