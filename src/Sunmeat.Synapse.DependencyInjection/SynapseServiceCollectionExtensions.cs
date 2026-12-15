using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace Sunmeat.Synapse.DependencyInjection;

/// <summary>Optional Microsoft DI registration. The built client is a thread-safe singleton owned by the container.</summary>
public static class SynapseServiceCollectionExtensions
{
    /// <summary>
    /// Registers one singleton <see cref="SynapseClient"/> and exposes the same instance as
    /// <see cref="ISynapseClient"/> and <see cref="IChatClient"/>. Configuration runs once at first resolution.
    /// </summary>
    public static IServiceCollection AddSynapse(this IServiceCollection services, Action<SynapseBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        services.AddSingleton(_ =>
        {
            var builder = Synapse.Create();
            configure(builder);
            return builder.Build();
        });
        services.AddSingleton<ISynapseClient>(provider => provider.GetRequiredService<SynapseClient>());
        services.AddSingleton<IChatClient>(provider => provider.GetRequiredService<SynapseClient>());
        return services;
    }

    /// <summary>Registers a named/keyed singleton client with the same implementation under each service contract.</summary>
    public static IServiceCollection AddSynapse(
        this IServiceCollection services,
        object serviceKey,
        Action<SynapseBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(serviceKey);
        ArgumentNullException.ThrowIfNull(configure);
        services.AddKeyedSingleton<SynapseClient>(serviceKey, (_, _) =>
        {
            var builder = Synapse.Create();
            configure(builder);
            return builder.Build();
        });
        services.AddKeyedSingleton<ISynapseClient>(serviceKey,
            (provider, key) => provider.GetRequiredKeyedService<SynapseClient>(key));
        services.AddKeyedSingleton<IChatClient>(serviceKey,
            (provider, key) => provider.GetRequiredKeyedService<SynapseClient>(key));
        return services;
    }
}
