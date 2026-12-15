# Embeddings

Embeddings are a separate capability on an alias, not assumed from chat. Configure via provider options (`EmbeddingModel`, optional `EmbeddingPrice`/dimensions). OpenAI, native Ollama and Google adapters include fixture-verified embedding paths; Anthropic does not declare or implement embeddings. The API implements standard `IEmbeddingGenerator<string, Embedding<float>>` through the registered adapter.

```csharp
var embeddings = await ai.EmbedAsync(["first", "second"], new SynapseRequestOptions { Model = "embed" });
float similarity = EmbeddingMath.CosineSimilarity(embeddings[0].Vector.Span, embeddings[1].Vector.Span);
```

Inputs are non-null, non-empty batch, bounded characters (2,000,000 total), preserve order where provider can return indices (OpenAI adapter sorts by index and rejects duplicates/gaps; Ollama/Gemini batch order is preserved/validated). Returned count must match inputs; vectors must be non-empty and finite. Do not mix vectors from different models/revisions/dimensions; Synapse does not silently normalize floating precision. `CosineSimilarity` rejects dimension mismatch, zero norm and non-finite values; it is a helper, not a vector database. Gemini optionally requests dimensions but flexible model output dimensions must be checked by caller.

Usage is nullable: missing provider usage remains unavailable, not zero. `EmbeddingPrice` is per million input tokens; `EstimateEmbedding` charges input only and handles cached rate if supplied. Anthropic embeddings remain unsupported. Model+revision+dimension compatibility is application metadata, not enforced by a vector store. No RAG, vector DB, upload, or remote media fetching is included.
