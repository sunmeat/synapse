# Package consumer tests

This project is intentionally **not** part of the solution and has no project references. It references the 1.0.0 packages by NuGet PackageReference. `scripts/check-package.py` builds `artifacts/`, creates an isolated NuGet config and package cache, copies this consumer there, restores all nine packages from the local feed, and runs the smoke program.

The smoke program covers offline quick start, typed streaming, routing explanation, native structured output, budget denial before provider contact, DI singleton exposure, disposal, and installed-module HTTP fixtures for OpenAI, Anthropic, Google, Ollama, OpenAICompatible, and xAI. All fixtures are synthetic; no live account or network inference is used. Restoring dependencies themselves may use nuget.org for third-party packages when they are not already cached.
