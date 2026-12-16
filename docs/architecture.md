# Architecture and decisions

The design separates provider protocol translation from orchestration. Core sees only `IChatClient`, `IEmbeddingGenerator<string, Embedding<float>>`, Microsoft.Extensions.AI content objects, its own immutable registration descriptors and policy types. Provider modules own their SDK dependencies and endpoint wire rules; none is referenced by core. The optional DI and Testing module assemblies depend on core, never the reverse; all assemblies ship in the single Sunmeat.Synapse package.

## Request data flow

```mermaid
flowchart TD
    A[SynapseRequestOptions + ChatMessages] --> B[Input validation and principal copy]
    B --> C[Route filters: allowlist, LocalOnly, explicit alias, capabilities, structured mode]
    C -->|no candidate| D[Fail closed: no network]
    C --> E[Cache lookup for opt-in plain requests]
    E -->|hit| F[Cached response; no provider call]
    E --> G[Concurrency admission + reserved budget]
    G --> H[Provider adapter: SDK or native HTTP]
    H --> I[Normalize status, usage, cost, tool IDs]
    I --> J{Transient failure with explicit policy?}
    J -->|yes, retry allowed| G
    J -->|no| K[Result or sanitized SynapseException]
    I -->|tools requested in Auto mode| L[Schema check + approval + single invocation]
    L --> G
```

Streaming follows a single-route path. It never falls back after any visible update and never splices providers. A second provider turn exists only for an explicitly configured structured-output repair attempt or automatic tool round; each is admitted and budgeted separately.

## Decisions (ADR summary)

| Decision | Rationale | Consequence |
| --- | --- | --- |
| Use Microsoft.Extensions.AI contracts | Respect existing .NET AI ecosystem and preserve rich content | Core depends on AI abstractions; tests and adapters share content types |
| Separate module assemblies, one package | Modular source and small API boundaries | One Sunmeat.Synapse install provides every adapter; internal projects are not separately packable |
| Immutable alias registry snapshots | Predictable routing and thread safety | `Build()` transfers configuration; builder cannot be mutated afterward |
| Explicit data destination policy | Local-only must fail closed and never leak to a remote gateway | Unknown policy or destination is denied; locality is application-declared |
| Disable provider SDK retries | Attempts, cost and fallback must be observable | Built-in adapters create zero-retry SDK clients |
| Streams commit to one provider | Splicing partial generations is misleading | A post-output fault raises `PartialStream` |
| Atomic local budget reservation | Concurrent read-then-write checks could overspend | Ledger uses one lock; README states it is not an invoice cap |
| Nullable usage and unknown cost | Missing values are not zero | Metrics expose only reported counts; unknown prices stay unknown |
| Opt-in local tool loop | Model output is untrusted | Manual default; Auto requires an allowlist and approval callback |
| Tenant-partitioned exact cache only | Cross-tenant reuse is unacceptable | Cache key includes caller-verified tenant and model configuration |
| Explicit client ownership | Double dispose or leaking provider resources is unsafe | Owned resources disposed once; supplied clients are not assumed owned |

## Boundaries not in core

Retrieval, vector stores, persistent memory, distributed ledgers, gateway hosting, UIs and rich multimodal generation are outside 1.0.0. The [roadmap](roadmap.md) labels them without shipping empty packages.
