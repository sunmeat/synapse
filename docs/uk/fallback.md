# Резервний постачальник

Retry і failover різні й типово вимкнені. Явні `FallbackModels` у запиті або `.Fallback(f => f.Allow("primary", "secondary").OnTransientErrors().MaxAttempts(2))` дозволяють резерв. Транзитні лише `RateLimited`, `ProviderUnavailable`, `Transport`, `Timeout`. Автентифікація/авторизація, некоректний запит, можливості, політика, відмова, блокування, invalid structured, tool failure і скасування не повторюються. Внутрішні повтори SDK вимкнені, спроби видимі.

Кандидати проходять ту саму політику даних/allowlist/можливості. `LocalOnly` ніколи не переходить на remote. Кожна спроба має latency/failure і потрапляє в `response.Attempts` або `SynapseException.Attempts`. `MaxAttempts` (1–8). `TransientRetries` (0–2) — повтори того ж маршруту. `TransientOnly` завжди true; fallback для нетранзитних помилок немає. Семантичні помилки structured output мають окремий явний repair, не failover після валідного вмісту. Auto tools і streaming не мають fallback: побічні ефекти / ризик склеювання. Compare не використовує fallback.

Резервації невдалих спроб консервативно списуються за невідомого білінгу; вартість fallback видима в attempts/snapshot. Відмови/блокування повертаються як semantic status і не запускають тиху альтернативу. Це не гарантія, що постачальник не виставив рахунок.
