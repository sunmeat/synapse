# Benchmarks and measured overhead

Measured **2026-12-15** with BenchmarkDotNet 0.15.8, `Job=ShortRun` (3 iterations, 1 launch, 3 warmup). Environment: Windows 11 (10.0.26300.10253), 13th Gen Intel Core i5-13420H 2.10 GHz, 12 logical / 8 physical cores, .NET SDK 11.0.101, benchmark host runtime .NET 10.0.16 x64 (RyuJIT x86-64-v3). Workloads are local synthetic fixtures and measure **wrapper overhead only**, not model quality, provider latency, tokens/sec, or real account cost. Full runs are slower; ShortRun is noisy and only representative. A run from the repository root cannot find the generated benchmark project; use the benchmark project directory.

## Reproduce

```powershell
dotnet build benchmarks/Sunmeat.Synapse.Benchmarks/Sunmeat.Synapse.Benchmarks.csproj -c Release
Push-Location benchmarks/Sunmeat.Synapse.Benchmarks
try {
  dotnet run -c Release --no-build -- --filter '*WrapperBenchmarks*' --job short
  dotnet run -c Release --no-build -- --filter '*RoutingBenchmarks*' --job short
  dotnet run -c Release --no-build -- --filter '*BudgetBenchmarks*' --job short
  dotnet run -c Release --no-build -- --filter '*StructuredValidationBenchmarks*' --job short
} finally { Pop-Location }
```

Raw BenchmarkDotNet GitHub reports are stored in [docs/benchmarks/raw](benchmarks/raw). CI's `benchmarks.yml` runs the same offline subsets from the project directory and uploads `BenchmarkDotNet.Artifacts`. CPU frequency/power plan, VM scheduling, SDK and runtime version vary between hosts; do not compare these absolute numbers to another machine as a guarantee.

## Wrapper: direct fake IChatClient vs Synapse

Same `ScriptedChatClient` fixture and no network. Direct calls `IChatClient.GetResponseAsync`; Routed calls `SynapseClient.GenerateAsync` and returns `.Response`. Request recording is disabled for long-run stability (normal test doubles record calls by default).

| Method | Mean | Error | StdDev | Ratio | Allocated |
| --- | ---: | ---: | ---: | ---: | ---: |
| Direct IChatClient | 261.2 ns | 98.45 ns | 5.40 ns | 1.00 | 952 B |
| Synapse routed | 4,097.3 ns | 3,667.57 ns | 201.03 ns | 15.69 | 5,545 B |

Interpretation: the orchestration layer added about **3.8 µs** and 5.8× allocations per in-process fake call in this ShortRun (high error due only 3 iterations). This is a wrapper tax, not an end-to-end claim: real network/provider time is normally much larger. The routed path includes admission, validation, attempt/cost bookkeeping and rich result creation.

## Routing explanation

`Router.Explain` with `LocalFirst`, all registrations eligible (`Chat|Streaming`), alternating Local/Remote destinations. No inference. Measures snapshot candidate filtering/explanation and allocation growth.

| Registered aliases | Mean | Error | Allocated |
| ---: | ---: | ---: | ---: |
| 1 | 1.722 µs | 0.2022 µs | 3.07 KB |
| 5 | 3.321 µs | 1.9676 µs | 4.44 KB |
| 20 | 8.143 µs | 0.9839 µs | 9.87 KB |
| 100 | 35.253 µs | 3.4289 µs | 37.21 KB |
| 1000 | 407.888 µs | 53.6054 µs | 342.53 KB |

Explanation is linear enough for these sizes; 1000 aliases costs ~0.4 ms and ~343 KB per explanation. Routing is not in the per-token hot loop. No claim for 10k+ aliases or concurrent route hot paths.

## Budgeted call

`GenerateAsync` on a fake priced model with a local daily/request budget, manual reservation, usage and known cost. Includes plan, admission, reservation/reconciliation and response. Mean **5.515 µs**, error 1.354 µs, stddev 0.0742 µs, allocated 5.8 KB per call. The benchmark budget scope is large enough not to deny; this does not measure atomic contention or high-throughput external billing.

## Local JSON Schema validation

Small object schema (required fields, types, min/max length, enum, minimum, additionalProperties=false): mean **2.841 µs**, error 0.3472 µs, stddev 0.0190 µs, allocated 1.13 KB per validation. This is the local validator only, not provider JSON parsing or network.

## Unmeasured scenarios / limits

Not measured in this pass: cold startup, routed streaming aggregation and TTFT, SSE/NDJSON parser scaling (10–10,000 chunks), bounded cache hit/miss and eviction, single-flight, tool rounds, large structured objects/schema output/repair, batch embeddings, real concurrency contention, memory under stress, long-running throughput (LongRun), and any live provider latency/TTFT/tokens per second/cost. Benchmarks with `MemoryDiagnoser` and `InProcessEmitToolchain` produced noisy inflated numbers in an exploratory run and are not used. Only the raw reports linked above are evidence; no live spending occurred. See [release-checklist](release-checklist.md) for remaining verification gaps.
