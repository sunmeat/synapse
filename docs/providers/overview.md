# Providers overview

A provider registration is an alias pointing to one concrete model/endpoint/deployment. Built-in modules are optional packages. No provider is called during `Build()`. Default capability values describe the adapter contract; narrow them for your concrete model. Verification below means **offline contract fixtures** unless explicitly marked live; no live provider request was made in this review.

| Adapter | Text | Stream | Native JSON Schema | Tools | Embeddings | Vision | Fixture-verified | Live |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| OpenAI (`OpenAI` 2.15.0 SDK adapter) | Supported | Supported | Supported | Supported | Supported if configured | Declared, not fixture-tested | Chat, stream, tools, schema, embeddings, 429 mapping | Not performed |
| Anthropic (13.21.0) | Supported | Supported | Unsupported by this adapter | Supported | Unsupported/not assumed | Declared, not fixture-tested | Chat, stream, tools, PromptOnly structured, 401 | Not performed |
| Google (`Google.GenAI` 2.5.0, Developer API) | Supported | Supported | Supported | Supported | Supported if configured | Declared, not fixture-tested | Chat, stream, tools, schema, embeddings, 401 | Not performed |
| Ollama native HTTP | Supported | Supported | Supported | Supported | Supported if configured | Declared, not fixture-tested | Chat, NDJSON, tools, schema, embeddings, 401, partial stream | Not performed |
| OpenAICompatible profile | Supported | Supported | Declared via options only | Declared via options only | Declared via options only | Declared via options only | Generic OpenAI-shape fixtures; server compatibility not guaranteed | Not performed |
| xAI profile | Supported | Supported | Profile-declared | Profile-declared | Not provided | Profile-declared | Reuses compatible fixture; xAI entitlement not tested | Not performed |

Anthropic JSON rating: this package does not declare `JsonMode` or `NativeJsonSchema`; structured output works only with explicit `Mode = PromptOnly` (or explicit fallback after native rejection if you choose PromptOnly-compatible capabilities yourself). This is honest adapter scope, not a claim about all Anthropic models.

For local Ollama, the endpoint must be loopback to classify as `Local`; HTTPS remote endpoints are `Remote`. `UseOpenAI` and `UseOpenAICompatible` treat custom endpoints as explicit trust and require HTTPS except loopback. `UseOpenAI` with a custom endpoint is intended for a trusted proxy; the application owns that trust decision. Never pass an end-user-chosen endpoint to a server-side client.

Provider package READMEs contain exact install commands. See the detailed pages for wire formats, limitations and test evidence.
