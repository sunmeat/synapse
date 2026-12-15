```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
13th Gen Intel Core i5-13420H 2.10GHz, 1 CPU, 12 logical and 8 physical cores
.NET SDK 11.0.101
  [Host]   : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3
  ShortRun : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3

Job=ShortRun  IterationCount=3  LaunchCount=1  
WarmupCount=3  

```
| Method | Mean       | Error       | StdDev    | Ratio | RatioSD | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------- |-----------:|------------:|----------:|------:|--------:|-------:|-------:|----------:|------------:|
| Direct |   261.2 ns |    98.45 ns |   5.40 ns |  1.00 |    0.03 | 0.1516 |      - |     952 B |        1.00 |
| Routed | 4,097.3 ns | 3,667.57 ns | 201.03 ns | 15.69 |    0.72 | 0.8812 | 0.0038 |    5545 B |        5.82 |
