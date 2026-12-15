namespace Sunmeat.Synapse;

internal sealed class ExactResponseCache
{
    private readonly object gate = new();
    private readonly int capacity;
    private readonly TimeSpan ttl;
    private readonly TimeProvider timeProvider;
    private readonly Dictionary<string, LinkedListNode<Entry>> entries = new(StringComparer.Ordinal);
    private readonly LinkedList<Entry> order = new();

    public ExactResponseCache(int capacity, TimeSpan ttl, TimeProvider timeProvider)
    {
        this.capacity = capacity;
        this.ttl = ttl;
        this.timeProvider = timeProvider;
    }

    public SynapseResponse? Get(string key)
    {
        lock (gate)
        {
            if (!entries.TryGetValue(key, out var node))
            {
                return null;
            }

            if (timeProvider.GetElapsedTime(node.Value.AddedAt) >= ttl)
            {
                order.Remove(node);
                entries.Remove(key);
                return null;
            }

            order.Remove(node);
            order.AddFirst(node);
            return node.Value.Response;
        }
    }

    public void Add(string key, SynapseResponse response)
    {
        lock (gate)
        {
            if (entries.TryGetValue(key, out var existing))
            {
                order.Remove(existing);
                entries.Remove(key);
            }

            var node = order.AddFirst(new Entry(key, response, timeProvider.GetTimestamp()));
            entries[key] = node;
            while (entries.Count > capacity && order.Last is { } last)
            {
                order.RemoveLast();
                entries.Remove(last.Value.Key);
            }
        }
    }

    private sealed record Entry(string Key, SynapseResponse Response, long AddedAt);
}
