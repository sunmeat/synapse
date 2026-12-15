using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

var chat = new ScriptedChatClient();
var embeddings = new ScriptedEmbeddingGenerator().WithInputTokens(2).Embed([1f, 0f], [0f, 1f]);
var descriptor = new ModelDescriptor("embed", "fixture", "synthetic-embedding-model", ModelDestination.Local,
    ModelCapabilities.Chat | ModelCapabilities.Embeddings)
{
    EmbeddingPrice = new TokenPrice(1m, 0m)
};
await using var ai = Synapse.Create().UseChatClient(descriptor, chat, embeddings: embeddings).Default("embed").Build();

var result = await ai.EmbedAsync(["cloud", "local"]);
Console.WriteLine($"vectors={result.Count}, reported input tokens={result.Usage?.InputTokenCount}");
Console.WriteLine($"cosine(cloud, local)={EmbeddingMath.CosineSimilarity(result[0].Vector.Span, result[1].Vector.Span):F2}");
Console.WriteLine("Never compare vectors from different embedding models or revisions.");
