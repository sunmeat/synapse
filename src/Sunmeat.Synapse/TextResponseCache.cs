using System.Security.Cryptography;
using System.Runtime.InteropServices;

namespace Sunmeat.Synapse;

internal sealed class TextResponseCache(int capacity, TimeSpan ttl, TimeProvider timeProvider)
{
    private const int MaxTextLength = 32 * 1024;
    private readonly object gate = new();
    private readonly Dictionary<CacheKey, CacheEntry> responses = [];
    private readonly Queue<CacheKey> order = new(capacity);

    private sealed record CacheEntry(string Text, long AddedAt);

    internal readonly record struct CacheKey(string Tenant, string Alias, string PromptDigest);

    public static CacheKey? Key(string tenant, string alias, string prompt) => prompt.Length > MaxTextLength
        ? null : new(tenant, alias, Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(prompt.AsSpan()))));

    public string? Get(CacheKey key)
    {
        lock (gate)
        {
            Purge(timeProvider.GetTimestamp());
            return responses.GetValueOrDefault(key)?.Text;
        }
    }

    public void Add(CacheKey key, string text)
    {
        if (text.Length > MaxTextLength)
        {
            return;
        }

        lock (gate)
        {
            var now = timeProvider.GetTimestamp();
            Purge(now);
            if (responses.ContainsKey(key))
            {
                return;
            }

            if (order.Count == capacity)
            {
                Evict();
            }

            order.Enqueue(key);
            responses.Add(key, new CacheEntry(text, now));
        }
    }

    private void Purge(long now)
    {
        while (order.TryPeek(out var key) && timeProvider.GetElapsedTime(responses[key].AddedAt, now) >= ttl)
        {
            Evict();
        }
    }

    private void Evict()
    {
        var key = order.Dequeue();
        responses.Remove(key);
    }
}
