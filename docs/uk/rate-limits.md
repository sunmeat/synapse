# Локальні обмеження частоти

Synapse 1.0.0 містить opt-in процес-локальний rate limiter. Налаштовуйте його через `.RateLimit(...)`; типово він вимкнений. Використовується той самий `TimeProvider`, що для бюджетів і retry backoff. Він не звертається до постачальника для виявлення квот і не обходить їх.

```csharp
await using var ai = Synapse.Create()
    .UseChatClient(descriptor, chatClient)
    .RateLimit(rate => rate
        .Requests(60, TimeSpan.FromMinutes(1))
        .MaxConcurrent(8)
        .Provider("fixture", p => p.MaxConcurrent(4))
        .Model("primary", m => m.Requests(20, TimeSpan.FromMinutes(1)))
        .PerTenant(maxTenantPartitions: 1024))
    .Default("primary")
    .Build();
```

## Області застосування

- `Requests(limit, window)` — ковзне вікно запитів: до `limit` часових міток на scope; нова спроба чекає, доки найстаріший дозвіл не вийде за вікно. `MaxConcurrent(limit)` обмежує одночасні спроби до постачальника.
- `Provider(name, scope)` порівнює `ModelDescriptor.Provider` без урахування регістру й додається до глобальних лімітів. `Model(alias, scope)` порівнює зареєстрований псевдонім. Імена перевіряються під час `Build()`.
- `PerTenant(...)` розділяє кожен налаштований scope за `SynapseRequestOptions.RateLimitPartition`. Значення непорожнє, до 128 символів, і є довіреним входом застосунку (не виводом моделі). Відсутній partition дає `InvalidRequest` до відправлення. Кількість розділів обмежена (типово 1024), щоб недовірений id не ріс у пам’яті необмежено.
- `WithConcurrency` — надалі обмеження рівня операції (враховує очікування/повтори). `MaxConcurrent` нового limiter обмежує кожну provider-спробу. Обидва можуть працювати разом.

## Спроби, streaming і скасування

Кожна спроба постачальника бере потрібні дозволи: звичайний виклик, кожен явний retry, кожен fallback-маршрут, кожен автоматичний tool-раунд, embeddings і старт stream. Request permit списується після допуску навіть якщо подальша локальна перевірка бюджету відхилить виклик; це консервативно й не створює зайвого запиту. Rate admission відбувається до резервації вартості й виклику постачальника. Concurrency lease звільняється на успіху, помилці, скасуванні чи throw; stream тримає його, поки не буде звільнено `IAsyncEnumerator`. Якщо споживач перериває `await foreach`, використовуйте звичайне звільнення enumerator.

Очікування враховує загальний deadline операції. Його перевищення дає `SynapseException(Timeout)` і записує denial `rate_limit`; скасування викликачем поширюється як `OperationCanceledException`. Retry/fallback далі працюють за звичайними правилами transient-only; локальне rate-очікування не робить семантичні помилки повторюваними. Локальний тайм-аут під час retry/fallback-очікування не перетворюється на другу provider-спробу. Timestamp request-вікна не списується, доки викликач лише очікує concurrency. Фонових запитів чи прихованої черги немає.

Стан захищений одним lock для атомарних перевірок вікна та `SemaphoreSlim` для concurrency. Реалізація перевірена паралельними викликами, дедлайнами, скасуванням і повторними leases. Це best-effort in-process admission control: кільком процесам, реплікам чи шлюзам потрібен спільний limiter поза Synapse. Retry-After постачальника надалі враховується наявною transient-retry політикою; Synapse не ротує ключі/акаунти для обходу ліміту. Час береться з інжектованого `TimeProvider` (типово system); зміна системного часу може ускладнити timing-тести, тому в тестах задавайте `TimeProvider`.

## Не реалізовано

Розподілені квоти, token-bucket за фактичним usage, fair queueing, пріоритети, durable-ліміти, ротація API-ключів і автоматичне виявлення квот — у дорожній карті. Бюджети — окремий USD admission control; жоден із механізмів не гарантує рахунок постачальника. Див. [бюджети](budgets.md), [fallback](fallback.md), [стійкість](resilience.md) і [приватність](privacy.md).
