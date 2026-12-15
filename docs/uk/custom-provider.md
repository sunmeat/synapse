# Власні постачальники

Найменший власний постачальник — наявний `IChatClient` плюс явний `ModelDescriptor`. Спадкування чи SDK не потрібні. `Destination` має бути чесним: неперевірена/LAN-точка — `Remote`; не позначайте її `Local` лише тому, що модель поруч.

```csharp
using Microsoft.Extensions.AI;
using Sunmeat.Synapse;

var descriptor = new ModelDescriptor("my-local", "my-server", "my-model-id", ModelDestination.Local,
    ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.Tools)
{
    ContextWindowTokens = 32_768,
    MaxOutputTokens = 4_096,
    Price = new TokenPrice(0m, 0m),
    Provenance = "application-owned server and model",
    LastVerified = DateTimeOffset.UtcNow
};

await using var ai = Synapse.Create()
    .UseChatClient(descriptor, myChatClient, ownsClient: false,
        embeddings: myEmbeddingGenerator, ownsEmbeddings: false)
    .Default("my-local").Build();
```

Прапорці мають бути явними; unknown відсутній. `IChatClient` відповідає за протокол, включно з вмістом/ролями/ID інструментів/finish reasons. Для власної класифікації помилок `UseChatClient` приймає необов’язковий `Func<Exception, SynapseException?>`. `ITokenEstimator` може замінити консервативну UTF-8 оцінку, якщо токенізатор відомий. Інтерфейси малі: `IChatClient`, `IEmbeddingGenerator<string, Embedding<float>>`, `ITokenEstimator` і типи дескриптора/політик. Зовнішні плагіни рейтингу/цін/кешу в 1.0.0 не є публічним контрактом.

Володіння: `ownsClient`/`ownsEmbeddings` — лише коли Synapse має звільняти ресурс. Один об’єкт звільняється один раз. Не передавайте клієнт, який уже виконує інструменти, разом із Synapse Auto mode. Для provider-native функцій поза можливостями використовуйте SDK напряму.
