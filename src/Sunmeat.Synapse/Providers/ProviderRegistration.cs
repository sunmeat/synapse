namespace Sunmeat.Synapse;

public sealed partial class SynapseBuilder
{
    /// <summary>Registers OpenAI Chat Completions and optionally a separately configured embedding model.</summary>
    public SynapseBuilder UseOpenAI(string alias, string apiKey, string model, string? embeddingModel = null,
        TokenPrice? price = null, HttpClient? transport = null) =>
        AddProvider(alias, model, embeddingModel, "openai", new("https://api.openai.com/v1/"),
            apiKey, Protocol.OpenAI, price, transport);

    /// <summary>Registers Anthropic Messages using an explicit Claude model.</summary>
    public SynapseBuilder UseAnthropic(string alias, string apiKey, string model, TokenPrice? price = null,
        HttpClient? transport = null) =>
        AddProvider(alias, model, null, "anthropic", new("https://api.anthropic.com/v1/"),
            apiKey, Protocol.Anthropic, price, transport);

    /// <summary>Registers Gemini Developer API using an explicit model ID without the models/ prefix.</summary>
    public SynapseBuilder UseGemini(string alias, string apiKey, string model, TokenPrice? price = null,
        HttpClient? transport = null) =>
        AddProvider(alias, model, null, "gemini", new("https://generativelanguage.googleapis.com/v1beta/"),
            apiKey, Protocol.Gemini, price, transport);

    /// <summary>Registers native Ollama chat and optionally a separately configured embedding model.</summary>
    public SynapseBuilder UseOllama(string alias, Uri endpoint, string model, string? embeddingModel = null,
        HttpClient? transport = null) =>
        AddProvider(alias, model, embeddingModel, "ollama", endpoint, null, Protocol.Ollama, null, transport);

    /// <summary>Registers a caller-trusted Chat Completions endpoint such as https://example.com/v1/.</summary>
    public SynapseBuilder UseOpenAICompatible(string alias, Uri endpoint, string model, string? apiKey = null,
        string? embeddingModel = null, TokenPrice? price = null, HttpClient? transport = null) =>
        AddProvider(alias, model, embeddingModel, "openai-compatible", endpoint, apiKey, Protocol.OpenAI, price, transport);

    private SynapseBuilder AddProvider(string alias, string model, string? embeddingModel, string provider, Uri endpoint,
        string? key, Protocol protocol, TokenPrice? price, HttpClient? transport)
    {
        Mutable();
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentNullException.ThrowIfNull(endpoint);
        if (!endpoint.IsAbsoluteUri || !(endpoint.Scheme == Uri.UriSchemeHttps || (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback))
            || endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0)
        {
            throw new ArgumentException("Use an HTTPS base endpoint without credentials, query or fragment. HTTP is allowed only on loopback.", nameof(endpoint));
        }

        if (provider is "openai" or "anthropic" or "gemini")
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
        }

        if (key?.Any(char.IsControl) == true)
        {
            throw new ArgumentException("The credential contains control characters.", nameof(key));
        }

        if (protocol == Protocol.Gemini && model.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
        {
            throw new ArgumentException("Use a bare Gemini model ID consisting of letters, digits, dots, dashes or underscores.", nameof(model));
        }

        if (embeddingModel is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(embeddingModel);
        }

        // Never select a scheme-relative path or borrow a key from another model registration.
        var normalized = new Uri(endpoint.AbsoluteUri.TrimEnd('/') + "/");
        var local = endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback;
        var client = new HttpModelClient(protocol, normalized, model, embeddingModel, key, transport, local,
            reportStreamUsage: provider == "openai");
        var capabilities = ModelCapabilities.Chat | ModelCapabilities.Streaming;
        if (embeddingModel is not null)
        {
            capabilities |= ModelCapabilities.Embeddings;
        }

        return Register(new(alias, provider, model, local ? ModelDestination.Local : ModelDestination.Remote,
            capabilities, price), new(client, false, embeddingModel is null ? null : client, false));
    }
}

internal enum Protocol { OpenAI, Anthropic, Gemini, Ollama }
