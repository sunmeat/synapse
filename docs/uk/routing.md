# Маршрутизація та пояснення

Псевдонім — конкретна реєстрація. Фільтри кандидатів детерміновані: відомий псевдонім, allowlist, `LocalOnly`, потрібні прапорці, явна модель, structured mode, членство в ordered preference. Потім ранжування: `OrderedPreference`, `LocalFirst` або `LowestEstimatedCost`; нічиї стабільні за реєстрацією/псевдонімом. Без політики кандидат лише default (+ явні/налаштовані fallback); інші зареєстровані не стають приховано доступними.

```csharp
await using var ai = Synapse.Create()
    .UseChatClient(cloudDescriptor, cloudClient)
    .UseChatClient(localDescriptor, localClient)
    .Default("cloud")
    .Routing(r => r.Prefer("local").Then("cloud"))
    .Build();

var explanation = ai.Router.Explain(new ModelRequirements { Streaming = true });
Console.WriteLine(explanation.Selected);
```

`Router.Explain` повертає selected, decisions `(Alias, Eligible, Reason)`, назву політики й summary. Він не виконує inference/discovery і може показати невідомі псевдоніми як відхилені. Preview не гарантує здоров’я/ціну. `ai.Explain(options)` — зручність для чату. Явний `options.Model` перевизначає ordered preference без мутації клієнта; `FallbackModels` дозволяє альтернативи лише після транзитних збоїв. `.Routing` визначає вибір, не автоматичний replay. `.Fallback` явно дозволяє резерв. `LowestEstimatedCost` — цінова евристика, не виміряна вартість/якість. Round-robin/weighted і семантична LLM-класифікація не реалізовані.
