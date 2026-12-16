![Логотип Sunmeat.Synapse](https://raw.githubusercontent.com/sunmeat/synapse/main/docs/synapse.png)

# Sunmeat.Synapse

**Один API. Увесь інтелект.**

Synapse — сучасна модульна бібліотека інтеграції штучного інтелекту для .NET. Підключайте хмарні й локальні моделі, отримуйте потокові відповіді, витягуйте структуровані дані, маршрутизуйте запити й контролюйте орієнтовні витрати через єдиний API. Бібліотека сумісна з Microsoft.Extensions.AI та не приховує відмінностей між постачальниками.

Без обов'язкового впровадження залежностей. Без обов'язкового шлюзу. Без прихованих платних запитів. Ліцензія MIT. Зовнішні AI-сервіси можуть стягувати плату за використання.

[![NuGet](https://img.shields.io/badge/NuGet-1.0.0_local_review_build-blue)](https://github.com/sunmeat/synapse/blob/main/artifacts/Sunmeat.Synapse.1.0.0.nupkg)
[![CI](https://github.com/sunmeat/synapse/actions/workflows/ci.yml/badge.svg)](https://github.com/sunmeat/synapse/actions/workflows/ci.yml)
[![MIT](https://img.shields.io/badge/license-MIT-blue)](https://github.com/sunmeat/synapse/blob/main/LICENSE)
[![.NET build](https://img.shields.io/badge/.NET-8%20%7C%209%20%7C%2010%20%7C%2011-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Support development](https://img.shields.io/badge/Support_development-EA4AAA?logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)

[English](https://github.com/sunmeat/synapse/blob/main/README.md)

> **Статус:** 1.0.0 — збірка для перевірки в репозиторії. Вона **не опублікована в NuGet**, GitHub release не створювався. Адаптери постачальників перевірені офлайн-фікстурами; доступ до живих акаунтів і витрати не авторизовані. Матриця доказів — у [сумісності](https://github.com/sunmeat/synapse/blob/main/docs/uk/compatibility.md).

## Чому Synapse

- **Один невеликий API над реальними контрактами.** `AskAsync`, `GenerateAsync`, `StreamAsync`, типізовані структуровані відповіді, embeddings, інструменти й сесії використовують `IChatClient`, `ChatMessage`, `ChatResponse` і вміст викликів інструментів із Microsoft.Extensions.AI.
- **Моделі — це явні псевдоніми.** Псевдонім визначає постачальника, кінцеву точку, модель/розгортання, прив’язку облікових даних і заявлені можливості. Перемикання — вибір для окремого запиту, а не глобальна зміна.
- **Маршрутизацію можна перевірити.** Фільтри кандидатів і порядок переваг детерміновані. `Router.Explain` не виконує inference і повертає причини відхилення.
- **Політика до витрат.** Локальна політика, обмежена конкурентність, схвалення інструментів і атомарний локальний журнал бюджету в USD діють до запиту до постачальника.
- **Чесні результати.** Відсутній облік токенів лишається `null`, невідома вартість — невідомою, відмова або неповна відповідь не стає успішним порожнім рядком, а частковий потік ніколи не склеюється з іншою моделлю.
- **Офлайн за замовчуванням.** Набір тестових дублерів і HTTP-фікстури постачальників не потребують API-ключів чи мережі.

## Встановлення

Один пакет містить ядро, усі адаптери постачальників, DI-хелпер і тестовий toolkit. Після публікації встановлення виконується однією командою:

```shell
dotnet add package Sunmeat.Synapse
```

До окремого дозволу на публікацію зберіть і використовуйте локальний feed із кореня репозиторію:

```powershell
dotnet restore Sunmeat.Synapse.sln
dotnet build Sunmeat.Synapse.sln -c Release --no-restore
python scripts/pack-all.py artifacts
dotnet add package Sunmeat.Synapse --version 1.0.0 --source ./artifacts
```

**Окремих NuGet-залежностей `Sunmeat.Synapse.*` немає.** Один пакет містить усі дев’ять DLL модулів і їхню XML-документацію; SDK постачальників, `Microsoft.Extensions.AI.Abstractions` й необов’язкові DI abstractions є сторонніми транзитивними залежностями. Простори імен на кшталт `Sunmeat.Synapse.OpenAI` лишаються для сумісності API.

## Офлайн-швидкий старт

Це скомпільований [приклад QuickStart](https://github.com/sunmeat/synapse/blob/main/examples/QuickStart/Program.cs). `ScriptedChatClient` вочевидь є тестовим дублером і ніколи не звертається до моделі.

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

var fake = new ScriptedChatClient().Respond("SOLID is five design principles for manageable code.");
await using var ai = Synapse.FromChatClient(fake, ownsClient: true);
Console.WriteLine(await ai.AskAsync("Explain SOLID in simple terms."));
```

Запуск: `dotnet run --project examples/QuickStart -c Release`. Не потрібні API-ключ, акаунт, DI-контейнер, шлюз або мережа.

## Налаштування постачальника

Конфігурація локальна й явна. `Build()` перевіряє псевдоніми та можливості без звернення до постачальника. Змінні середовища в прикладах читає лише код застосунку; Synapse не сканує їх автоматично.

### OpenAI (Chat Completions через офіційний SDK)

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.OpenAI;

var key = Environment.GetEnvironmentVariable("OPENAI_API_KEY")
    ?? throw new InvalidOperationException("OPENAI_API_KEY is missing.");
var model = Environment.GetEnvironmentVariable("OPENAI_MODEL")
    ?? throw new InvalidOperationException("OPENAI_MODEL is missing.");

await using var ai = Synapse.Create()
    .UseOpenAI("primary", key, model)
    .Default("primary")
    .Build();

Console.WriteLine(await ai.AskAsync("Explain SOLID in simple terms."));
```

Це живий хмарний запит, який може коштувати грошей. Передайте ID моделі, доступної вашому акаунту; жодна майбутня чи типова платна модель не передбачається.

### Anthropic, Gemini і нативний Ollama

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Anthropic;
using Sunmeat.Synapse.Google;
using Sunmeat.Synapse.Ollama;

await using var ai = Synapse.Create()
    .UseAnthropic("claude", anthropicKey, claudeModel)
    .UseGemini("gemini", geminiKey, geminiModel)
    .UseOllama("local", new Uri("http://localhost:11434"), localModel)
    .Default("local")
    .Build();
```

Пакет Ollama працює з нативними `/api/chat`, `/api/embed` і NDJSON. Запустіть сервер і встановіть модель окремо; Synapse ніколи не завантажує ваги, не запускає сервер і не відкриває listener. Лише loopback-кінцеві точки класифікуються як `Local`; віддалена HTTPS Ollama — `Remote`.

`UseOpenAICompatible(alias, endpoint, model, options)` призначений для перевіреної підмножини Chat Completions. Потрібна повна база API (наприклад `http://localhost:1234/v1`); другий `/v1` не додається, а можливості за замовчуванням обережні: chat, streaming і usage reporting. Див. [OpenAI-сумісні профілі](https://github.com/sunmeat/synapse/blob/main/docs/uk/providers/openai-compatible.md).

`Sunmeat.Synapse.XAI` реєструє явну модель xAI через спільний сумісний транспорт із типовою кінцевою точкою `https://api.x.ai/v1`. Профіль перевірений лише фікстурами; доступ до акаунта й можливості моделі слід перевіряти окремо.

## Використання наявного IChatClient

```csharp
using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

var fake = new ScriptedChatClient().Respond("Hello from the test model.");
await using var ai = Synapse.FromChatClient(fake, ownsClient: true);
var answer = await ai.AskAsync("Hello");
```

`FromChatClient` створює один обережний псевдонім `default`. Для явних можливостей, локальності, володіння й embeddings зареєструйте дескриптор через `UseChatClient`:

```csharp
var descriptor = new ModelDescriptor("local", "my-provider", "my-model", ModelDestination.Local,
    ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.Tools);

var builder = Synapse.Create().UseChatClient(descriptor, chatClient, ownsClient: false);
```

Наданий клієнт звільняється лише за явно вказаного володіння. `SynapseClient` сам реалізує `IChatClient`; `AsChatClient(options)` повертає неволодіюче подання. Поведінка `GetService` обмежена типами адаптера/власника й описана в [сумісності з Microsoft.Extensions.AI](https://github.com/sunmeat/synapse/blob/main/docs/uk/microsoft-extensions-ai.md).

## Чат і потокове отримання

```csharp
var result = await ai.GenerateAsync([
    new ChatMessage(ChatRole.System, "You are a concise C# tutor."),
    new ChatMessage(ChatRole.User, "Explain interfaces.")
]);

Console.WriteLine($"{result.Text} — status {result.Status}, cost {result.Cost.Amount?.ToString("0.######") ?? "unknown"}");
```

`GenerateAsync` повертає багатий незмінний результат: вибраний псевдонім, фактичний ID моделі, спроби, nullable-облік токенів, орієнтовну вартість, затримку, попередження й об’єкти Microsoft. `AskAsync` повертає лише повну успішну текстову відповідь і кидає помилку для відмови, блокування вмісту або неповної відповіді. Він не стискає ці стани до порожнього рядка.

```csharp
await foreach (var update in ai.StreamAsync("Write a short C# example."))
{
    if (update.TextDelta is { } text)
    {
        Console.Write(text);
    }

    if (update.IsFinal)
    {
        Console.WriteLine($"\nstatus={update.Status}, tokens={update.Usage?.OutputTokens}");
    }
}
```

Потоки ліниві, одно-маршрутні й ніколи не повторюються та не перемикаються на резерв. Якщо постачальник помиляється після видимого виводу, enumerator кидає `SynapseException` з `PartialStream`; споживач зберігає вже отримане. Облік токенів може лишитися невідомим. Див. [потокове отримання](https://github.com/sunmeat/synapse/blob/main/docs/uk/streaming.md).

## Структурована відповідь

```csharp
public sealed record Product(string Name, decimal Price, string Currency);

var product = await ai.AskAsync<Product>("Extract the product from: Notebook, 12.50 EUR.");
```

Типово діє суворе нативне примусове застосування JSON Schema. Якщо модель не заявляє `NativeJsonSchema`, виклик завершується `CapabilityUnsupported` до мережевого запиту. Можна явно дозволити зниження:

```csharp
var result = await ai.GenerateStructuredAsync<Product>("Extract the product.",
    new SynapseRequestOptions
    {
        StructuredOutput = new StructuredOutputOptions
        {
            Mode = StructuredOutputMode.NativeSchema,
            AllowFallback = true,
            RepairAttempts = 1
        }
    });
```

`AllowFallback` може вибрати `JsonMode`, потім `PromptOnly`, і записує попередження та фактичний режим у відповідь. Спроби виправлення — нові, окремо обліковані в бюджеті виклики. Кожне значення розбирається з обмеженою глибиною та перевіряється за схемою до десеріалізації. Відмова, блокування, неповна відповідь, некоректний JSON і порушення схеми мають різні типізовані помилки. Для serialization без reflection надайте `JsonSerializerOptions` із source-generated resolver або перевантаження `JsonTypeInfo<T>`. Див. [структурована відповідь](https://github.com/sunmeat/synapse/blob/main/docs/uk/structured-output.md).

## Виклик інструментів

Ручний режим надсилає оголошення й повертає виклики моделі без виконання:

```csharp
var tools = new[] { AIFunctionFactory.Create(GetOrderStatusAsync) };
var result = await ai.GenerateAsync("What is the order status?", new SynapseRequestOptions
{
    Tools = tools,
    ToolExecution = ToolExecutionMode.Manual
});
```

Автоматичне виконання вмикається явно, використовує allowlist і вимагає callback схвалення. `Arguments` перевіряються за JSON Schema функції до схвалення; дублікати ID викликів, недозволені функції, некоректні виклики, перевищення раундів/викликів/розміру результату призводять до закритої відмови. Жоден інструмент не викликається двічі, а раунди інструментів не повторюються і не перемикаються на резерв.

```csharp
var result = await ai.GenerateAsync("What is the order status?", new SynapseRequestOptions
{
    Tools = [AIFunctionFactory.Create(GetOrderStatusAsync)],
    ToolExecution = ToolExecutionMode.Auto,
    MaxToolRounds = 3,
    ApproveToolCall = (request, _) => ValueTask.FromResult(IsAuthorized(request.Function.Name))
});
```

Ніколи не дозувайте дії за твердженням моделі замість ідентичності й політики викликача. Не поєднуйте автоматичний режим із наданим клієнтом, який уже сам виконує функції. Див. [виклик інструментів](https://github.com/sunmeat/synapse/blob/main/docs/uk/tool-calling.md).

## Embeddings

```csharp
var result = await ai.EmbedAsync(["cloud", "local"], new SynapseRequestOptions { Model = "embed" });
var similarity = EmbeddingMath.CosineSimilarity(result[0].Vector.Span, result[1].Vector.Span);
```

Embeddings використовують окремо заявлену можливість і `EmbeddingPrice`; модель embeddings ніколи не виводиться з чат-моделі. Шляхи OpenAI та нативного Ollama перевірені фікстурами й зберігають порядок пакета за індексом. Адаптери Anthropic і Gemini не заявляють embeddings там, де налаштований адаптер/профіль їх не надає. Ніколи не змішуйте вектори різних моделей, ревізій або розмірностей. Див. [embeddings](https://github.com/sunmeat/synapse/blob/main/docs/uk/embeddings.md).

## Можливості моделей

```csharp
var capabilities = ai.Models.Get("primary").Capabilities;
var candidates = ai.Models.Find(new ModelRequirements
{
    Streaming = true,
    Tools = true,
    DataPolicy = DataPolicy.LocalOnly
});
```

`ModelCapabilities` охоплює чат, streaming, tools, JSON mode, нативну JSON Schema, vision, embeddings, reasoning, ролі повідомлень і usage reporting. Стани можливостей: `Supported`, `Unsupported`, `Unknown`, `Experimental`; вимогу задовольняють лише явно підтримувані прапорці. Типові значення адаптера описують, що адаптер може перекласти, а не обіцянку, що кожна модель приймає кожну функцію. Звужуйте можливості або встановлюйте обмеження контексту/виводу в реєстрації. Див. [моделі та можливості](https://github.com/sunmeat/synapse/blob/main/docs/uk/models-and-capabilities.md).

## Маршрутизація та резервний постачальник

```csharp
await using var routed = Synapse.Create()
    .UseChatClient(openAiDescriptor, openAiClient)
    .UseChatClient(localDescriptor, localClient)
    .Default("cloud")
    .Routing(routing => routing.Prefer("local").Then("cloud"))
    .Build();

var explanation = routed.Router.Explain(new ModelRequirements { Streaming = true });
Console.WriteLine(explanation.Summary);
```

Маршрутизація фільтрує невідомі псевдоніми, allowlist, політику даних, потрібні можливості, явну модель і режим структурованого виводу, після чого застосовує детерміновану стратегію. Доступні `OrderedPreference`, `LocalFirst` і `LowestEstimatedCost`. Остання є лише евристикою за цінами, наданими застосунком, і ставить невідомі ціни в кінець; це не рейтинг якості.

Повтори й резерв вимкнені за замовчуванням. Налаштуйте їх явно:

```csharp
await using var ai = Synapse.Create()
    .UseOpenAI("primary", openAiKey, openAiModel, new OpenAIOptions { Price = providerRates })
    .UseAnthropic("secondary", anthropicKey, claudeModel, new AnthropicOptions { Price = secondRates })
    .Default("primary")
    .Fallback(fallback => fallback
        .Allow("primary", "secondary")
        .OnTransientErrors()
        .MaxAttempts(2))
    .Retry(retry => retry.BaseDelay(TimeSpan.FromMilliseconds(200)).MaxDelay(TimeSpan.FromSeconds(2)).Jitter(0.2))
    .Build();
```

Повторюються лише транзитні збої транспорту, доступності, тайм-ауту й rate limit. Помилки автентифікації, відмова, фільтри вмісту, некоректні запити, помилки можливостей, політики й скасування викликачем не повторюються. Вбудовані адаптери вимикають внутрішні повтори SDK, щоб спроби були видимими. Потік ніколи не повторюється. Див. [маршрутизація](https://github.com/sunmeat/synapse/blob/main/docs/uk/routing.md), [резервний постачальник](https://github.com/sunmeat/synapse/blob/main/docs/uk/fallback.md) і [стійкість](https://github.com/sunmeat/synapse/blob/main/docs/uk/resilience.md).

## Приватність

`DataPolicy.LocalOnly` дозволяє лише псевдоніми, явно класифіковані `Local` (налаштований loopback). Вона застосовується до пошуку кешу, допуску бюджету, повторів чи резерву й ніколи не перемикається на хмару.

```csharp
var local = await ai.GenerateAsync("Summarize this.", new SynapseRequestOptions
{
    DataPolicy = DataPolicy.LocalOnly
}, cancellationToken);
```

LocalOnly — це межа маршрутизації, а не твердження про зберігання даних кожним сервером чи моделлю. Невдалі запити, результати інструментів і вкладення можуть бути чутливими. Synapse не додає телеметрії й не експортує її віддалено. Див. [приватність](https://github.com/sunmeat/synapse/blob/main/docs/uk/privacy.md) і [безпека](https://github.com/sunmeat/synapse/blob/main/docs/uk/security.md).

## Вартість і обмеження бюджету

Ціни — це надані застосунком `TokenPrice` за мільйон токенів; інакше вони невідомі. Synapse не завантажує ціни й не конвертує валюти непомітно; локальні бюджети 1.0.0 підтримують лише USD.

```csharp
await using var budgeted = Synapse.Create()
    .UseChatClient(pricedDescriptor, chatClient)
    .Budget(budget => budget
        .Currency("USD")
        .MaxPerRequest(0.05m)
        .MaxPerDay(2.00m)
        .RejectUnknownCost())
    .Build();

var snapshot = budgeted.Usage.GetSnapshot();
Console.WriteLine($"spent today {snapshot.SpentToday}, reserved {snapshot.ReservedToday}");
```

Перед викликом постачальника Synapse резервує обережну верхню оцінку з наданих цін, верхньої межі байтів повідомлень/схем інструментів і `MaxOutputTokens` (або явного `CostReservation`). Невідома ціна чи необмежений вивід відхиляються в суворому режимі. Резервації звіряються зі звітом usage; відсутній облік чи неоднозначний збій списують резервацію консервативно, а `Cost` лишається невідомою, а не нульовою. Журнал процес-локальний і лише USD. Це не ліміт рахунку постачальника: його правила, скасована робота або usage понад межу можуть перевищити оцінку. Див. [ціноутворення](https://github.com/sunmeat/synapse/blob/main/docs/uk/pricing.md), [облік токенів](https://github.com/sunmeat/synapse/blob/main/docs/uk/usage.md) і [бюджети](https://github.com/sunmeat/synapse/blob/main/docs/uk/budgets.md).

## Обмеження частоти

```csharp
await using var limited = Synapse.Create()
    .UseChatClient(pricedDescriptor, chatClient)
    .RateLimit(rate => rate
        .Requests(60, TimeSpan.FromMinutes(1))
        .MaxConcurrent(8)
        .Provider("fixture", provider => provider.MaxConcurrent(4))
        .Model("primary", model => model.Requests(20, TimeSpan.FromMinutes(1)))
        .PerTenant())
    .Build();

var answer = await limited.AskAsync("Hello", new SynapseRequestOptions { RateLimitPartition = "tenant-a" });
```

Локальний limiter підтримує ковзне вікно запитів, scopes для постачальника й моделі, обмеження одночасних спроб і необов’язкові per-tenant бакети. Кожна спроба повтору, fallback чи раунду tools отримує новий request permit; streaming тримає concurrency permit до звільнення enumerator. Очікування враховує deadline операції й скасування викликачем. Із `PerTenant()` потрібен непорожній перевірений застосунком `RateLimitPartition`, а кількість розділів обмежена (типово 1024). Ліміти — процес-локальний стан, не міжвузлова квота й не гарантія рахунку постачальника. Див. [обмеження частоти](https://github.com/sunmeat/synapse/blob/main/docs/uk/rate-limits.md).

## Шаблони запитів

```csharp
var template = PromptTemplate.Parse("Explain {{topic}} for {{audience}}.", "explain", "1.0");
var prompt = template.Render(new Dictionary<string, string>
{
    ["topic"] = "CQRS",
    ["audience"] = "junior .NET developers"
});
```

Рендеринг літеральний, суворо перевіряє відсутні та зайві змінні, обмежує розмір і ніколи не виконує C#, JavaScript, reflection, файли чи мережеві include. Інтерполяція не захищає від prompt injection; дані користувача не стають довіреною системною інструкцією, якщо ваш шаблон явно не розміщує їх там. Див. [запити](https://github.com/sunmeat/synapse/blob/main/docs/uk/prompts.md).

## Сесії

```csharp
await using var session = ai.CreateSession(model: "primary");
await session.AskAsync("My project uses .NET.");
var reply = await session.AskAsync("Suggest a testing strategy.");
```

Сесії — явні текстові розмови в пам’яті. Ходи серіалізуються; історія додається лише після повної успішної відповіді. Очищення — `ClearAsync` або dispose. Сесія не володіє клієнтом. Історія запитів не зберігається автоматично, а ID розмов постачальника не копіюються іншому постачальнику. Сесія 1.0.0 — обмежена текстова історія, а не довготривале сховище пам’яті чи механізм повторного відтворення стану інструментів між постачальниками. Див. [сесії](https://github.com/sunmeat/synapse/blob/main/docs/uk/sessions.md).

## Кеш

```csharp
await using var cached = Synapse.Create()
    .UseChatClient(descriptor, chatClient)
    .Default("primary")
    .WithCache(capacity: 64, ttl: TimeSpan.FromMinutes(5))
    .Build();

var answer = await cached.AskCachedAsync("tenant-a", "Reusable prompt");
```

Кеш вмикається для кожного запиту (`AskCachedAsync` або `CacheMode.Use` + `CachePartition`), обмежений кількістю записів і TTL і ключується за розділом орендаря, конфігурацією моделі/кінцевої точки, повним вмістом повідомлень і безпечними `ChatOptions`. Зберігаються лише повні успішні звичайні чат-відповіді; відмови, помилки, частковий вивід, інструменти, побічні ефекти й streaming виключені. Влучення не звертається до постачальника; політика й фільтри маршруту виконуються спершу. Воно не вигадує usage постачальника. Див. [кешування](https://github.com/sunmeat/synapse/blob/main/docs/uk/caching.md).

## Порівняння моделей

```csharp
var comparison = await ai.CompareAsync("Explain dependency injection.", ["cloud", "local"], maxParallelism: 2);
foreach (var item in comparison)
{
    Console.WriteLine(item.Succeeded ? $"{item.Alias}: {item.Response!.Text}" : $"{item.Alias}: {item.Error!.Kind}");
}
```

Порівняння попередньо перевіряє політику всіх псевдонімів до будь-якого виклику, використовує обмежений паралелізм, вимикає tools і fallback і повідомляє кожну модель окремо зі статусом, затримкою, usage та вартістю. Згода моделей не є доказом істинності; прихована модель-суддя не викликається. Див. [порівняння моделей](https://github.com/sunmeat/synapse/blob/main/docs/uk/model-comparison.md).

## Впровадження залежностей

```csharp
using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.DependencyInjection;

builder.Services.AddSynapse(synapse => synapse
    .UseOpenAI("primary", openAiKey, openAiModel)
    .Default("primary"));

app.MapPost("/ask", async (AskRequest request, ISynapseClient ai, CancellationToken ct) =>
    Results.Text(await ai.AskAsync(request.Prompt, cancellationToken: ct)));
```

`AddSynapse` реєструє один singleton, яким володіє й розпоряджається контейнер, і відкриває той самий екземпляр як `SynapseClient`, `ISynapseClient` та `IChatClient`. Доступні keyed-перевантаження. Core не залежить від DI. Під час реєстрації `BuildServiceProvider` не викликається. Див. [впровадження залежностей](https://github.com/sunmeat/synapse/blob/main/docs/uk/dependency-injection.md) і [приклад ASP.NET Core](https://github.com/sunmeat/synapse/blob/main/examples/AspNetCore/Program.cs).

## Діагностика

`ActivitySource` і `Meter` використовують стабільне ім’я `Sunmeat.Synapse`. Synapse записує запити, спроби, тривалість, TTFT, cache hits, відмови, reported tokens і відомі оцінки USD з обмеженою кардинальністю. Типові теги не містять запитів, повідомлень, даних інструментів, облікових даних, заголовків, ID орендарів чи PII. Експортер не налаштовується й мережева телеметрія не надсилається. `ai.Usage.GetSnapshot()` — локальний журнал бюджету, а не сховище OpenTelemetry. Див. [діагностика](https://github.com/sunmeat/synapse/blob/main/docs/uk/diagnostics.md).

## Тестування

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

var fake = new ScriptedChatClient()
    .RecordContent()
    .Respond("Hello from the test model.");
await using var ai = Synapse.FromChatClient(fake, ownsClient: true);
Assert.Equal("Hello from the test model.", await ai.AskAsync("Hello"));
```

Тестовий пакет містить детерміновані черги відповідей, потокові дельти, помилки часткового потоку, синтетичний usage та scripted-генератор embeddings. Вміст запитів прихований, доки не викликано `RecordContent()`. Контрактні тести постачальників використовують відтворювані HTTP-транспорти в пам’яті, а не живі акаунти. Див. [тестування](https://github.com/sunmeat/synapse/blob/main/docs/uk/testing.md).

## Доступні пакети

Один NuGet-пакет версії **1.0.0** для `net8.0`, `net9.0`, `net10.0` і `net11.0`. Таблиця перелічує DLL і простори імен **усередині** цього пакета, а не окремі пакети для встановлення.

| Модуль усередині Sunmeat.Synapse | Призначення |
| --- | --- |
| [Sunmeat.Synapse](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse) | Core API, маршрутизація, приватність, rate limits, бюджети, structured output, tools, cache, sessions, prompts, діагностика |
| [Sunmeat.Synapse.OpenAI](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.OpenAI) | Адаптер офіційного OpenAI SDK (Chat Completions) |
| [Sunmeat.Synapse.Anthropic](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.Anthropic) | Адаптер офіційного Anthropic SDK (Messages) |
| [Sunmeat.Synapse.Google](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.Google) | Gemini Developer API через офіційний Google GenAI SDK |
| [Sunmeat.Synapse.Ollama](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.Ollama) | Нативний Ollama: чат, streaming, tools, JSON format, embeddings, зображення |
| [Sunmeat.Synapse.OpenAICompatible](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.OpenAICompatible) | Явний перевірений профіль Chat Completions |
| [Sunmeat.Synapse.XAI](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.XAI) | Профіль xAI через спільний сумісний транспорт |
| [Sunmeat.Synapse.DependencyInjection](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.DependencyInjection) | Необов’язкова реєстрація Microsoft DI (singleton/keyed) |
| [Sunmeat.Synapse.Testing](https://github.com/sunmeat/synapse/tree/main/src/Sunmeat.Synapse.Testing) | Scripted-дублери чату/embeddings |

Сторонні runtime-залежності: `Microsoft.Extensions.AI.Abstractions` 11.1.0, `Microsoft.Extensions.AI.OpenAI` 11.1.0, `Microsoft.Extensions.DependencyInjection.Abstractions` 10.0.16, `OpenAI` 2.15.0, `Anthropic` 13.21.0, `Google.GenAI` 2.5.0. Жодної залежності від іншого пакета `Sunmeat.Synapse.*` немає. Перелік DLL і TFM — у [пакетах](https://github.com/sunmeat/synapse/blob/main/docs/uk/packages.md). OpenTelemetry, Retrieval, генерація аудіо/зображень/відео, MCP, розподілені журнали й хостований шлюз — дорожня карта.

## Сумісність

Бібліотечний пакет компілюється для `net8.0`, `net9.0`, `net10.0` і `net11.0` із SDK 11.0.101. Локальні тести виконувались на .NET 9, 10 і 11, бо .NET 8 runtime спочатку був відсутній; пізніше .NET 8 runtime встановлено локально для перевірки ізольованого споживача пакета. GitHub Actions CI run [49604245160](https://github.com/sunmeat/synapse/actions/runs/49604245160) на коміті `a4dd026` успішно пройшов format/build/tests/examples/README/pack/ізольовану перевірку пакетів на Ubuntu, Windows і macOS з runtime .NET 8–11. Цей доказ передує об’єднанню пакета; фінальний запуск після рефакторингу наведено в чеклісті релізу.

| Область | Стан на 2026-12-15 |
| --- | --- |
| Core-чат, агрегація streaming, структурований вивід, tools, бюджет, кеш, сесії | Перевірено офлайн unit-тестами |
| OpenAI: текст/stream/tools/structured/embeddings/errors | Перевірено офлайн HTTP-контрактними фікстурами; **живі тести не проводились** |
| Anthropic: текст/stream/tools/errors | Перевірено офлайн HTTP-фікстурами; PromptOnly structured перевірено; **живі тести не проводились** |
| Gemini Developer API: текст/stream/tools/structured/embeddings/errors | Перевірено офлайн HTTP-фікстурами; **живі тести не проводились** |
| Нативний Ollama: текст/NDJSON/tools/structured/embeddings/errors/partial stream | Перевірено офлайн HTTP-фікстурами; **живі тести не проводились** |
| OpenAI-сумісний і xAI профілі | Перевірено на офлайн OpenAI-сумісних фікстурах; універсальна сумісність серверів не гарантується; xAI не тестовано вживу |
| Native AOT | Офлайн core smoke опубліковано й запущено (win-x64) у цьому рев’ю; для SDK постачальників AOT не заявлено |
| Trimming | Smoke-перевірку QuickStart див. в [Native AOT і trimming](https://github.com/sunmeat/synapse/blob/main/docs/uk/native-aot.md); SDK постачальників не заявлено trim-перевіреними |

Детальна матриця й докази — у [сумісності](https://github.com/sunmeat/synapse/blob/main/docs/uk/compatibility.md). Жодна модель чи ціна постачальника не заявляється робочою назавжди.

## Безпека

- Ніколи не вбудовуйте серверні API-ключі в браузер, mobile/WASM-клієнт, репозиторій, скриншот чи NuGet-актив. Використовуйте довірений серверний кордон або офіційний механізм scoped-облікових даних.
- Endpoint-хелпери вимагають HTTPS, крім явно налаштованого loopback HTTP. Не дозволяйте кінцевим користувачам довільно задавати base URI чи заголовки на сервері. Використовуйте egress allowlist і захист від SSRF.
- Вважайте запити, отриманий текст, результати й аргументи інструментів недовіреними даними. Схвалення й валідація схеми зменшують ризик, але не замінюють авторизацію та ізоляцію.
- Вбудовані SDK постачальників мають вимкнену політику повторів. Synapse повторює лише за вашим увімкненням. Скасування не гарантує, що постачальник припинить нарахування.
- Читайте [SECURITY.md](https://github.com/sunmeat/synapse/blob/main/SECURITY.md) для приватного повідомлення й моделі загроз. Сертифікація відповідності не заявляється.

## Обмеження

- 1.0.0 не реалізує семантичний кеш, rate limiting, розподілені бюджети, довготривалу пам’ять, векторні бази/RAG, model racing, consensus judge, MCP, генерацію зображень/аудіо/відео, realtime-сесії чи agent workflows.
- Бюджети `MaxPerRequest`/денний/місячний — процес-локальні обмеження допуску в USD. Вони не обмежують рахунок постачальника й скидаються під час перезапуску. `Reset` потребує явної дії застосунку й відсутності активних резервацій.
- `DataPolicy.LocalOnly` базується на налаштованій класифікації кінцевої точки. Вона не перевіряє мережеві шляхи, проксі, DNS rebinding чи умови зберігання постачальника.
- Streaming не має повторів чи резервування. Інструменти й виправлення structured output не відтворюють побічні ефекти непомітно. Резервування відбувається лише за транзитних збоїв явно дозволених псевдонімів.
- Деякі можливості постачальників є типовими для адаптера. Моделі різняться; перевизначайте можливості/ліміти в дескрипторі й перевіряйте свою модель. Частина непрозорих метаданих продовження може не підтримуватися адаптером. Для функцій поза заявленою підмножиною використовуйте SDK постачальника/власний `IChatClient`.
- Жива перевірка постачальників не проводилася, бо дозволу на витрати не було, а облікові дані й локальний сервер моделі не надані.

## Бенчмарки

Проєкт бенчмарків офлайн і синтетичний. `WrapperBenchmarks` порівнює прямий fake `IChatClient` із тим самим викликом через Synapse; він вимірює накладні витрати обгортки, а не інтелект моделі чи віддалену затримку. Також вимірюються пояснення маршруту для 1–1000 псевдонімів, бюджетні виклики й перевірка схеми. Точне середовище, команда, вимірювання й невиміряні сценарії — у [результатах бенчмарків](https://github.com/sunmeat/synapse/blob/main/docs/uk/benchmarks.md). Цифри залежать від хоста й не є обіцянкою.

## Документація

- [Початок роботи](https://github.com/sunmeat/synapse/blob/main/docs/uk/getting-started.md)
- [Архітектура й покажчик ADR](https://github.com/sunmeat/synapse/blob/main/docs/uk/architecture.md)
- [Конкурентний аналіз](https://github.com/sunmeat/synapse/blob/main/docs/uk/competitive-analysis.md)
- [Постачальники](https://github.com/sunmeat/synapse/blob/main/docs/uk/providers/overview.md)
- [Матриця сумісності](https://github.com/sunmeat/synapse/blob/main/docs/uk/compatibility.md)
- [Чекліст релізу](https://github.com/sunmeat/synapse/blob/main/docs/uk/release-checklist.md)
- [Уся українська документація](https://github.com/sunmeat/synapse/tree/main/docs/uk)
- [English documentation](https://github.com/sunmeat/synapse/tree/main/docs)

## Екосистема

Незалежні .NET-бібліотеки зі спільною філософією простого API, модульності та відкритого коду. Статус перевірено 2026-12-15 за GitHub-репозиторієм і реєстрацією NuGet.

| Бібліотека | Призначення | Перевірений стан |
| --- | --- | --- |
| [Sunmeat.Prism](https://github.com/sunmeat/prism) | Серіалізація та конвертація форматів | NuGet 1.0.2 |
| [Sunmeat.Pulse](https://github.com/sunmeat/pulse) | Структуроване логування | NuGet 1.0.0 |
| [Sunmeat.Guard](https://github.com/sunmeat/guard) | Валідація й перевірка аргументів | NuGet 1.0.0 |
| [Sunmeat.Diff](https://github.com/sunmeat/diff) | Порівняння даних і патчі | NuGet 1.0.0 |
| [Sunmeat.Morph](https://github.com/sunmeat/morph) | Мапінг і перетворення об’єктів | NuGet 1.0.0 |
| [Sunmeat.Forge](https://github.com/sunmeat/forge) | Синтетичні дані й тестові фікстури | NuGet 1.0.0 |
| [Sunmeat.Lens](https://github.com/sunmeat/lens) | Аналіз коду й звіти | NuGet 1.0.0 |
| [Sunmeat.Signal](https://github.com/sunmeat/signal) | Сповіщення | NuGet 1.0.0 |
| [Sunmeat.Vault](https://github.com/sunmeat/vault) | Безпечне сховище секретів | NuGet 1.0.0 |
| [Sunmeat.Nexus](https://github.com/sunmeat/nexus) | HTTP та API-комунікація | NuGet 1.0.0 |
| [Sunmeat.Portal](https://github.com/sunmeat/portal) | Файлові системи й сховища | NuGet 1.0.0 |
| [Sunmeat.Scribe](https://github.com/sunmeat/scribe) | Генерація документів | Репозиторій існує; пакет NuGet 2026-12-15 не знайдено |
| [Sunmeat.Flux](https://github.com/sunmeat/flux) | Mediator, CQRS та event bus | NuGet 1.0.0 |
| [Sunmeat.Synapse](https://github.com/sunmeat/synapse) **цей проєкт** | Універсальна AI-інтеграція й маршрутизація | Збірка для рев’ю 1.0.0; не опубліковано |

Synapse не має обов’язкової залежності від жодного іншого пакета Sunmeat. Опубліковані версії — зовнішні факти станом на цю дату й можуть змінюватися. Див. [екосистема](https://github.com/sunmeat/synapse/blob/main/docs/uk/ecosystem.md).

---

## ❤️ Підтримайте проєкт

Sunmeat.Synapse — безкоштовне програмне забезпечення з відкритим вихідним кодом,
яке створює та підтримує незалежний розробник.

Якщо Synapse заощаджує ваш час, спрощує інтеграцію штучного інтелекту
або допомагає створювати інтелектуальні застосунки, ви можете підтримати
його подальший розвиток.

Ваша підтримка допомагає фінансувати:

- Нові адаптери AI-постачальників та інтеграції локальних моделей.
- Покращення маршрутизації, потокових і структурованих відповідей та виклику інструментів.
- Облік витрат, покращення приватності й безпеки.
- Оптимізацію продуктивності та автоматизовані тести.
- Документацію, приклади та навчальні матеріали.
- Довгострокову підтримку й сумісність із платформами.
- Інфраструктуру розробки, API-кредити та ресурси для тестування.
- Інструменти розробки та підписки на AI-сервіси, зокрема ChatGPT.
- Нові відкриті .NET-бібліотеки для спільноти.

Кожен внесок, незалежно від його розміру, має значення.
Навіть невеликий донат може допомогти перетворити наступну ідею
на ще один безкоштовний інструмент для розробників.
Якщо ця бібліотека заощадила вам годину,
ви можете допомогти розробникові створити наступну.

[![Підтримати розробку](https://img.shields.io/badge/Support_development-EA4AAA?style=for-the-badge&logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)

[![Patreon](https://img.shields.io/badge/Patreon-000000?style=for-the-badge&logo=patreon&logoColor=white)](https://www.patreon.com/sunmeat)
[![Monobank](https://img.shields.io/badge/Monobank-181717?style=for-the-badge&logoColor=white)](https://send.monobank.ua/2YRyvEGWAn)

Фінансова підтримка є цілком добровільною.
Sunmeat.Synapse залишається безкоштовним програмним забезпеченням із відкритим кодом.
Без платного розблокування функцій. Без обов'язкових підписок. Без реклами.
Зовнішні AI-постачальники можуть окремо стягувати плату за свої послуги.

Ви також можете підтримати проєкт, поставивши зірочку на GitHub,
повідомивши про помилки, долучившись до розробки або розповівши
про Synapse іншим розробникам.

[![Star on GitHub](https://img.shields.io/badge/Star_on_GitHub-181717?style=for-the-badge&logo=github&logoColor=white)](https://github.com/sunmeat/synapse)
[![Developer website](https://img.shields.io/badge/sunmeat.dev-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://sunmeat.dev/)

---

**Створено з допитливістю. Відкрито для спільноти.**

Copyright © 2026 Oleksandr Zahoruiko · [sunmeat.dev](https://sunmeat.dev/)
