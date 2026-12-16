# Початок роботи

Sunmeat.Synapse 1.0.0 — збірка для рев’ю в репозиторії, а не опублікований реліз NuGet. Зберіть рішення SDK 11.0.101, спакуйте в `artifacts/`, потім додайте локальний пакет. Єдиний пакет Sunmeat.Synapse компілюється для net8.0, net9.0, net10.0 і net11.0 та містить усі адаптери, DI й Testing.

## Офлайн-шлях

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

var fake = new ScriptedChatClient().Respond("Hello from a synthetic model.");
await using var ai = Synapse.FromChatClient(fake, ownsClient: true);
Console.WriteLine(await ai.AskAsync("Hello"));
```

Ключ не потрібен, бо `ScriptedChatClient` — тестовий дублер. Він ніколи не подається як реальна модель. Запустіть скомпільований `examples/QuickStart` командою `dotnet run --project examples/QuickStart -c Release`.

## Локальне встановлення пакета

```powershell
dotnet build Sunmeat.Synapse.sln -c Release
dotnet pack Sunmeat.Synapse.sln -c Release --no-build -o artifacts
dotnet add package Sunmeat.Synapse --version 1.0.0 --source ./artifacts
```

Після окремо авторизованої публікації використовуйте `dotnet add package Sunmeat.Synapse`. Пакет містить усі адаптери; окремі пакети постачальників не потрібні. Локальна Ollama має вже працювати зі встановленою моделлю; Synapse не запускає сервери й не завантажує моделі.

## Далі

Читайте [постачальники](providers/overview.md), [маршрутизація](routing.md), [приватність](privacy.md), [бюджети](budgets.md) і [матрицю сумісності](compatibility.md). Використання API постачальників може коштувати грошей незалежно від цієї бібліотеки MIT.
