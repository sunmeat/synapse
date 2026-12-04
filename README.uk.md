# Sunmeat.Synapse

[![Sunmeat.Synapse](https://raw.githubusercontent.com/sunmeat/synapse/main/docs/synapse.png)](https://github.com/sunmeat/synapse)

**Один API для хмарних і локальних моделей.**

Synapse об'єднує хмарні та локальні AI-моделі в одному API для .NET. Використовуйте вбудовані HTTP-адаптери або власний `IChatClient`, визначайте дозволені напрямки передавання запитів і застосовуйте бюджет на рівні програми.

[English](https://github.com/sunmeat/synapse/blob/main/README.md)

## Встановлення

Версія **1.0.0** доступна як локальний артефакт збірки для перевірки. Один пакет `Sunmeat.Synapse` містить маршрутизацію, вбудовані адаптери, інтеграцію з DI та тестові двійники.

```bash
dotnet pack src/Sunmeat.Synapse -c Release -o artifacts
dotnet add package Sunmeat.Synapse --version 1.0.0 --no-restore
dotnet restore --source /absolute/path/to/artifacts --source https://api.nuget.org/v3/index.json
```

Якщо джерело NuGet уже містить пакет, виконайте `dotnet add package Sunmeat.Synapse --version 1.0.0`. Абстракції Microsoft для AI та DI встановлюються як звичайні залежності NuGet. SDK провайдерів, шлюз і база даних не потрібні.

## Швидкий старт без мережі

```csharp
using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

using var fixture = new ScriptedChatClient((_, _, _) =>
    Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Hello from an offline fixture."))));

await using var ai = Synapse.FromChatClient(fixture);
Console.WriteLine(await ai.AskAsync("Hello!"));
```

Запустіть той самий приклад командою `dotnet run --project examples/QuickStart`. У прикладі використано тестовий двійник.

## Провайдери

| Адаптер | Текст | Потік | Ембеддинги | Перевірка |
| --- | --- | --- | --- | --- |
| OpenAI Chat Completions | Так | SSE | Явно задана модель | Офлайн-фікстури |
| Anthropic Messages | Так | SSE | — | Офлайн-фікстури |
| Gemini Developer API | Так | SSE | — | Офлайн-фікстури |
| Нативний API Ollama | Так | NDJSON | Явно задана модель | Офлайн-фікстури |
| OpenAI-сумісний | Сумісна текстова схема | Сумісний SSE | Сумісна схема ембеддингів | Загальні офлайн-фікстури |

Почніть із `Synapse.Create().UseOpenAI(alias, apiKey, model)` або використайте `UseAnthropic`, `UseGemini`, `UseOllama` чи `UseOpenAICompatible`. Для кількох псевдонімів викличте `Default(alias)`. Ідентифікатори моделей та облікові дані задавайте явно. Вбудовані адаптери не запускають і не встановлюють моделі Ollama.

## Маршрутизація та політики програми

- `Explain` показує доступні маршрути серед явно вибраних псевдонімів. `LocalOnly` і список дозволених моделей перевіряються до мережевого запиту.
- `ChatAsync` повертає вибрану модель, відповідь і спроби. Повторні спроби й резервні маршрути потрібно дозволяти явно. Для викликів інструментів і продовження запиту повтори вимкнено. Потік використовує один маршрут.
- `UsdBudget` резервує задану суму в доларах США для одночасних запитів. Якщо є лічильники токенів і ціни від програми, бюджет уточнює витрати. За невідомого використання чи переривання враховується резерв. Фактичний рахунок провайдера може перевищити резерв.
- `AskJsonAsync` розбирає й перевіряє JSON локально. `ConversationSession` зберігає обмежену історію в пам'яті, а `PromptTemplate` виконує буквальну підстановку змінних.
- Увімкніть `WithTextCache` і викликайте `AskCachedAsync` для обмеженого повторного використання точних відповідей. Програма має перевіряти ключ ізоляції клієнта.
- Для розширених можливостей провайдера передайте власний `IChatClient`. Для явного циклу інструментів використайте `ChatWithFunctionsAsync`, а для порівняння з перевіркою політики — `CompareAsync`. Метод `AsChatClient` надає інтерфейс Microsoft.Extensions.AI для маршрутизованих запитів. `AddSynapse` підтримує реєстрацію в DI.

## Сумісність та обмеження

Збірка охоплює .NET 8, 9, 10 та 11. Вбудовані адаптери обробляють текст. Нативні JSON-схеми, виклики інструментів у вбудованих адаптерах, зображення чи аудіо, окрема перевірка xAI, постійне зберігання бюджету, і перегони моделей не входять до цієї збірки. Адаптери перевірено HTTP-фікстурами. Реальні облікові записи, локальні моделі та Native AOT потребують окремої перевірки.

- [Технічний посібник](https://github.com/sunmeat/synapse/blob/main/docs/uk/guide.md)
- [Перевірки випуску](https://github.com/sunmeat/synapse/blob/main/docs/release-checklist.md)
- [Політика безпеки](https://github.com/sunmeat/synapse/blob/main/SECURITY.md)
- [Ліцензія MIT](https://github.com/sunmeat/synapse/blob/main/LICENSE)

---

## Екосистема Sunmeat

Незалежні бібліотеки .NET зі спільною філософією: простий API, модульність і відкритий код.

| Бібліотека | Призначення | NuGet / Статус |
| --- | --- | --- |
| [Sunmeat.Prism](https://github.com/sunmeat/prism) | Серіалізація та перетворення форматів | [NuGet](https://www.nuget.org/packages/Sunmeat.Prism) |
| [Sunmeat.Pulse](https://github.com/sunmeat/pulse) | Структуроване логування | [NuGet](https://www.nuget.org/packages/Sunmeat.Pulse) |
| [Sunmeat.Nexus](https://github.com/sunmeat/nexus) | HTTP-запити та взаємодія з API | [NuGet](https://www.nuget.org/packages/Sunmeat.Nexus) |
| [Sunmeat.Lens](https://github.com/sunmeat/lens) | Аналіз коду та візуалізація архітектури | [NuGet](https://www.nuget.org/packages/Sunmeat.Lens) · [Roslyn](https://www.nuget.org/packages/Sunmeat.Lens.Roslyn) · [Raster](https://www.nuget.org/packages/Sunmeat.Lens.Raster) |
| [Sunmeat.Guard](https://github.com/sunmeat/guard) | Валідація та перевірка аргументів | [NuGet](https://www.nuget.org/packages/Sunmeat.Guard) |
| [Sunmeat.Diff](https://github.com/sunmeat/diff) | Порівняння даних і патчі | [NuGet](https://www.nuget.org/packages/Sunmeat.Diff) |
| [Sunmeat.Morph](https://github.com/sunmeat/morph) | Зіставлення та перетворення об’єктів | [NuGet](https://www.nuget.org/packages/Sunmeat.Morph) |
| [Sunmeat.Forge](https://github.com/sunmeat/forge) | Синтетичні та тестові дані | [NuGet](https://www.nuget.org/packages/Sunmeat.Forge) |
| [Sunmeat.Signal](https://github.com/sunmeat/signal) | Багатоканальні сповіщення | [NuGet](https://www.nuget.org/packages/Sunmeat.Signal) · [Extensions.DependencyInjection](https://www.nuget.org/packages/Sunmeat.Signal.Extensions.DependencyInjection) |
| [Sunmeat.Vault](https://github.com/sunmeat/vault) | Криптографія та зберігання секретів | [NuGet](https://www.nuget.org/packages/Sunmeat.Vault) |
| [Sunmeat.Portal](https://github.com/sunmeat/portal) | Файлові системи, сховища та резервні копії | [NuGet](https://www.nuget.org/packages/Sunmeat.Portal/) |
| [Sunmeat.Scribe](https://github.com/sunmeat/scribe) | Створення та обробка документів | У розробці |
| [Sunmeat.Flux](https://github.com/sunmeat/flux) | Внутрішньопроцесний Mediator, CQRS та Event Bus | У розробці |
| [Sunmeat.Synapse](https://github.com/sunmeat/synapse) **(цей проєкт)** | Єдиний API для ШІ та маршрутизація моделей | У розробці |

[Усі опубліковані пакети](https://www.nuget.org/profiles/sunmeat) · [Сайт екосистеми](https://sunmeat.dev/)

---

## ❤️ Підтримайте проєкт

Добровільна підтримка допомагає фінансувати розробку, тестування, документацію та нові відкриті бібліотеки .NET.

[![Підтримати розробку](https://img.shields.io/badge/Support_development-EA4AAA?style=for-the-badge&logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)
[![Patreon](https://img.shields.io/badge/Patreon-000000?style=for-the-badge&logo=patreon&logoColor=white)](https://www.patreon.com/sunmeat)
[![Monobank](https://img.shields.io/badge/Monobank-181717?style=for-the-badge&logoColor=white)](https://send.monobank.ua/2YRyvEGWAn)
[![Зірка на GitHub](https://img.shields.io/badge/Star_on_GitHub-181717?style=for-the-badge&logo=github&logoColor=white)](https://github.com/sunmeat/synapse)
[![Сайт розробника](https://img.shields.io/badge/sunmeat.dev-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://sunmeat.dev/)

---

**Створено з допитливістю. Відкрито для спільноти.**

Copyright © 2026 Oleksandr Zahoruiko · [sunmeat.dev](https://sunmeat.dev/)
