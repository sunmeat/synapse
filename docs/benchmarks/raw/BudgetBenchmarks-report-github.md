```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
13th Gen Intel Core i5-13420H 2.10GHz, 1 CPU, 12 logical and 8 physical cores
.NET SDK 11.0.101
  [Host]   : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3
  ShortRun : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3

Job=ShortRun  IterationCount=3  LaunchCount=1  
WarmupCount=3  

```
| Method       | Mean     | Error    | StdDev    | Gen0   | Allocated |
|------------- |---------:|---------:|----------:|-------:|----------:|
| BudgetedCall | 5.515 μs | 1.354 μs | 0.0742 μs | 0.9460 |    5.8 KB |
