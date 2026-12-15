# Сесії

`CreateSession(model, options, retainedTurns)` створює ізольовану текстову розмову в пам’яті, прив’язану до знімка `SynapseClient`. `retainedTurns` 1–100 (типово 16). Ходи серіалізовані семафором; історія додає лише user/assistant текст після повного `Success`. Відмови, блоки/неповні й винятки нічого не додають. `ClearAsync` очищає; dispose чистить пам’ять і не звільняє клієнт.

```csharp
await using var session = ai.CreateSession(model: "primary", retainedTurns: 8);
await session.AskAsync("My project uses .NET.");
var reply = await session.AskAsync("Suggest a testing strategy.");
```

Перевищення ліміту видаляє найстаріші повні пари user/assistant; одне повідомлення не обрізається. System prompt/tool-пари сесія 1.0.0 не зберігає, бо tools/structured/auto виключені з її options; для таких сценаріїв ведіть історію явно через `GenerateAsync`. Автосумаризації, перенесення розмови між постачальниками, replay ID, persistence, profiling, фонових викликів, export/import чи сховища секретів немає. Історія лише в пам’яті процесу.

Ізоляція орендарів — обов’язок застосунку: одна сесія на користувача/орендаря. Сесії не мають спільної змінної історії. Див. [мультиорендність](multi-tenancy.md).
