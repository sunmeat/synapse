# Екосистема Sunmeat

Статуси перевірено **2026-12-15** за доступністю репозиторію й індексом версій NuGet. Це зовнішні факти й можуть змінюватися. Synapse не змінює інші репозиторії Sunmeat і не має обов’язкової залежності від них.

| Бібліотека | Призначення | Репозиторій | Перевірений стан |
| --- | --- | --- | --- |
| Prism | Універсальна серіалізація/формати | https://github.com/sunmeat/prism | Доступний; NuGet 1.0.2 |
| Pulse | Структуроване логування | https://github.com/sunmeat/pulse | Доступний; NuGet 1.0.0 |
| Guard | Валідація | https://github.com/sunmeat/guard | Доступний; NuGet 1.0.0 |
| Diff | Порівняння/патчі | https://github.com/sunmeat/diff | Доступний; NuGet 1.0.0 |
| Morph | Мапінг | https://github.com/sunmeat/morph | Доступний; NuGet 1.0.0 |
| Forge | Синтетичні дані/фікстури | https://github.com/sunmeat/forge | Доступний; NuGet 1.0.0 |
| Lens | Аналіз коду/звіти | https://github.com/sunmeat/lens | Доступний; NuGet 1.0.0 |
| Signal | Сповіщення | https://github.com/sunmeat/signal | Доступний; NuGet 1.0.0 |
| Vault | Сховище секретів | https://github.com/sunmeat/vault | Доступний; NuGet 1.0.0 |
| Nexus | HTTP/API | https://github.com/sunmeat/nexus | Доступний; NuGet 1.0.0 |
| Portal | Файли/сховища | https://github.com/sunmeat/portal | Доступний; NuGet 1.0.0 |
| Scribe | Документи | https://github.com/sunmeat/scribe | Доступний; пакета NuGet на дату не знайдено |
| Flux | Mediator/CQRS/Event Bus | https://github.com/sunmeat/flux | Доступний; NuGet 1.0.0 |
| Synapse (цей проєкт) | AI-інтеграція/маршрутизація | https://github.com/sunmeat/synapse | Збірка рев’ю 1.0.0; не опубліковано |

Спільні конвенції, помічені в Prism: Markdown-логотип на початку, слоган, EN/UK switcher, реальні NuGet-бейджі для опублікованих пакетів, статуси, ecosystem/support секції, NuGet metadata. Synapse дотримується їх для власного MIT-бренду, але не позичає код Prism і не заявляє інтеграційний пакет. Опційні композиції (Vault lookup, Nexus custom transport, Pulse sink) не реалізовані й не обов’язкові; для них потрібні окремі перевірені пакети/тести. Інші репозиторії не змінювалися.
