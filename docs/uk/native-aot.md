# Native AOT і trimming

У цьому рев’ю AOT/trim заявляються лише для core smoke. `examples/NativeAot` використовує малий reflection-free `EchoChatClient` і лише core, з `PublishAot=true`, invariant globalization та size optimization. Команда:

```powershell
dotnet publish examples/NativeAot/NativeAot.csproj -c Release -r win-x64 --self-contained true -o .tmp/aot-publish
.tmp/aot-publish/Sunmeat.Synapse.Example.NativeAot.exe
```

Native exe опубліковано й запущено на Windows 11 x64 із SDK 11.0.101; вивід `fixture: Native AOT smoke test.` Публікація без linker/trim попереджень. [Чекліст релізу](release-checklist.md) фіксує розмір і дату. Жодних загальних AOT-заяв для SDK постачальників, адаптерів Microsoft.Extensions.AI, reflection-binding `AIFunctionFactory`, довільних типів serializer чи нетестованого source-gen немає.

Trim smoke: QuickStart опубліковано self-contained trimmed для win-x64 і запущено; результат — у чеклісті. Цей шлях використовує scripted Testing клієнт і типові `JsonSerializer`, тож не узагальнюйте на довільні типи/адаптери. Для власного AOT/trim:

- передавайте source-generated `JsonSerializerOptions` (`JsonSerializerIsReflectionEnabledByDefault=false`) або `JsonTypeInfo<T>` у structured output;
- реєструйте tools із явними метаданими Microsoft.Extensions.AI; reflection `AIFunctionFactory` може бути trim-нутий;
- для features поза перевіреним core використовуйте прямий provider SDK або власний reflection-free `IChatClient`;
- публікуйте свій RID і перевіряйте попередження.

Core не робить runtime assembly discovery, dynamic codegen чи remote plugin loading. `Build()` приймає явні реєстрації. Не вимикайте попередження глобально. TFM net8–11 компілюються чисто, але runtime/AOT перевірені лише в документованому середовищі.
