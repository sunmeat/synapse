# Structured output

`AskAsync<T>` and `GenerateStructuredAsync<T>` build a JSON Schema from a `JsonSerializerOptions` contract (or supplied `JsonTypeInfo<T>`) and request the selected enforcement mode. Default is `NativeSchema`; no silent fallback. The generated schema is validated against the response locally before deserialization. `JsonSerializerOptions` defaults use web naming, disallow unmapped members, max depth 64. `AskJsonAsync` validates an explicit `JsonElement` schema; `GenerateStructuredAsync` returns value + rich response + actual mode.

| Mode | Requirement | Behavior |
| --- | --- | --- |
| `NativeSchema` | `ModelCapabilities.NativeJsonSchema` | Sends schema through `ChatResponseFormat.ForJsonSchema`; OpenAI profiles set the adapter `strict` hint. Provider/model must actually enforce. |
| `JsonMode` | `ModelCapabilities.JsonMode` | Sends `ChatResponseFormat.Json`; local schema validation still required. |
| `PromptOnly` | Chat | Adds a system instruction containing the schema; best effort only. |
| `AllowFallback = true` | Allowed explicitly | Native → JSON (if supported) → PromptOnly; warning + `StructuredMode` records downgrade. |

Repair (`RepairAttempts` 0–2) happens only for malformed/invalid structured JSON, not refusal/incomplete/blocking. Each repair appends the invalid assistant output and a user correction, then makes a new budgeted provider call. Error or denial from any repair stops. Local validator covers `$ref` local pointers, `type`, `enum`, `const`, `properties`, `required`, `additionalProperties`, `items`, `minItems`, `maxItems`, `minLength`, `maxLength`, `pattern`, numeric bounds/multipleOf, `allOf`, `anyOf`, `oneOf`, `not`, min/max properties and depth limit 64. Unknown validation keywords are not evaluated; do not assume full JSON Schema Draft 2020-12 coverage. Use explicit tests for schemas with advanced keywords.

Invalid JSON/schema raises `InvalidStructuredOutput` with a JSON Pointer path; refusal/content block/incomplete remain their own typed/distinct statuses. No generated code, expression evaluation or unsafe polymorphic deserialization occurs. AOT callers should pass source-generated `JsonSerializerOptions` or `JsonTypeInfo<T>`; provider SDK AOT is separately unverified.
