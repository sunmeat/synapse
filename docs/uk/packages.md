# Єдиний пакет Sunmeat.Synapse

Sunmeat.Synapse **1.0.0** — один NuGet-пакет для `net8.0`, `net9.0`, `net10.0` і `net11.0`. Це не метапакет: жодних залежностей від пакетів `Sunmeat.Synapse.*` немає, і встановлювати інший пакет Sunmeat не потрібно. Усі модулі нижче входять у пакет як DLL, XML-документація і portable-символи.

```shell
dotnet add package Sunmeat.Synapse
```

## Складання всередині пакета

Кожен target framework містить ті самі дев’ять DLL і дев’ять XML-документацій у `lib/{tfm}/`. Вихідні проєкти залишаються модульними, зберігають простори імен і публічні API.

| DLL | Відповідальність |
| --- | --- |
| `Sunmeat.Synapse.dll` | Core API: псевдоніми, маршрутизація, приватність, rate limits, structured output, tools, prompts, sessions, cache, USD-бюджети, діагностика, Microsoft.Extensions.AI interop |
| `Sunmeat.Synapse.OpenAI.dll` | Адаптер офіційного OpenAI SDK: Chat Completions, embeddings |
| `Sunmeat.Synapse.Anthropic.dll` | Адаптер офіційного Anthropic SDK над Messages |
| `Sunmeat.Synapse.Google.dll` | Адаптер Google.GenAI SDK для Gemini Developer API, embeddings |
| `Sunmeat.Synapse.XAI.dll` | Профіль xAI над спільним OpenAI-сумісним транспортом |
| `Sunmeat.Synapse.Ollama.dll` | Нативний Ollama HTTP-адаптер |
| `Sunmeat.Synapse.OpenAICompatible.dll` | Явний OpenAI-сумісний endpoint-профіль |
| `Sunmeat.Synapse.DependencyInjection.dll` | Необов’язковий `AddSynapse` (singleton/keyed) |
| `Sunmeat.Synapse.Testing.dll` | `ScriptedChatClient` і scripted embedding generator |

`Sunmeat.Synapse.Package` — лише проєкт пакування; його DLL і PDB у пакет не входять. У символьному пакеті є portable PDB усіх дев’яти DLL із Source Link. У корені — README.md, README.uk.md, LICENSE, THIRD-PARTY-NOTICES.md, CHANGELOG.md та іконка `synapse.png`.

## Сторонні залежності

Усі чотири TFM-групи залежностей оголошують `Anthropic` 13.21.0, `Google.GenAI` 2.5.0, `Microsoft.Extensions.AI.Abstractions` 11.1.0, `Microsoft.Extensions.AI.OpenAI` 11.1.0 та `OpenAI` 2.15.0. `Microsoft.Extensions.DependencyInjection.Abstractions` 10.0.16 оголошено для net8.0, net9.0 і net10.0; група net11.0 не має прямого рядка, бо pruning SDK вважає цю залежність наданою для target. DI-хелпер усе одно є в `lib/net11.0`; якщо проєкт споживача не отримує DI abstractions транзитивно, додайте `Microsoft.Extensions.DependencyInjection.Abstractions` явно. Конкретний контейнер `Microsoft.Extensions.DependencyInjection` не є залежністю пакета — використовуйте власне налаштування DI.

Жоден provider SDK не залежність core на рівні вихідного коду, але всі вони є сторонніми залежностями єдиного пакета, бо після встановлення доступні всі адаптери. Пакет не залежить від векторних баз, ASP.NET Core чи OpenTelemetry; `Microsoft.SourceLink.GitHub` — build-only. Точні ліцензії й транзитивні примітки — у THIRD-PARTY-NOTICES.md.

## Перевірка й локальний feed

`python scripts/pack-all.py artifacts` створює рівно `Sunmeat.Synapse.1.0.0.nupkg`, `Sunmeat.Synapse.1.0.0.snupkg` та `SHA256SUMS.txt`. `python scripts/check-package.py artifacts` перевіряє metadata, дев’ять DLL/XML і PDB на TFM, групи залежностей, Source Link, відсутність секретів/локальних шляхів, відновлює пакет в ізольованому проєкті поза репозиторієм лише з цим пакетом Sunmeat. Consumer запускає офлайн-фікстури на всіх чотирьох TFM. Див. [сумісність](compatibility.md) і [чекліст релізу](release-checklist.md).
