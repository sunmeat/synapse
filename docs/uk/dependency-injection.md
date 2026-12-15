# Впровадження залежностей

`Sunmeat.Synapse.DependencyInjection` необов’язковий і залежить лише від `Microsoft.Extensions.DependencyInjection.Abstractions` + core. `services.AddSynapse(synapse => configureBuilder)` реєструє:
- один singleton `SynapseClient`, створений при першому resolver через `Action<SynapseBuilder>`;
- `ISynapseClient` та `IChatClient`, що вказують на той самий екземпляр;
- контейнер звільняє singleton, а Synapse звільняє лише явно власні ресурси один раз.

```csharp
using Sunmeat.Synapse;
using Sunmeat.Synapse.DependencyInjection;
builder.Services.AddSynapse(synapse => synapse
    .UseOpenAI("primary", serverSideKey, serverSideModel)
    .Default("primary"));
```

Keyed: `services.AddSynapse("fast", synapse => ...)`; `GetRequiredKeyedService<ISynapseClient>("fast")` або keyed `IChatClient`. Keyed-клієнти незалежні, з окремими бюджетами/кешами. Конфігурація виконується ліниво при першому resolve; `BuildServiceProvider` під час реєстрації не викликається. Не захоплюйте scoped-сервіси в singleton builder; контекст tools/tenant передавайте на виклик через довірені `SynapseRequestOptions`, не тримайте в singleton. Один клієнт на lifetime scope — лише якщо політика справді хоче окремий бюджет; не звільняйте спільний клієнт двічі.

Автоматичної інтеграції `IHttpClientFactory` чи динамічного named HttpClient у 1.0.0 немає. Адаптери керують SDK/транспортом; наданий HttpClient керує викликач. Автентифікація/авторизація, ліміт тіла й per-user контроль — на web-межі; сама реєстрація DI не є політикою безпеки. Див. `examples/AspNetCore`.
