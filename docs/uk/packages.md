# Пакети

Усі пакети мають версію **1.0.0**, цілі `net8.0;net9.0;net10.0;net11.0` і ліцензію MIT. У цьому рев’ю це артефакти збірки репозиторію, а не опубліковані релізи NuGet. Локальний вивід: `artifacts/<PackageId>.1.0.0.nupkg` і `.snupkg`.

| Пакет | Обсяг | Пряма runtime-залежність |
| --- | --- | --- |
| Sunmeat.Synapse | Core API, реєстр, маршрутизація, політики, бюджет, кеш, сесії, шаблони, structured output, tools | Microsoft.Extensions.AI.Abstractions 11.1.0 |
| Sunmeat.Synapse.OpenAI | Офіційний OpenAI SDK: Chat Completions і embeddings | OpenAI 2.15.0, Microsoft.Extensions.AI.OpenAI 11.1.0, core |
| Sunmeat.Synapse.Anthropic | Адаптер Messages | Anthropic 13.21.0, core |
| Sunmeat.Synapse.Google | Адаптер Gemini Developer API | Google.GenAI 2.5.0, core |
| Sunmeat.Synapse.XAI | Профіль xAI через сумісний транспорт | Core та OpenAICompatible (із OpenAI SDK) |
| Sunmeat.Synapse.Ollama | Нативний Ollama HTTP адаптер | Core і AI abstractions (без SDK постачальника) |
| Sunmeat.Synapse.OpenAICompatible | Явна перевірена підмножина Chat Completions | OpenAI 2.15.0, Microsoft.Extensions.AI.OpenAI 11.1.0, core |
| Sunmeat.Synapse.DependencyInjection | Необов’язковий Microsoft DI helper | Microsoft.Extensions.DependencyInjection.Abstractions, core |
| Sunmeat.Synapse.Testing | Scripted-дублери | Core і AI abstractions |

Core не тягне SDK постачальників, ASP.NET Core, hosting, векторну базу чи DI. Деталі протоколів — в адаптерах. `Sunmeat.Synapse.OpenTelemetry`, `.Prompts` і `.Retrieval` свідомо не постачаються порожніми пакетами 1.0.0; діагностика й шаблони — в core, retrieval — у дорожній карті.

Кожен модульний пакет містить власний README і кореневий `synapse.png`. Source Link, XML docs і символи перевіряються локальним скриптом. Див. [сумісність](compatibility.md) і [ліцензування](licensing.md).
