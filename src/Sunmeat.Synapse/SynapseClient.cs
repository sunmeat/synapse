using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

/// <summary>Routes explicitly configured model operations. Complete active calls before disposing.</summary>
public sealed partial class SynapseClient : IDisposable, IAsyncDisposable
{
    private static readonly ActivitySource Activities = new("Sunmeat.Synapse");
    private readonly IReadOnlyDictionary<string, ModelRegistration> models;
    private readonly string primary;
    private readonly SemaphoreSlim concurrency;
    private readonly UsdBudget? budget;
    private readonly TextResponseCache? cache;
    private int disposed;

    internal SynapseClient(Dictionary<string, ModelRegistration> registrations, string primary, int concurrency, UsdBudget? budget, TextResponseCache? cache)
    {
        models = new Dictionary<string, ModelRegistration>(registrations, StringComparer.OrdinalIgnoreCase);
        Models = Array.AsReadOnly(models.Values.Select(model => model.Descriptor).ToArray());
        this.primary = primary;
        this.concurrency = new SemaphoreSlim(concurrency, concurrency);
        this.budget = budget;
        this.cache = cache;
    }

    /// <summary>Read-only, credential-free model descriptors.</summary>
    public IReadOnlyList<ModelDescriptor> Models { get; }

    /// <summary>Evaluates route eligibility without calling a provider.</summary>
    public IReadOnlyList<RouteDecision> Explain(SynapseRequestOptions? options = null) =>
        Explain(options ?? new(), ModelCapabilities.Chat);

    /// <summary>Gets a plain text answer from the chosen model.</summary>
    public async Task<string> AskAsync(string prompt, SynapseRequestOptions? options = null,
        CancellationToken cancellationToken = default) =>
        (await ChatAsync([new(ChatRole.User, prompt)], options, cancellationToken: cancellationToken)
            .ConfigureAwait(false)).Response.Text;

    /// <summary>
    /// Reuses exact, successful text responses for one alias and a caller-verified tenant partition.
    /// Cache hits do not contact a provider or reserve budget. Concurrent misses may perform separate requests.
    /// </summary>
    public async Task<string> AskCachedAsync(string tenantPartition, string prompt, SynapseRequestOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantPartition);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(tenantPartition.Length, 256);
        ArgumentNullException.ThrowIfNull(prompt);
        cancellationToken.ThrowIfCancellationRequested();
        if (cache is null)
        {
            throw new InvalidOperationException("Enable text caching on the client builder first.");
        }

        options ??= new();
        if (options.FallbackModels.Count > 0)
        {
            throw new ArgumentException("Cached requests require a single explicitly selected or default alias.", nameof(options));
        }

        var route = Routes(options, ModelCapabilities.Chat)[0];
        var key = TextResponseCache.Key(tenantPartition, route.Descriptor.Alias, prompt);
        if (key is { } candidate && cache.Get(candidate) is { } reused)
        {
            return reused;
        }

        var text = await AskAsync(prompt, options with { Model = route.Descriptor.Alias }, cancellationToken).ConfigureAwait(false);
        if (key is { } completed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            cache.Add(completed, text);
        }

