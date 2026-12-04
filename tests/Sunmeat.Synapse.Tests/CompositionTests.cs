using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class CompositionTests
{
    [Fact]
    public async Task ToolLoopSendsDeclarationsAndExecutesApprovedCallOnce()
    {
        int invocations = 0;
        var function = AIFunctionFactory.Create((Func<string>)(() =>
        {
            Interlocked.Increment(ref invocations);
            return "approved";
        }), "approved");
        using var script = new ScriptedChatClient((messages, options, _) =>
        {
            Assert.IsAssignableFrom<AIFunctionDeclaration>(Assert.Single(options!.Tools!));
            Assert.IsNotAssignableFrom<AIFunction>(Assert.Single(options.Tools!));
            ChatMessage message = messages.Any(m => m.Role == ChatRole.Tool)
                ? new(ChatRole.Assistant, "complete")
                : new(ChatRole.Assistant, [new FunctionCallContent("call-1", "approved")]);
            return Task.FromResult(new ChatResponse(message));
        });
        using var client = Synapse.Create().UseChatClient(new("fixture", "offline", "model", ModelDestination.Local,
            ModelCapabilities.Chat | ModelCapabilities.Tools), script).Build();
        var result = await client.ChatWithFunctionsAsync([new(ChatRole.User, "test")], [function]);
        Assert.Equal("complete", result.Response.Text);
        Assert.Equal(1, invocations);
    }

    [Fact]
    public async Task ComparisonAvoidsAllCallsWhenAnAliasViolatesPolicy()
    {
        int calls = 0;
        using var script = new ScriptedChatClient((_, _, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "complete")));
        });
        using var client = Synapse.Create()
            .UseChatClient(new("local", "offline", "model", ModelDestination.Local, ModelCapabilities.Chat), script)
            .UseChatClient(new("remote", "offline", "model", ModelDestination.Remote, ModelCapabilities.Chat), script)
            .Default("local").Build();
        await Assert.ThrowsAsync<SynapseException>(() => client.CompareAsync("test", ["local", "remote"], new() { LocalOnly = true }));
        Assert.Equal(0, calls);
        var compared = await client.CompareAsync("test", ["local", "remote"]);
        Assert.Equal(new[] { "local", "remote" }, compared.Select(result => result.Model.Alias));
    }
}
