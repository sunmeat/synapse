# Бенчмарки й виміряні накладні витрати

Виміряно **2026-12-15** через BenchmarkDotNet 0.15.8, `Job=ShortRun` (3 ітерації, 1 запуск, 3 прогріви). Середовище: Windows 11 (10.0.26300.10253), Intel Core i5-13420H 2.10 ГГц, 12 логічних / 8 фізичних ядер, .NET SDK 11.0.101, runtime хоста .NET 10.0.16 x64 (RyuJIT x86-64-v3). Навантаження — локальні синтетичні фікстури й вимірюють **лише накладні витрати обгортки**, не якість моделі, затримку постачальника, токени/с або реальну вартість. ShortRun шумний; числа репрезентативні для цього хоста. Запуск із кореня репозиторію не знаходить згенерований benchmark-проєкт; працюйте з теки бенчмарку.

## Відтворення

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

Сирі GitHub-звіти BenchmarkDotNet збережено в [docs/benchmarks/raw](benchmarks/raw). CI `benchmarks.yml` запускає ті самі офлайн-підмножини з теки проєкту й завантажує артефакти. Частота CPU, power plan, планування VM, SDK/runtime відрізняються між хостами; не сприймайте абсолютні числа іншої машини як гарантію.

## Обгортка: прямий fake IChatClient vs Synapse

Той самий `ScriptedChatClient`, без мережі. Direct викликає `IChatClient.GetResponseAsync`; Routed — `SynapseClient.GenerateAsync` і повертає `.Response`. Запис запитів вимкнений для стабільності довгих прогонів (типово тестові дублери записують виклики).

| Метод | Середнє | Error | StdDev | Ratio | Allocated |
| --- | ---: | ---: | ---: | ---: | ---: |
| Direct IChatClient | 261.2 ns | 98.45 ns | 5.40 ns | 1.00 | 952 B |
| Synapse routed | 4 097.3 ns | 3 667.57 ns | 201.03 ns | 15.69 | 5 545 B |

Інтерпретація: оркестрація додала приблизно **3.8 µs** і 5.8× алокацій на fake-виклик у цьому ShortRun (велика похибка через 3 ітерації). Це податок обгортки, не end-to-end заява: реальний час мережі/постачальника зазвичай значно більший. Маршрут включає допуск, валідацію, облік спроб/вартості й створення багатого результату.

## Пояснення маршруту

`Router.Explain` з `LocalFirst`, усі реєстрації придатні (`Chat|Streaming`), Local/Remote чергуються. Без inference. Вимірює фільтрацію кандидатів і зростання алокацій.

| Псевдонімів | Середнє | Error | Allocated |
| ---: | ---: | ---: | ---: |
| 1 | 1.722 µs | 0.2022 µs | 3.07 KB |
| 5 | 3.321 µs | 1.9676 µs | 4.44 KB |
| 20 | 8.143 µs | 0.9839 µs | 9.87 KB |
| 100 | 35.253 µs | 3.4289 µs | 37.21 KB |
| 1000 | 407.888 µs | 53.6054 µs | 342.53 KB |

Для цих розмірів приблизно лінійно; 1000 псевдонімів коштують ~0.4 мс і ~343 KB на пояснення. Маршрутизація не в per-token гарячому циклі. Заяв для 10k+ немає.

## Бюджетний виклик

`GenerateAsync` на fake-моделі з бюджетом дня/запиту, ручною резервацією, usage і відомою вартістю. Уключає планування, допуск, резервацію/звірку та response. Середнє **5.515 µs**, error 1.354 µs, stddev 0.0742 µs, allocated 5.8 KB. Ліміт достатній, щоб не відмовляти; це не вимір атомарної конкуренції або зовнішнього білінгу.

## Локальна валідація JSON Schema

Мала об’єктна схема (required, типи, min/max length, enum, minimum, additionalProperties=false): середнє **2.841 µs**, error 0.3472 µs, stddev 0.0190 µs, allocated 1.13 KB. Лише локальний валідатор, не парсинг JSON постачальника/мережа.

## Не виміряно / обмеження

Не вимірювались: холодний старт, агрегація streaming/TTFT, масштабування SSE/NDJSON (10–10 000 чанків), cache hit/miss/eviction, single-flight, tool-раунди, великі structured-об’єкти/repair, batch embeddings, конкурентний contention, довготривалий throughput (LongRun) і будь-яка жива затримка/токени за секунду/вартість. Прогін із `MemoryDiagnoser` + `InProcessEmitToolchain` дав шумні завищені числа й не використаний. Лише raw-звіти вище є доказом; живих витрат не було. Див. [чекліст релізу](release-checklist.md).
