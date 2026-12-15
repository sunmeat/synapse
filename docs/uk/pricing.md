# Ціноутворення й оцінка вартості

Ціни надає застосунок: `TokenPrice(input, output, cachedInput?, currency, source?, effectiveDate?)` у дескрипторі або окремо `EmbeddingPrice`. Таблиця цін не завантажується автоматично; жодна ціна не заявляється живою істиною. Значення — за мільйон токенів; `currency` типова USD, три великі літери. Бюджет 1.0 підтримує лише USD і не сумує/не конвертує валюти непомітно.

Chat (`Pricing.Estimate`): (input − cached) × input rate + cached × cached rate (потрібний при cached > 0) + output × output rate, поділено на 1 000 000. Відсутній input/output, cached без cached rate, від’ємні/неузгоджені лічильники чи немає ціни → невідомий `SynapseCost`, не нуль. `TotalTokenCount` інформаційний і не подвоює. Reasoning зазвичай уже в output. Embeddings рахують лише вхід; без embedding price — unknown.

`SynapseCost`: nullable `Amount`, `Currency`, `IsEstimate`, `BillingUnknown`. Оцінка — локальна арифметика, не рахунок: тарифи/tier/context, tools, cache, податки, знижки, кредити, округлення й скасування можуть відрізнятися. `CostReservation` — ручний резерв для unpriced/local моделей; локальні обчислення не безкоштовні, якщо застосунок явно не заявив ціну. `Price.Source` — документація, не мережева істина. Автоматичного scraping чи гарантії цін немає.
