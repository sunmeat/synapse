# Embeddings

Embeddings — окрема можливість псевдоніма, не виводяться з чату. Налаштовуйте через options постачальника (`EmbeddingModel`, `EmbeddingPrice`/dimensions). OpenAI, нативний Ollama і Google мають перевірені фікстурами шляхи; Anthropic не заявляє й не реалізує embeddings. API реалізує `IEmbeddingGenerator<string, Embedding<float>>` через зареєстрований адаптер.

```csharp
var embeddings = await ai.EmbedAsync(["first", "second"], new SynapseRequestOptions { Model = "embed" });
float similarity = EmbeddingMath.CosineSimilarity(embeddings[0].Vector.Span, embeddings[1].Vector.Span);
```

Вхід: не-null, непорожній пакет, обмеження 2 000 000 символів; порядок зберігається там, де провайдер повертає індекси (OpenAI сортує за index і відхиляє дублікати/пропуски; Ollama/Gemini порядок зберігається/перевіряється). Кількість векторів має збігатися; вектори непорожні й скінченні. Не змішуйте різні моделі/ревізії/розмірності; точність не змінюється. `CosineSimilarity` відхиляє невідповідність, нульову норму й non-finite; це helper, не векторна база.

Usage nullable: відсутній не стає нулем. `EmbeddingPrice` — за мільйон вхідних токенів; `EstimateEmbedding` рахує лише вхід і cached rate, якщо задано. Anthropic embeddings не підтримує. Сумісність model+revision+dimension — метадані застосунку. RAG, векторної бази, завантажень чи remote media немає.