        return text;
    }

    /// <summary>Routes chat with optional bounded transient retries. Tool and continuation calls are not replayed.</summary>
    public async Task<SynapseChatResult> ChatAsync(IEnumerable<ChatMessage> messages,
        SynapseRequestOptions? options = null, ChatOptions? chatOptions = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        options ??= new();
        var routes = Routes(options, ModelCapabilities.Chat);
        using var deadline = Deadline(options, cancellationToken);
        using var activity = Activities.StartActivity("chat");
        await concurrency.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            var snapshot = messages.ToArray();
            var attempts = new List<ChatAttempt>();
            bool replay = chatOptions is not { Tools.Count: > 0 }
                && chatOptions?.ConversationId is null && chatOptions?.ContinuationToken is null
                && !snapshot.Any(m => m.Role == ChatRole.Tool || m.Contents.Any(c => c is FunctionCallContent or FunctionResultContent));
            SynapseException? last = null;
            foreach (var route in routes)
            {
                for (int retry = 0; retry <= (replay ? options.TransientRetries : 0); retry++)
                {
                    deadline.Token.ThrowIfCancellationRequested();
                    using var reservation = budget?.Admit(options.CostReservation);
                    try
                    {
                        var response = await route.Binding.Chat.GetResponseAsync(snapshot.Select(m => m.Clone()).ToArray(),
                            chatOptions?.Clone(), deadline.Token).ConfigureAwait(false);
                        var cost = Estimate(route.Descriptor.Price, response.Usage);
                        reservation?.Complete(cost);
                        attempts.Add(new(route.Descriptor.Alias, null));
                        return new(route.Descriptor, response, attempts.AsReadOnly(), cost);
                    }
                    catch (SynapseException error) when (replay && error.IsTransient)
                    {
                        attempts.Add(new(route.Descriptor.Alias, error.Kind));
                        last = error;
                    }
                }
            }

            throw last ?? NoRoute();
        }
        finally
        {
            concurrency.Release();
        }
    }

    /// <summary>Streams one eligible route; an interrupted stream is never replayed or spliced.</summary>
    public async IAsyncEnumerable<ChatResponseUpdate> StreamAsync(IEnumerable<ChatMessage> messages,
        SynapseRequestOptions? options = null, ChatOptions? chatOptions = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        options ??= new();
        var route = Routes(options, ModelCapabilities.Chat | ModelCapabilities.Streaming)[0];
        using var deadline = Deadline(options, cancellationToken);
        using var activity = Activities.StartActivity("stream");
        await concurrency.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            using var reservation = budget?.Admit(options.CostReservation);
            UsageDetails? usage = null;
            await foreach (var update in route.Binding.Chat.GetStreamingResponseAsync(messages.Select(m => m.Clone()).ToArray(),
                chatOptions?.Clone(), deadline.Token).WithCancellation(deadline.Token).ConfigureAwait(false))
            {
                foreach (var item in update.Contents.OfType<UsageContent>())
                {
                    usage ??= new UsageDetails();
                    usage.Add(item.Details);
                }

                yield return update;
            }

            reservation?.Complete(Estimate(route.Descriptor.Price, usage));
        }
        finally
        {
            concurrency.Release();
        }
    }

    /// <summary>Requests standard embeddings from one eligible model. Embeddings never cross models automatically.</summary>
    public async Task<GeneratedEmbeddings<Embedding<float>>> EmbedAsync(IEnumerable<string> inputs,
        SynapseRequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        options ??= new();
        var route = Routes(options, ModelCapabilities.Embeddings)[0];
        using var deadline = Deadline(options, cancellationToken);
        await concurrency.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            using var reservation = budget?.Admit(options.CostReservation);
            var result = await route.Binding.Embeddings!.GenerateAsync(inputs, cancellationToken: deadline.Token).ConfigureAwait(false);
            reservation?.Complete(Estimate(route.Descriptor.Price, result.Usage));
            return result;
        }
        finally
        {
            concurrency.Release();
        }
    }

    /// <summary>Parses one JSON value and applies application-supplied local validation. Does not silently repair output.</summary>
    public async Task<JsonElement> AskJsonAsync(string prompt, Func<JsonElement, bool> validate,
        SynapseRequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(validate);
        var result = await AskAsync(prompt + "\nReturn a single valid JSON value without Markdown.", options, cancellationToken)
            .ConfigureAwait(false);
        JsonElement root;
        try
        {
            using var parsed = JsonDocument.Parse(result);
            root = parsed.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new SynapseException(FailureKind.InvalidResponse, "The response is not a single valid JSON value.");
        }

        if (!validate(root))
        {
            throw new SynapseException(FailureKind.InvalidResponse, "The JSON response failed local validation.");
        }

        return root;
    }

    /// <summary>Creates a non-owning Microsoft AI adapter bound to the supplied routing options.</summary>
    public IChatClient AsChatClient(SynapseRequestOptions? options = null) => new RoutedClient(this, options);

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0)
        {
            foreach (var owned in Owned())
            {
                owned.Dispose();
            }
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0)
        {
            foreach (var owned in Owned())
            {
                if (owned is IAsyncDisposable asyncOwned)
                {
                    await asyncOwned.DisposeAsync().ConfigureAwait(false);
                }
                else
                {
                    owned.Dispose();
                }
            }
        }
    }

    private IEnumerable<IDisposable> Owned()
    {
        var resources = new HashSet<IDisposable>(ReferenceEqualityComparer.Instance);
        foreach (var model in models.Values)
        {
            if (model.Binding.OwnsChat)
            {
                resources.Add(model.Binding.Chat);
            }

            if (model.Binding.OwnsEmbeddings && model.Binding.Embeddings is { } embeddings)
            {
                resources.Add(embeddings);
            }
        }

        return resources;
    }

    private IReadOnlyList<RouteDecision> Explain(SynapseRequestOptions options, ModelCapabilities required)
    {
        var candidates = new[] { options.Model ?? primary }.Concat(options.FallbackModels)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        return candidates.Select(alias =>
        {
            string? reason = null;
            if (!models.TryGetValue(alias, out var registration))
            {
                reason = "Unknown alias";
            }
            else if (options.AllowedModels is { } allowed && !allowed.Contains(alias, StringComparer.OrdinalIgnoreCase))
            {
                reason = "Excluded by the allowlist";
            }
            else if (options.LocalOnly && registration.Descriptor.Destination != ModelDestination.Local)
            {
                reason = "Excluded by the local-only policy";
            }
            else if (!registration.Descriptor.Capabilities.HasFlag(options.RequiredCapabilities | required))
            {
                reason = "Missing required capability";
            }

            return new RouteDecision(alias, reason is null, reason ?? "Eligible");
        }).ToArray();
    }

    private ModelRegistration[] Routes(SynapseRequestOptions options, ModelCapabilities required)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        ArgumentOutOfRangeException.ThrowIfNegative(options.TransientRetries);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.TransientRetries, 2);
        var routes = Explain(options, required).Where(decision => decision.Eligible)
            .Select(decision => models[decision.Alias]).ToArray();
        return routes.Length > 0 ? routes : throw NoRoute();
    }

    private static SynapseException NoRoute() => new(FailureKind.NoRoute, "No configured model satisfies the request policy.");

    private static CancellationTokenSource Deadline(SynapseRequestOptions options, CancellationToken token)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(token);
        try
        {
            source.CancelAfter(options.Timeout ?? TimeSpan.FromSeconds(90));
            return source;
        }
        catch
        {
            source.Dispose();
            throw;
        }
    }

    private static decimal? Estimate(TokenPrice? price, UsageDetails? usage) =>
        price is not null && usage?.InputTokenCount is long input && usage.OutputTokenCount is long output
            && input >= 0 && output >= 0 ? input * price.Input / 1_000_000m + output * price.Output / 1_000_000m : null;

    private sealed class RoutedClient(SynapseClient owner, SynapseRequestOptions? options) : IChatClient
    {
        public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? chatOptions = null,
            CancellationToken cancellationToken = default) =>
            (await owner.ChatAsync(messages, options, chatOptions, cancellationToken).ConfigureAwait(false)).Response;

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? chatOptions = null, CancellationToken cancellationToken = default) =>
            owner.StreamAsync(messages, options, chatOptions, cancellationToken);

        public object? GetService(Type serviceType, object? serviceKey = null) =>
            serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

        public void Dispose() { }
    }
}
