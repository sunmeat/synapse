using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class CacheTests
{
    [Fact]
    public async Task ExactReuseIsBoundedPartitionedAndRevalidatesPolicy()
    {
        var time = new TestClock();
        int calls = 0;
        using var fixture = new ScriptedChatClient((_, _, _) =>
        {
            string next = Interlocked.Increment(ref calls).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, next)));
        });
        using var client = Synapse.Create()
            .UseChatClient(new("fixture", "offline", "model", ModelDestination.Remote, ModelCapabilities.Chat), fixture)
            .WithTextCache(1, TimeSpan.FromSeconds(10), time).Build();

        Assert.Equal("1", await client.AskCachedAsync("one", "prompt"));
        Assert.Equal("1", await client.AskCachedAsync("one", "prompt"));
        await Assert.ThrowsAsync<SynapseException>(() => client.AskCachedAsync("one", "prompt", new() { LocalOnly = true }));
        Assert.Equal("2", await client.AskCachedAsync("two", "prompt"));
        Assert.Equal("3", await client.AskCachedAsync("one", "prompt"));
        time.Advance(TimeSpan.FromSeconds(11));
        Assert.Equal("4", await client.AskCachedAsync("one", "prompt"));
        Assert.Equal("5", await client.AskCachedAsync("one", "PROMPT"));
    }

    private sealed class TestClock : TimeProvider
    {
        private long now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => now;

        public void Advance(TimeSpan value) => now += value.Ticks;
    }
}
