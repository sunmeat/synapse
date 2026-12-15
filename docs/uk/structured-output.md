# Структурована відповідь

`AskAsync<T>`/`GenerateStructuredAsync<T>` будують JSON Schema з контракту `JsonSerializerOptions` (або `JsonTypeInfo<T>`) і запитують обраний режим. Типово `NativeSchema`, без тихого зниження. Схема перевіряється локально до десеріалізації. Типові `JsonSerializerOptions`: web-найменування, заборона unmapped members, max depth 64. `AskJsonAsync` перевіряє явний `JsonElement`; `GenerateStructuredAsync` повертає значення + багатий response + фактичний режим.

| Режим | Вимога | Поведінка |
| --- | --- | --- |
| `NativeSchema` | `NativeJsonSchema` | Надсилає schema через `ChatResponseFormat.ForJsonSchema`; OpenAI-профілі додають `strict` hint. Модель/провайдер мають реально виконувати схему. |
| `JsonMode` | `JsonMode` | Надсилає `ChatResponseFormat.Json`; локальна перевірка все одно потрібна. |
| `PromptOnly` | Chat | Додає system-інструкцію зі схемою; лише best effort. |
| `AllowFallback = true` | Явно дозволено | Native → JSON → PromptOnly; warning і `StructuredMode` фіксують зниження. |

Repair (`0–2`) лише для malformed/invalid JSON, не для відмови/блокування. Кожен repair додає некоректний assistant-вивід і user-корекцію та робить новий бюджетний виклик. Помилка/відмова зупиняє. Валідатор підтримує локальні `$ref`, `type`, `enum`, `const`, `properties`, `required`, `additionalProperties`, `items`, `minItems`, `maxItems`, `minLength`, `maxLength`, `pattern`, numeric bounds/multipleOf, `allOf`, `anyOf`, `oneOf`, `not`, min/max properties, depth 64. Невідомі validation keywords не виконуються; не вважайте це повним JSON Schema Draft 2020-12. Складні схеми тестуйте явно.

Некоректний JSON/схема дають `InvalidStructuredOutput` з JSON Pointer; відмова/блокування/неповна відповідь лишаються окремими. Код не генерується й не виконується; unsafe поліморфізм не використовується. AOT-викликачі мають передавати source-generated `JsonSerializerOptions` або `JsonTypeInfo<T>`; AOT SDK постачальників перевіряється окремо.
