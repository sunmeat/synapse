# Sunmeat ecosystem

The following statuses were checked on **2026-12-15** against repository availability and NuGet's flat-container version index. They are external facts and may change. Synapse does not modify other Sunmeat repositories and has no mandatory dependency on any of them.

| Library | Purpose | Repository | Verified status |
| --- | --- | --- | --- |
| Prism | Universal serialization/formats | https://github.com/sunmeat/prism | Repository available; NuGet 1.0.2 |
| Pulse | Structured logging | https://github.com/sunmeat/pulse | Repository available; NuGet 1.0.0 |
| Guard | Validation | https://github.com/sunmeat/guard | Repository available; NuGet 1.0.0 |
| Diff | Data comparison/patches | https://github.com/sunmeat/diff | Repository available; NuGet 1.0.0 |
| Morph | Object mapping | https://github.com/sunmeat/morph | Repository available; NuGet 1.0.0 |
| Forge | Synthetic data/fixtures | https://github.com/sunmeat/forge | Repository available; NuGet 1.0.0 |
| Lens | Code inspection/reports | https://github.com/sunmeat/lens | Repository available; NuGet 1.0.0 |
| Signal | Notifications | https://github.com/sunmeat/signal | Repository available; NuGet 1.0.0 |
| Vault | Secure secret storage | https://github.com/sunmeat/vault | Repository available; NuGet 1.0.0 |
| Nexus | HTTP/API communication | https://github.com/sunmeat/nexus | Repository available; NuGet 1.0.0 |
| Portal | File systems/storage | https://github.com/sunmeat/portal | Repository available; NuGet 1.0.0 |
| Scribe | Document generation | https://github.com/sunmeat/scribe | Repository available; no NuGet package found on the date |
| Flux | Mediator/CQRS/Event Bus | https://github.com/sunmeat/flux | Repository available; NuGet 1.0.0 |
| Synapse (this project) | Universal AI integration/routing | https://github.com/sunmeat/synapse | Repository review build 1.0.0; not published |

The shared conventions observed in Prism include Markdown logo at the top, slogan, English/Ukrainian switcher, real NuGet badges for published packages, status labels, ecosystem/support sections and NuGet metadata. Synapse follows those conventions for its MIT brand, but does not borrow Prism code or claim any integration package. Planned optional compositions (Vault secret lookup, Nexus custom transport, Pulse logging sink) are not implemented or required; they would need their own verified packages and tests. No other Sunmeat repository was changed.
