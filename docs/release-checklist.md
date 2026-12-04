# 1.0.0 engineering review

Status as of 4 December 2026: package available for review. General release remains blocked on the gaps listed below.

| Review | Evidence | Remaining work or risk |
| --- | --- | --- |
| Architecture | One packable project and one assembly per target. Application-facing Microsoft AI contracts and transport isolated by file. | Provider configuration is explicit and validated offline. The public API still needs compatibility baselines before publication. |
| AI integration | Offline HTTP fixtures cover text, Unicode, auth headers and streaming on five profiles, and ordered embeddings on OpenAI and Ollama. | No live provider calls, model downloads, model entitlement or dedicated xAI verification. Built-in adapters use direct protocol mappings. |
| Performance | BenchmarkDotNet ShortRun compares direct and routed calls with the same test double on .NET 11 x64. | Local in-process means were about 0.51 µs direct and 2.31 µs routed, with 560 B and 2,080 B allocated. Short/noisy sample; not a network or production benchmark. |
| Concurrency | Tests cover atomic admission, shared ownership, cancellation, session isolation and partial-stream failure. | Complete active operations before disposing. High-load and hostile-network soak remain unmeasured. |
| FinOps | Caller supplies USD prices and reservations. Tests cover exact reconciliation, unknown usage and a competing reservation. | Logs are not billing records. No durable or distributed ledger, pricing catalog or provider invoice ceiling. |
| Security | Endpoint validation, disabled automatic redirects, bounded response data, sanitized provider HTTP failures and explicit tool permissions. | Trust custom clients and transports. The application must enforce endpoint allowlists, tenant boundaries and tool argument validation. |
| Developer experience | Compiled and executed offline example. Dedicated consumer installs the local package and checks routing, streaming, JSON, DI, budget and an Ollama fixture. | Caller supplies cloud keys or starts Ollama when opting into real inference. |
| Documentation | EN/UK README and guide, package icon and MIT metadata, shared examples and funding checks. | Feature matrix marks fixture coverage, and release infrastructure does not publish to NuGet. |
| Release verification | SDK 11.0.100 on Linux. 22 tests passed on each of .NET 8, 9, 10 and 11. Coverage was approximately 84.0% lines and 64.7% branches on each target. The offline QuickStart also published and ran as a .NET 10 Native AOT executable on Linux x64. Separate symbol package with portable Source Link PDBs. | Windows and macOS are configured in CI. Only supported smoke paths substantiate platform-specific claims. |

## Open release gates

- Provider-native JSON schema enforcement and provider-native function calls. The library offers local JSON validation and a bounded function loop for custom Microsoft AI clients.
- Exact response caching with verified isolation; embeddings and tool verification beyond the current fixtures.
- Live compatibility, larger concurrency and transport stress scenarios, and broader trim/AOT verification.
- Verified workflow results on the configured OS matrix and explicit release authorization.

## Reproduce the package and benchmark

```bash
dotnet pack -c Release -o artifacts
bash scripts/check-package.sh artifacts
dotnet run -c Release --project benchmarks/Sunmeat.Synapse.Benchmarks -- --filter '*WrapperBenchmarks*' --job short --inProcess
```

There is one installable `artifacts/Sunmeat.Synapse.1.0.0.nupkg` and one accompanying `artifacts/Sunmeat.Synapse.1.0.0.snupkg`. The consumer uses source mapping and verifies byte-for-byte that the installed package came from the local feed. No paid API requests were made.
