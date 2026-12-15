using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Sunmeat.Synapse.DependencyInjection;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class DependencyInjectionTests
{
    [Fact]
    public async Task AddSynapse_RegistersOneOwnedSingletonAcrossContracts()
    {
        var fake = new ScriptedChatClient().Respond("from DI");
        var services = new ServiceCollection();
        services.AddSynapse(synapse => synapse.UseChatClient(new ModelDescriptor("default", "fixture", "model",
            ModelDestination.Local, ModelCapabilities.Chat), fake, ownsClient: true).Default("default"));
        await using var provider = services.BuildServiceProvider();

        var client = provider.GetRequiredService<SynapseClient>();
        var abstraction = provider.GetRequiredService<ISynapseClient>();
        var chat = provider.GetRequiredService<IChatClient>();

        Assert.Same(client, abstraction);
        Assert.Same(client, chat);
        Assert.Equal("from DI", await abstraction.AskAsync("Hello"));
        Assert.Equal(1, fake.CallCount);
    }

    [Fact]
    public async Task AddSynapse_KeyedRegistrationsRemainIndependentAndDisposedByContainer()
    {
        var first = new ScriptedChatClient().Respond("first");
        var second = new ScriptedChatClient().Respond("second");
        var services = new ServiceCollection();
        services.AddSynapse("a", synapse => synapse.UseChatClient(new ModelDescriptor("default", "fixture", "a",
            ModelDestination.Local, ModelCapabilities.Chat), first, ownsClient: true).Default("default"));
        services.AddSynapse("b", synapse => synapse.UseChatClient(new ModelDescriptor("default", "fixture", "b",
            ModelDestination.Local, ModelCapabilities.Chat), second, ownsClient: true).Default("default"));
        await using (var provider = services.BuildServiceProvider())
        {
            var a = provider.GetRequiredKeyedService<ISynapseClient>("a");
            var b = provider.GetRequiredKeyedService<ISynapseClient>("b");
            Assert.NotSame(a, b);
            Assert.Same(a, provider.GetRequiredKeyedService<IChatClient>("a"));
            Assert.Equal("first", await a.AskAsync("1"));
            Assert.Equal("second", await b.AskAsync("2"));
        }

        Assert.True(first.IsDisposed);
        Assert.True(second.IsDisposed);
    }
}
