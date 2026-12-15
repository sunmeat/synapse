using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

internal static class TestSupport
{
    public const ModelCapabilities Full =
        ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.Tools | ModelCapabilities.ParallelTools
        | ModelCapabilities.JsonMode | ModelCapabilities.NativeJsonSchema | ModelCapabilities.SystemRole
        | ModelCapabilities.UsageReporting;

    public static SynapseBuilder AddModel(
        this SynapseBuilder builder,
        string alias,
        IChatClient client,
        ModelCapabilities capabilities = Full,
        ModelDestination destination = ModelDestination.Local,
        TokenPrice? price = null,
        int? maxOutputTokens = null,
        IEmbeddingGenerator<string, Embedding<float>>? embeddings = null,
        TokenPrice? embeddingPrice = null)
    {
        var descriptor = new ModelDescriptor(alias, "fixture", alias + "-model", destination, capabilities)
        {
            Price = price,
            EmbeddingPrice = embeddingPrice,
            MaxOutputTokens = maxOutputTokens
        };
        return builder.UseChatClient(descriptor, client, embeddings: embeddings);
    }

    public static SynapseBuilder Single(string alias, IChatClient client, ModelCapabilities capabilities = Full,
        TokenPrice? price = null, int? maxOutputTokens = null)
    {
        return Synapse.Create().AddModel(alias, client, capabilities, price: price, maxOutputTokens: maxOutputTokens).Default(alias);
    }
}

public sealed record Product(string Name, decimal Price, string Currency);

internal sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset current = now;

    public override DateTimeOffset GetUtcNow() => current;

    public void Advance(TimeSpan duration) => current += duration;
}

internal static class Assertions
{
    public static async Task<SynapseException> ThrowsSynapseAsync(Func<Task> action, FailureKind kind)
    {
        var exception = await Assert.ThrowsAsync<SynapseException>(action);
        Assert.Equal(kind, exception.Kind);
        return exception;
    }
}
