using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace Sunmeat.Synapse;

/// <summary>Factory for unified model clients and Microsoft AI interoperability.</summary>
public static class Synapse
{
    /// <summary>Starts explicit local configuration.</summary>
    public static SynapseBuilder Create() => new();

    /// <summary>Wraps an existing client without making a request.</summary>
    public static SynapseClient FromChatClient(IChatClient client, bool ownsClient = false) =>
        Create().UseChatClient(new("default", "custom", "default", ModelDestination.Remote,
            ModelCapabilities.Chat | ModelCapabilities.Streaming), client, ownsClient).Build();

    /// <summary>Registers the configured Synapse client as a singleton owned by the service provider.</summary>
    public static IServiceCollection AddSynapse(this IServiceCollection services, Action<SynapseBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        return services.AddSingleton(_ =>
        {
            var builder = Create();
            configure(builder);
            return builder.Build();
        });
    }
}

/// <summary>Configures explicitly named models and builds one immutable client snapshot.</summary>
public sealed partial class SynapseBuilder
{
    private readonly Dictionary<string, ModelRegistration> models = new(StringComparer.OrdinalIgnoreCase);
    private string? primary;
    private int concurrency = 8;
    private UsdBudget? budget;
    private TextResponseCache? cache;
    private bool built;

    /// <summary>Registers a chat client with explicit ownership and optional embeddings.</summary>
    public SynapseBuilder UseChatClient(ModelDescriptor descriptor, IChatClient client, bool ownsClient = false,
        IEmbeddingGenerator<string, Embedding<float>>? embeddings = null, bool ownsEmbeddings = false)
    {
        ArgumentNullException.ThrowIfNull(client);
        return Register(descriptor, new(client, ownsClient, embeddings, ownsEmbeddings));
    }

    /// <summary>Sets the preferred model alias.</summary>
    public SynapseBuilder Default(string alias)
    {
        Mutable();
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        primary = alias;
        return this;
    }

    /// <summary>Limits simultaneous requests and held streaming enumerators.</summary>
    public SynapseBuilder WithConcurrency(int limit)
    {
        Mutable();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        concurrency = limit;
        return this;
    }

    /// <summary>Enforces admission against a budget shared by all operations on this client.</summary>
    public SynapseBuilder WithBudget(UsdBudget limit)
    {
        Mutable();
        ArgumentNullException.ThrowIfNull(limit);
        budget = limit;
        return this;
    }

    /// <summary>Enables bounded, partitioned, exact-text reuse through AskCachedAsync only.</summary>
    public SynapseBuilder WithTextCache(int capacity, TimeSpan ttl, TimeProvider? timeProvider = null)
    {
        Mutable();
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(capacity, 1024);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(ttl, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ttl, TimeSpan.FromDays(1));
        cache = new(capacity, ttl, timeProvider ?? TimeProvider.System);
        return this;
    }

    /// <summary>Validates local configuration and transfers explicitly owned resources.</summary>
    public SynapseClient Build()
    {
        Mutable();
        var selected = primary ?? (models.Count == 1 ? models.Keys.Single() : null);
        if (selected is null || !models.ContainsKey(selected))
        {
            throw new InvalidOperationException("A registered default model is required.");
        }

        built = true;
        return new SynapseClient(models, selected, concurrency, budget, cache);
    }

    private SynapseBuilder Register(ModelDescriptor descriptor, ModelBinding binding)
    {
        Mutable();
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentException.ThrowIfNullOrWhiteSpace(descriptor.Alias);
        ArgumentException.ThrowIfNullOrWhiteSpace(descriptor.Provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(descriptor.ModelId);
        if (descriptor.Price is { Input: < 0 } or { Output: < 0 })
        {
            throw new ArgumentException("Token prices cannot be negative.", nameof(descriptor));
        }

        if (descriptor.Capabilities.HasFlag(ModelCapabilities.Embeddings) && binding.Embeddings is null)
        {
            throw new ArgumentException("An embedding generator is required for the declared embedding capability.", nameof(descriptor));
        }

        if (!models.TryAdd(descriptor.Alias, new(descriptor, binding)))
        {
            throw new ArgumentException("Model aliases must be unique.", nameof(descriptor));
        }

        return this;
    }

    private void Mutable()
    {
        if (built)
        {
            throw new InvalidOperationException("This builder has already transferred its registrations.");
        }
    }
}

internal sealed record ModelRegistration(ModelDescriptor Descriptor, ModelBinding Binding);

internal sealed record ModelBinding(IChatClient Chat, bool OwnsChat,
    IEmbeddingGenerator<string, Embedding<float>>? Embeddings, bool OwnsEmbeddings);
