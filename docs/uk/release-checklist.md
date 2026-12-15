# Чекліст релізу 1.0.0

Статус на **2026-12-15**: робоча збірка для рев’ю в репозиторії, **не опублікована** й **не готова до production-заяв**. Жодного NuGet push, GitHub release, зміни секретів/білінгу чи платного provider-виклику не було. Версія — рівно 1.0.0. Це локальні докази й докази GitHub Actions CI, не заяви про публікацію.

## Перевірені докази

| Перевірка | Фактичний результат |
| --- | --- |
| Середовище | Windows 11 x64 (10.0.26300); .NET SDK 11.0.101; C# compiler 5.12.0-1.26569.104; runtimes 9.0.11, 10.0.16, 11.0.1; .NET 8 runtime відсутній |
| Restore/build | `dotnet restore Sunmeat.Synapse.sln`; `dotnet build Sunmeat.Synapse.sln -c Release --no-restore` — 0 warnings / 0 errors; усі 4 TFM збудовані |
| Форматування | `dotnet format Sunmeat.Synapse.sln --verify-no-changes --no-restore` exit 0 після застосування форматування |
| GitHub Actions CI | Run [49604245160](https://github.com/sunmeat/synapse/actions/runs/49604245160) на коміті a4dd026 **успішний** для ubuntu-latest, windows-latest і macos-latest. Кожна гілка пройшла format (Linux), Release build, усі test projects/TFM (net8–net11 із встановленими runtime), QuickStart, README, pack-all та ізольовану перевірку пакетів. Попередній run 49603697533 впав на setup через друкарську помилку в upload-artifact pin; pin виправлено на v4.6.2 `ea165f8d65b6e75b540449e92b4886f43607fa02`, download-artifact прикріплено до v4.3.0, повторний run успішний. |
| Офлайн-тести | 115 тестів/набір на TFM: core 65, provider contract 30, security 12, concurrency 4, integration 4. Пройдено net9.0, net10.0, net11.0: **345 passed, 0 failed, 0 skipped**. net8.0 скомпільовано, але runtime локально відсутній. Доказ: [test-matrix.txt](evidence/test-matrix.txt) |
| Покриття | Core unit-тести net11: line 1802/2588 = **69.62%**; branch 1113/1820 = **61.15%**. Нижче цілі 90%; без штучного виключення. Доказ: [core-coverage.cobertura.xml](evidence/core-coverage.cobertura.xml) |
| Офлайн-приклади | QuickStart, StreamingChat, StructuredOutput, ToolCalling, SmartRouting, BudgetControl, Embeddings, ModelComparison, MultiProvider виконано з exit 0 на синтетичних клієнтах. LocalOllama/AspNetCore завершуються інструкцією без env; NativeAot виконано. Живі приклади не запускалися. |
| ASP.NET Core example smoke | Локально запущено з `SYNAPSE_DEMO_API_KEY` і loopback Kestrel: POST `/ask` без ключа → 401; з валідним ключем → 200 із синтетичною відповіддю; `/ask/stream` → 200 з SSE-текстом і фінальною подією `done:true`. Процес сервера зупинено. |
| Native AOT | `examples/NativeAot` self-contained AOT win-x64 опубліковано й запущено, exit 0: `fixture: Native AOT smoke test.` Виконуваний файл: **2,939,904 bytes**. Лише core smoke; SDK постачальників не AOT-перевірені. |
| Trimming | `examples/QuickStart` self-contained trimmed win-x64 опубліковано й запущено, exit 0. Виконуваний файл: **162,816 bytes**. Лише шлях Testing-клієнта; без широких заяв для provider/користувацьких типів. |
| README/funding/docs | `python scripts/check-readme.py` проходить: двомовні заголовки/посилання/команди, точний FUNDING.yml, паритет docs EN/UK, локальні посилання, secret-pattern scan |
| Збірка пакетів | `python scripts/pack-all.py artifacts` — 9 nupkg + 9 snupkg із Release; pack без попереджень |
| Валідація пакетів | `python scripts/check-package.py artifacts`: nuspec ID/version/license/dependencies, TFM DLL/XML, README/icon/notices, SourceLink PDB, відсутність local path/secret, tests/runtime |
| Ізольоване встановлення | Новий temp NuGet config/cache відновив 9 пакетів 1.0.0 **з локальних artifacts**, байт-у-байт; consumer без project refs вивів `PACKAGE_SMOKE_OK` після quick start, routing, structured, streaming, budget denial, DI, dispose і шести провайдерських HTTP-фікстур |
| Бенчмарки | Сирі [docs/benchmarks/raw](benchmarks/raw), підсумок у [benchmarks](benchmarks.md). Direct 261.2 ns / 952 B vs Routed 4 097.3 ns / 5 545 B; routing 1–1000 = 1.722–407.888 µs; budget 5.515 µs / 5.8 KB; schema 2.841 µs / 1.13 KB. Host-specific, не end-to-end. |
| Живі витрати | **Не авторизовано й не виконано**: 0 живих запитів, provider cost невідома (без рахунку). Облікові дані не надані. Локальна Ollama не запускалася. |

## Артефакти (фінальна локальна збірка)

| Пакет | .nupkg байт | .snupkg байт |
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

Усі — в `artifacts/`. Core runtime-залежність лише Microsoft.Extensions.AI.Abstractions 11.1.0; жодного provider SDK/hosting/DI. Пакети не мають NuGet Author signature; резервування ID не заявлене.

## Багатоетапне рев’ю (внутрішні ролі, не зовнішня сертифікація)

| Роль | Знайдено й виправлено | Доказ / залишковий ризик |
| --- | --- | --- |
| Архітектор | Початковий один пакет із провайдерами в core не відповідав межам; розділено на core + provider packages; core залежить лише від AI abstractions; pipeline/ADR й ownership документовані. | Build + dependency check. Залишок: широка публічна поверхня core; generic plugin chain свідомо відсутній. |
| AI integration | Знайдено відсутній OpenAI strict hint, порядок embeddings за index, Gemini functionCall без ID і те, що `RetryPolicy=null` не вимикає повтори SDK. Виправлено strict hint, index-sorted адаптери, локальні call IDs, `ClientRetryPolicy(0)`; Anthropic native schema не переоцінено. | 30 provider contract тестів + матриця. Залишок: лише фікстури, без live; vision/reasoning/розширені Anthropic metadata не тестовано. |
| Performance | `ScriptedChatClient.Capture` копіював увесь request list на кожен виклик; виправлено індексацію й додано `WithoutRequestRecording()`, бенчмарки перезапущено. | Raw reports. Залишок: ShortRun шум, обмежені сценарії, без streaming/cache/concurrency benchmark. |
| Concurrency | Перевірено атомарний budget admission, bounded concurrency, звільнення дозволу при скасуванні в черзі, early stream break, double dispose. Задокументовано завершення операцій до dispose клієнта. | Concurrency/budget тести. Залишок: dispose під час активної операції не підтримується; ledger/rate limits — один процес. |
| FinOps | Перевірено USD-only, консервативну резервацію, звірку usage, списання за невідомого usage, operation cap, UTC rollover, no unknown→zero. Ціни надає застосунок; логи — не рахунок. | Budget/pricing тести + benchmark. Залишок: немає persistent/distributed ledger; invoice не обмежується; ціни можуть застаріти. |
| Security/privacy | Endpoint validation, HTTPS/loopback, LocalOnly до cache/budget, sanitized errors, no-secret descriptor, tenant cache isolation, strict tool approval/schema. Виправлено приховані повтори SDK. | Security tests + package scan. Залишок: довіра до наданого HttpClient/SDK, без незалежного pentest, немає prompt DLP; локальний inference не автоматично приватний. |
| Junior .NET | Скомпільовано/запущено quick start і всі офлайн-приклади; зрозумілі повідомлення про env; docs без ключів. | Example runs. Залишок: багато опцій/пакетів і довга документація; live потребує акаунтів. |
| Documentation | Переписано EN/UK README із mandatory support, 48 docs-сторінок на мову, брендинг/funding; прибрано старий guide; виправлено битий текст; checker перевіряє паритет/посилання. | `check-readme.py` + ручна структура. Залишок: переклад не професійна локалізація; частина roadmap-сторінок коротка. |
| Release engineer | Додано CI з pinned actions, optional benchmarks/AOT/stress/live/publish, pack-all/package checker/consumer; виправлено FUNDING і MIT copyright; виправлено некоректний upload-artifact pin після падіння CI run 49603697533 на setup; symbols/SourceLink/local install працюють. | Локальні докази + успішний три-ОС CI run 49604245160 на a4dd026. Залишок: публікації немає, NuGet signing і account-side env/secrets не налаштовані; optional non-CI workflows не виконувалися. |

## Залишкові блокери й окремі дозволи

- **Публікація:** потрібен окремий дозвіл на NuGet/GitHub release. Публікації не було. `publish.yml` — ручний шаблон із protected environment, не запускався.
- **Жива перевірка:** провайдери лише fixture-verified. Потрібні явно авторизовані витрати й credentials, вибрана модель і ліміт. Заяв про доступ акаунта, актуальні ціни чи поведінку моделі немає.
- **CI/платформи:** `ci.yml` run 49604245160 на a4dd026 успішний на Ubuntu, Windows і macOS, включно з тестами net8–net11, прикладами, README, pack та ізольованою перевіркою пакетів. Optional `benchmarks.yml`, `aot.yml`, `stress-tests.yml`, `live-provider-tests.yml` і `publish.yml` в Actions не виконувалися. Початковий CI run впав на setup через некоректний action SHA; виправлений pin у a4dd026, повторний run успішний. Linux/macOS перевірені лише CI, не вручну.
- **Покриття:** 69.62% line / 61.15% branch ядра нижче цілі 90%; провайдери не додані в цю цифру. Потрібні додаткові тести для сильнішої заяви.
- **AOT/trimming:** core smoke проходить на win-x64; SDK постачальників, reflection-based structured/tool binding та інші RID не перевірені. Глобального suppression немає.
- **Обсяг:** rate limiting, distributed/persistent бюджети, consensus/racing, semantic cache, RAG, MCP, rich multimodal, realtime і durable memory — roadmap, не 1.0.0.
- **Ціни/умови:** ліцензії/умови й ціни перевірялися з metadata на 2026-12-15; користувач відповідає за API terms, ліцензії моделей, білінг і дані. Юридичних/compliance гарантій немає.

## Відтворення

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

На Unix — bash-обгортки. Для явно дозволеної живої перевірки налаштуйте protected environment `live-provider-tests`, secrets, `vars.SYNAPSE_LIVE_TESTS_ENABLED=true` і запустіть `live-provider-tests.yml` із `confirm_spend=yes`; тут це не робилося.
