# Моделі та можливості

`ModelDescriptor` — незмінні метадані без секретів. Обов’язкові поля: псевдонім, постачальник, явний ID моделі, призначення й прапорці. Необов’язкові: `EndpointId`, `Deployment`, `UnknownCapabilities`, `ExperimentalCapabilities`, контекст, max output, `Price`, `EmbeddingPrice`, регіон, походження, дата перевірки.

```csharp
var descriptor = ai.Models.Get("primary");
var state = descriptor.GetCapabilityState(ModelCapabilities.NativeJsonSchema);
var matching = ai.Models.Find(new ModelRequirements
{
    Streaming = true,
    StructuredOutput = true,
    MinimumContextTokens = 32_000,
    DataPolicy = DataPolicy.LocalOnly
});
```

Прапорці: `Chat`, `Streaming`, `Tools`, `ParallelTools`, `JsonMode`, `NativeJsonSchema`, `Vision`, `Embeddings`, `Reasoning`, `SystemRole`, `DeveloperRole`, `UsageReporting`, `ProviderTools`. Стани: `Supported`, `Unsupported`, `Unknown`, `Experimental`; вимогу проходить лише `Supported`. Невідоме не означає «так». `Find` фільтрує незмінно й не робить запитів.

`ModelRequirements` перетворює зручні bool на прапорці: `StructuredOutput` потребує native schema або JSON mode. Невідомий контекст відхиляється за `MinimumContextTokens`. Реєстр — знімок із `Build()`. Віддалене discovery моделей і атомарне перезавантаження в 1.0.0 не реалізовані; можливості заявляє застосунок. Переліку ID моделей немає. Майбутні ID працюють при явній конфігурації й чесних можливостях.
