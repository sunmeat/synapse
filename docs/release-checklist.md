# 1.0.0 release review checklist

Status on **2026-12-15**: working repository review build, **not published** and **not release-ready for production claims**. No NuGet push, GitHub release, secret/billing change, or paid provider call was made. Version remains exactly 1.0.0. This file records actual local and GitHub Actions CI evidence, not publication claims.

## Verified evidence

| Check | Actual result |
| --- | --- |
| Environment | Windows 11 x64 (10.0.26300); .NET SDK 11.0.101; C# compiler 5.12.0-1.26569.104; runtimes 9.0.11, 10.0.16, 11.0.1; no .NET 8 runtime installed |
| Restore/build | `dotnet restore Sunmeat.Synapse.sln`; `dotnet build Sunmeat.Synapse.sln -c Release --no-restore` succeeded, 0 warnings / 0 errors; all four TFMs built |
| Formatting | `dotnet format Sunmeat.Synapse.sln --verify-no-changes --no-restore` exit 0 after applying formatting |
| GitHub Actions CI | Run [49604245160](https://github.com/sunmeat/synapse/actions/runs/49604245160) on commit a4dd026 **succeeded** for ubuntu-latest, windows-latest and macos-latest. Each leg passed format (Linux), Release build, all test projects/TFMs (net8–net11 via installed runtimes), QuickStart, README checks, pack-all and isolated package verification. An earlier run 49603697533 failed during job setup because the upload-artifact pin contained a typo; the pin was corrected to v4.6.2 `ea165f8d65b6e75b540449e92b4886f43607fa02`, download-artifact pinned to v4.3.0, and the rerun succeeded. |
| Offline tests | 115 tests/project set per TFM: core 65, provider contract 30, security 12, concurrency 4, integration 4. Passed on net9.0, net10.0, net11.0: **345 passed, 0 failed, 0 skipped**. net8.0 compiled but tests not run because runtime absent locally. Evidence: [test-matrix.txt](evidence/test-matrix.txt) |
| Coverage | Core unit-test run on net11: line 1802/2588 = **69.62%**; branch 1113/1820 = **61.15%**. Below the 90% aspiration; not inflated/excluded artificially. Evidence: [core-coverage.cobertura.xml](evidence/core-coverage.cobertura.xml) |
| Offline examples | QuickStart, StreamingChat, StructuredOutput, ToolCalling, SmartRouting, BudgetControl, Embeddings, ModelComparison, MultiProvider executed with exit 0 using synthetic clients. LocalOllama and AspNetCore exit cleanly with prerequisite instructions when env vars absent; NativeAot executed. Live examples were not run. |
| ASP.NET Core example smoke | Started locally with `SYNAPSE_DEMO_API_KEY` and loopback Kestrel: no-key POST `/ask` returned 401; valid-key POST returned 200 with the synthetic answer; `/ask/stream` returned 200 with SSE text and final `done:true` events. Server process was stopped afterward. |
| Native AOT | `examples/NativeAot` published self-contained AOT for win-x64, ran with exit 0, printed `fixture: Native AOT smoke test.` Executable: **2,939,904 bytes**. Core-only smoke; provider SDKs not AOT-verified. |
| Trimming | `examples/QuickStart` published self-contained trimmed win-x64 and ran with exit 0; output correct. Executable: **162,816 bytes**. Testing client path only; no broad provider/user-type trim claim. |
| README/funding/docs | `python scripts/check-readme.py` passes: bilingual headings/links/install commands, exact [FUNDING.yml](https://github.com/sunmeat/synapse/blob/main/.github/FUNDING.yml), EN/UK docs tree parity, local links and secret-pattern scan |
| Package build | `python scripts/pack-all.py artifacts` packed 9 nupkg + 9 snupkg from Release builds; warning-free per-project pack |
| Package validation | `python scripts/check-package.py artifacts` passes: nuspec IDs/version/license/dependencies, TFM DLL/XML docs, README/icon/notices, SourceLink portable PDBs, no local path/secret pattern, no tests/runtime leaks |
| Isolated install | Fresh temp NuGet config/cache restored all nine 1.0.0 packages **from local artifacts**, byte-equal to feed; consumer has no project references and printed `PACKAGE_SMOKE_OK` after quick start, routing, structured output, streaming, budget denial, DI, disposal and six provider HTTP fixtures |
| Benchmarks | Actual ShortRun reports in [docs/benchmarks/raw](benchmarks/raw) and summarized in [benchmarks](benchmarks.md). Wrapper direct 261.2 ns / 952 B vs routed 4,097.3 ns / 5,545 B; routing 1–1000 aliases 1.722–407.888 µs; budget 5.515 µs / 5.8 KB; schema 2.841 µs / 1.13 KB. Host-specific, noisy, not end-to-end. |
| Live spending | **Not authorized and not performed**: 0 live requests, unknown/zero provider cost (no invoice). No credentials supplied. Local Ollama was not running/configured. |

## Package artifacts (final local build)

| Package | .nupkg bytes | .snupkg bytes |
| --- | ---: | ---: |
| Sunmeat.Synapse | 448,161 | 110,363 |
| Sunmeat.Synapse.OpenAI | 50,507 | 38,018 |
| Sunmeat.Synapse.Anthropic | 38,035 | 34,680 |
| Sunmeat.Synapse.Google | 40,013 | 35,775 |
| Sunmeat.Synapse.XAI | 34,184 | 35,312 |
| Sunmeat.Synapse.Ollama | 97,482 | 45,986 |
| Sunmeat.Synapse.OpenAICompatible | 57,208 | 39,333 |
| Sunmeat.Synapse.DependencyInjection | 24,287 | 33,410 |
| Sunmeat.Synapse.Testing | 80,189 | 41,343 |

All live under `artifacts/` in the repository workspace. Core runtime dependency is only Microsoft.Extensions.AI.Abstractions 11.1.0; no provider SDK/hosting/DI is pulled by core. Packages are not signed with a NuGet Author signature and no package-ID reservation is claimed.

## Multi-stage review (roles are internal reviewers, not external certification)

| Role | Findings and fixes | Evidence / remaining risk |
| --- | --- | --- |
| Software architect | Initial single-package/provider-in-core design did not meet optional-module boundaries; split into core + provider packages; core depends only on AI abstractions; documented pipeline/ADR and explicit ownership. | Solution build, dependency check. Remaining: public surface is broad in core; no generic middleware plugin chain by design. |
| AI integration specialist | Found missing OpenAI strict hint, index ordering for embeddings, ID-less Gemini function calls, and SDK retries not actually disabled by `RetryPolicy = null`. Fixed with strict additional-property hint, index-sorted embedding adapters, local call-ID normalization and `ClientRetryPolicy(0)`; Anthropic native schema not overclaimed. | 30 provider contract tests + docs matrix. Remaining: all providers fixture-only, no live verification; vision/reasoning/Anthropic advanced metadata not fixture-tested. |
| Performance engineer | Found `ScriptedChatClient.Capture` copied the whole request list on every call (unbounded/test benchmark distortion); fixed metadata indexing and added `WithoutRequestRecording()`. Reran clean benchmarks. | Raw reports. Remaining: ShortRun noise, limited scenarios, no streaming/cache/concurrency benchmark coverage. |
| Concurrency engineer | Verified atomic budget admission under parallel calls, bounded concurrency, waiting-cancellation permit release, early stream break release, double dispose. Documented that operations must finish before client disposal. | Concurrency/budget tests. Remaining: dispose-during-active-operation not supported; ledger/rate limits are single process. |
| FinOps reviewer | Verified USD-only, conservative reservation, usage reconciliation, unknown-usage charge, per-operation cap, UTC rollover, no silent unknown→zero. Found/confirmed prices are caller-supplied and logs are not invoices. | Budget/pricing tests + benchmark. Remaining: no persistent/distributed ledger, provider invoice not capped, prices may be stale. |
| Security/privacy reviewer | Added endpoint validation, HTTPS/loopback rules, LocalOnly before cache/budget, sanitized errors, descriptor no-secret test, cache tenant isolation, strict tool approval/schema limits. Fixed retry leakage from SDK. | Security tests + package scan. Remaining: caller-supplied HttpClient/own SDK trust, no independent penetration test, no prompt DLP, local inference not inherently private. |
| Junior .NET developer | Compiled/run offline quick start and all offline examples; prerequisites show clear messages; docs cover install without keys. | Example runs. Remaining: many options/packages and long docs may overwhelm; provider live setup requires user accounts. |
| Documentation reviewer | Rewrote full EN/UK README with required support sections, 48 docs pages per language, branding/funding; removed stale single-package guide; fixed broken/corrupt translation text; checker validates parity/links/claims wording. | `check-readme.py` + manual structure review. Remaining: translation is maintainer-authored, not professional localization; some roadmap pages intentionally concise. |
| Release engineer | Added pinned-action CI, optional benchmarks/AOT/stress/live/publish workflows, pack-all + package checker and consumer harness; fixed exact FUNDING and MIT copyright; fixed an invalid upload-artifact pin after CI run 49603697533 failed at setup; symbols/SourceLink/local install pass. | Local pack/package evidence plus successful three-OS CI run 49604245160 on a4dd026. Remaining: no publication, no NuGet signing, no account-side environment/secrets configured; optional non-CI workflows not executed. |

## Remaining blockers and separate authorization

- **Publish/release:** separate maintainer authorization is required for NuGet/GitHub release. No publication occurred. `publish.yml` is a manual protected-environment template and was not executed.
- **Live verification:** providers are offline-fixture verified only. Live checks require explicit authorized spend and credentials, with a selected model and cap. No claim about account access, current pricing or model-specific behavior is made.
- **CI/platform:** `ci.yml` run 49604245160 on a4dd026 succeeded on Ubuntu, Windows and macOS, including net8–net11 test legs, examples, README, pack and isolated package checks. Optional `benchmarks.yml`, `aot.yml`, `stress-tests.yml`, `live-provider-tests.yml` and `publish.yml` were not executed in Actions. The initial CI run failed at setup due to an invalid action SHA; the corrected pin is in a4dd026 and the rerun succeeded. Linux/macOS were exercised only by CI, not manually.
- **Coverage:** 69.62% line/61.15% branch for core tests is below the 90% target; provider modules are not merged into that number. Add focused tests before making a stronger quality claim.
- **AOT/trimming:** core smoke passes on win-x64; provider SDKs, reflection-based structured/tool binding and other RIDs are not verified. No blanket suppression is used.
- **Scope:** rate limiting, distributed/persistent budgets, consensus/racing, semantic cache, RAG, MCP, rich multimodal, realtime and durable memory are roadmap, not 1.0.0.
- **Pricing/terms:** third-party licenses/terms and current prices were checked from metadata on 2026-12-15; users remain responsible for API terms, model licenses, billing and data handling. No legal/compliance guarantee.

## Reproduce locally

```powershell
dotnet restore Sunmeat.Synapse.sln
dotnet format Sunmeat.Synapse.sln --verify-no-changes --no-restore
dotnet build Sunmeat.Synapse.sln -c Release --no-restore
dotnet test tests/Sunmeat.Synapse.Tests -c Release -f net11.0 --no-build
dotnet test tests/Sunmeat.Synapse.ProviderContractTests -c Release -f net11.0 --no-build
dotnet test tests/Sunmeat.Synapse.SecurityTests -c Release -f net11.0 --no-build
dotnet test tests/Sunmeat.Synapse.ConcurrencyTests -c Release -f net11.0 --no-build
dotnet test tests/Sunmeat.Synapse.IntegrationTests -c Release -f net11.0 --no-build
python scripts/check-readme.py
python scripts/pack-all.py artifacts
python scripts/check-package.py artifacts
```

Use `bash` wrappers on Unix. For an explicitly authorized live check, configure the protected `live-provider-tests` environment, secrets, `vars.SYNAPSE_LIVE_TESTS_ENABLED=true` and dispatch `live-provider-tests.yml` with `confirm_spend=yes`; this was not done here.
