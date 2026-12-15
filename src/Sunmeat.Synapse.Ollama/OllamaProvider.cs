using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse.Ollama;

/// <summary>Explicit configuration for one native Ollama endpoint and model.</summary>
public sealed record OllamaOptions
{
    /// <summary>Optional embedding model ID served by the same Ollama endpoint.</summary>
    public string? EmbeddingModel { get; init; }

    /// <summary>Caller-supplied chat rates. Local computation cost is unknown unless the application supplies rates.</summary>
    public TokenPrice? Price { get; init; }

    /// <summary>Caller-supplied embedding rates.</summary>
    public TokenPrice? EmbeddingPrice { get; init; }

    /// <summary>Optional caller-owned HttpClient transport. Synapse does not dispose it.</summary>
    public HttpClient? Transport { get; init; }

    /// <summary>Optional bearer token for an explicitly configured remote/cloud Ollama endpoint.</summary>
    public string? ApiKey { get; init; }

    /// <summary>Declared capabilities for this concrete server/model registration.</summary>
    public ModelCapabilities Capabilities { get; init; } = DefaultCapabilities;

    /// <summary>Capabilities explicitly marked unknown.</summary>
    public ModelCapabilities UnknownCapabilities { get; init; }

    /// <summary>Capabilities that are experimental for the chosen model.</summary>
    public ModelCapabilities ExperimentalCapabilities { get; init; }

    /// <summary>Optional application-verified context window in tokens.</summary>
    public int? ContextWindowTokens { get; init; }

    /// <summary>Optional application-verified maximum output tokens.</summary>
    public int? MaxOutputTokens { get; init; }

    /// <summary>Optional deployment label.</summary>
    public string? Deployment { get; init; }

    /// <summary>Optional region or residency label.</summary>
    public string? Region { get; init; }

    /// <summary>Optional application-supplied provenance label.</summary>
    public string? Provenance { get; init; }

    /// <summary>Optional date when the application verified the declarations.</summary>
    public DateTimeOffset? LastVerified { get; init; }

    /// <summary>
    /// Adapter-level capabilities for the native transport: chat, streaming, tools, JSON mode, native schema format,
    /// image content, system messages, usage reporting, and optional embeddings. Model-specific support varies.
    /// </summary>
    public const ModelCapabilities DefaultCapabilities =
        ModelCapabilities.Chat | ModelCapabilities.Streaming | ModelCapabilities.Tools | ModelCapabilities.JsonMode
        | ModelCapabilities.NativeJsonSchema | ModelCapabilities.Vision | ModelCapabilities.SystemRole
        | ModelCapabilities.UsageReporting;
}

/// <summary>Registers native Ollama chat and optional embeddings. No server start, download, or model pull is performed.</summary>
public static class OllamaProviderExtensions
{
    /// <summary>Registers one explicit Ollama model alias. HTTPS is required for non-loopback endpoints.</summary>
    public static SynapseBuilder UseOllama(
        this SynapseBuilder builder,
        string alias,
        Uri endpoint,
        string model,
        OllamaOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        options ??= new OllamaOptions();
        var baseUri = SynapseEndpointPolicy.ValidateBaseUri(endpoint);
        var normalized = new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/");
        if (normalized.AbsolutePath.EndsWith("/api/", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Specify the Ollama server base URI, not an /api endpoint.", nameof(endpoint));
        }

        if (options.EmbeddingModel is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(options.EmbeddingModel);
        }

        var local = SynapseEndpointPolicy.IsLoopback(normalized);
        var adapter = new OllamaChatClient(normalized, model, options.EmbeddingModel, options.Transport,
            options.ApiKey, local);
        var capabilities = options.Capabilities;
        if (options.EmbeddingModel is not null)
        {
            capabilities |= ModelCapabilities.Embeddings;
        }

        var descriptor = new ModelDescriptor(alias, "ollama", model, local ? ModelDestination.Local : ModelDestination.Remote,
            capabilities)
        {
            EndpointId = normalized.Authority,
            Deployment = options.Deployment ?? model,
            UnknownCapabilities = options.UnknownCapabilities,
            ExperimentalCapabilities = options.ExperimentalCapabilities,
            ContextWindowTokens = options.ContextWindowTokens,
            MaxOutputTokens = options.MaxOutputTokens,
            Price = options.Price,
            EmbeddingPrice = options.EmbeddingPrice ?? (options.EmbeddingModel == model ? options.Price : null),
            Region = options.Region,
            Provenance = options.Provenance ?? "Sunmeat.Synapse.Ollama 1.0.0 / native Ollama HTTP protocol",
            LastVerified = options.LastVerified
        };
        return builder.UseChatClient(descriptor, adapter, ownsClient: true,
            embeddings: options.EmbeddingModel is null ? null : adapter,
            ownsEmbeddings: options.EmbeddingModel is not null);
    }
}

internal sealed class OllamaChatClient : IChatClient, IEmbeddingGenerator<string, Embedding<float>>
{
    private const int MaximumResponseBytes = 8 * 1024 * 1024;
    private const int MaximumStreamBytes = 16 * 1024 * 1024;
    private readonly Uri endpoint;
    private readonly string model;
    private readonly string? embeddingModel;
    private readonly HttpClient transport;
    private readonly bool ownsTransport;
    private readonly string? apiKey;
    private int generatedCallId;

    public OllamaChatClient(Uri endpoint, string model, string? embeddingModel, HttpClient? transport, string? apiKey, bool local)
    {
        this.endpoint = endpoint;
        this.model = model;
        this.embeddingModel = embeddingModel;
        this.apiKey = apiKey;
        if (apiKey is not null && (apiKey.Length == 0 || apiKey.Any(char.IsControl)))
        {
            throw new ArgumentException("The Ollama API key must be non-empty and contain no control characters.", nameof(apiKey));
        }

        if (transport is null)
        {
            var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                ConnectTimeout = TimeSpan.FromSeconds(15)
            };
            transport = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            ownsTransport = true;
        }

        this.transport = transport;
    }

    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var body = BuildChatPayload(messages, options, stream: false);
        using var response = await SendAsync("api/chat", body, cancellationToken).ConfigureAwait(false);
        using var bounded = new BoundedReadStream(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
            MaximumResponseBytes);
        try
        {
            using var document = await System.Text.Json.JsonDocument.ParseAsync(bounded, cancellationToken: cancellationToken).ConfigureAwait(false);
            return DecodeResponse(document.RootElement);
        }
        catch (System.Text.Json.JsonException)
        {
            throw new SynapseException(FailureKind.InvalidResponse, "The Ollama server returned malformed JSON.");
        }
        catch (IOException)
        {
            throw new SynapseException(FailureKind.InvalidResponse, "The Ollama response exceeded the configured byte limit or ended unexpectedly.");
        }
        catch (DecoderFallbackException)
        {
            throw new SynapseException(FailureKind.InvalidResponse, "The Ollama response contained invalid UTF-8.");
        }
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var body = BuildChatPayload(messages, options, stream: true);
        using var response = await SendAsync("api/chat", body, cancellationToken).ConfigureAwait(false);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var bounded = new BoundedReadStream(stream, MaximumStreamBytes);
        using var reader = new StreamReader(bounded, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false,
            bufferSize: 4096, leaveOpen: false);
        var done = false;
        var received = false;
        while (true)
        {
            string? line;
            try
            {
                line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (DecoderFallbackException)
            {
                throw new SynapseException(FailureKind.InvalidResponse, "The Ollama stream contained invalid UTF-8.");
            }
            catch (IOException)
            {
                throw new SynapseException(FailureKind.InvalidResponse, "The Ollama stream exceeded the configured byte limit or was interrupted.");
            }

            if (line is null)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            System.Text.Json.JsonDocument document;
            try
            {
                document = System.Text.Json.JsonDocument.Parse(line);
            }
            catch (System.Text.Json.JsonException)
            {
                throw new SynapseException(FailureKind.InvalidResponse, "The Ollama stream contained malformed NDJSON.");
            }

            using (document)
            {
                var root = document.RootElement;
                ThrowIfError(root);
                if (!root.TryGetProperty("message", out var message) || message.ValueKind != System.Text.Json.JsonValueKind.Object)
                {
                    throw new SynapseException(FailureKind.InvalidResponse, "The Ollama stream event is missing a message.");
                }

                var contents = new List<AIContent>();
                if (Text(message, "thinking") is { Length: > 0 } thinking)
                {
                    contents.Add(new TextReasoningContent(thinking));
                }

                if (Text(message, "content") is { Length: > 0 } text)
                {
                    contents.Add(new TextContent(text));
                }

                if (message.TryGetProperty("tool_calls", out var toolCalls) && toolCalls.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    foreach (var call in DecodeToolCalls(toolCalls))
                    {
                        contents.Add(call);
                    }
                }

                done = root.TryGetProperty("done", out var doneValue) && doneValue.ValueKind == System.Text.Json.JsonValueKind.True;
                if (done)
                {
                    var usage = DecodeUsage(root);
                    if (usage is not null)
                    {
                        contents.Add(new UsageContent(usage));
                    }
                }

                var finish = done ? DecodeFinish(root) : null;
                var update = contents.Count == 0
                    ? new ChatResponseUpdate(ChatRole.Assistant, [])
                    : new ChatResponseUpdate(ChatRole.Assistant, contents);
                update.ModelId = Text(root, "model") ?? model;
                update.FinishReason = finish;
                update.CreatedAt = DateTimeOffset.TryParse(Text(root, "created_at"), System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal, out var created) ? created : null;
                received = true;
                yield return update;
            }

            if (done)
            {
                break;
            }
        }

        if (!done || !received)
        {
            throw new SynapseException(FailureKind.InvalidResponse, "The Ollama stream ended before its final done event.");
        }
    }

    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (embeddingModel is null)
        {
            throw new NotSupportedException("This Ollama registration has no embedding model configured.");
        }

        if (options is not null)
        {
            throw new NotSupportedException("The native Ollama embedding adapter uses the configured model and does not accept per-call options.");
        }

        var inputs = values.ToArray();
        if (inputs.Length == 0)
        {
            throw new ArgumentException("Supply at least one embedding input.", nameof(values));
        }

        var body = new Dictionary<string, object?>
        {
            ["model"] = embeddingModel,
            ["input"] = inputs
        };
        using var response = await SendAsync("api/embed", body, cancellationToken).ConfigureAwait(false);
        using var bounded = new BoundedReadStream(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
            MaximumResponseBytes);
        try
        {
            using var document = await System.Text.Json.JsonDocument.ParseAsync(bounded, cancellationToken: cancellationToken).ConfigureAwait(false);
            var root = document.RootElement;
            ThrowIfError(root);
            if (!root.TryGetProperty("embeddings", out var vectors) || vectors.ValueKind != System.Text.Json.JsonValueKind.Array
                || vectors.GetArrayLength() != inputs.Length)
            {
                throw new SynapseException(FailureKind.InvalidResponse, "The Ollama server returned an unexpected number of embeddings.");
            }

            var entries = new List<Embedding<float>>(inputs.Length);
            foreach (var vector in vectors.EnumerateArray())
            {
                if (vector.ValueKind != System.Text.Json.JsonValueKind.Array || vector.GetArrayLength() == 0)
                {
                    throw new SynapseException(FailureKind.InvalidResponse, "The Ollama server returned an empty or malformed embedding.");
                }

                var coordinates = new float[vector.GetArrayLength()];
                var index = 0;
                foreach (var coordinate in vector.EnumerateArray())
                {
                    if (!coordinate.TryGetSingle(out var number) || !float.IsFinite(number))
                    {
                        throw new SynapseException(FailureKind.InvalidResponse, "The Ollama server returned a non-finite embedding coordinate.");
                    }

                    coordinates[index++] = number;
                }

                entries.Add(new Embedding<float>(coordinates) { ModelId = embeddingModel });
            }

            var generated = new GeneratedEmbeddings<Embedding<float>>(entries);
            if (root.TryGetProperty("prompt_eval_count", out var count) && count.TryGetInt64(out var reported) && reported >= 0)
            {
                generated.Usage = new UsageDetails { InputTokenCount = reported };
            }

            return generated;
        }
        catch (System.Text.Json.JsonException)
        {
            throw new SynapseException(FailureKind.InvalidResponse, "The Ollama server returned malformed JSON.");
        }
        catch (IOException)
        {
            throw new SynapseException(FailureKind.InvalidResponse, "The Ollama embedding response exceeded the byte limit or ended unexpectedly.");
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        return serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose()
    {
        if (ownsTransport)
        {
            transport.Dispose();
        }
    }

    private Dictionary<string, object?> BuildChatPayload(IEnumerable<ChatMessage> messages, ChatOptions? options, bool stream)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (options?.ModelId is not null)
        {
            throw new SynapseException(FailureKind.InvalidRequest,
                "The Ollama registration fixes the model; set SynapseRequestOptions.Model instead of ChatOptions.ModelId.");
        }

        if (options?.AdditionalProperties is { Count: > 0 } || options?.RawRepresentationFactory is not null
            || options?.ConversationId is not null || options?.ContinuationToken is not null || options?.Reasoning is not null
            || options?.AllowBackgroundResponses is true)
        {
            throw new SynapseException(FailureKind.CapabilityUnsupported,
                "The native Ollama adapter does not support one or more supplied ChatOptions.");
        }

        var items = new List<Dictionary<string, object?>>();
        var functionNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var message in messages)
        {
            if (message is null || message.Contents.Count == 0)
            {
                throw new SynapseException(FailureKind.InvalidRequest, "Every Ollama message must contain at least one content part.");
            }

            if (message.Role != ChatRole.System && message.Role != ChatRole.User && message.Role != ChatRole.Assistant
                && message.Role != ChatRole.Tool)
            {
                throw new SynapseException(FailureKind.CapabilityUnsupported,
                    "The native Ollama adapter accepts system, user, assistant and tool roles only.");
            }

            var content = new StringBuilder();
            var images = new List<string>();
            var calls = new List<Dictionary<string, object?>>();
            var toolResult = (FunctionResultContent?)null;
            foreach (var part in message.Contents)
            {
                switch (part)
                {
                    case TextContent text:
                        content.Append(text.Text);
                        break;
                    case DataContent data when data.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                                                      && message.Role == ChatRole.User:
                        if (data.Data.IsEmpty || data.Data.Length > 10 * 1024 * 1024)
                        {
                            throw new SynapseException(FailureKind.InvalidRequest, "Ollama image input is empty or exceeds ten MiB.");
                        }

                        images.Add(Convert.ToBase64String(data.Data.Span));
                        break;
                    case DataContent:
                        throw new SynapseException(FailureKind.CapabilityUnsupported,
                            "The native Ollama adapter accepts image/* data content from user messages; use a compatible IChatClient for other content.");
                    case FunctionCallContent call when message.Role == ChatRole.Assistant:
                        if (string.IsNullOrWhiteSpace(call.Name) || string.IsNullOrWhiteSpace(call.CallId) || call.Arguments is null)
                        {
                            throw new SynapseException(FailureKind.InvalidRequest, "An assistant function call is malformed.");
                        }

                        functionNames[call.CallId] = call.Name;
                        calls.Add(new Dictionary<string, object?>
                        {
                            ["function"] = new Dictionary<string, object?> { ["name"] = call.Name, ["arguments"] = call.Arguments }
                        });
                        break;
                    case FunctionResultContent result when message.Role == ChatRole.Tool:
                        if (toolResult is not null)
                        {
                            throw new SynapseException(FailureKind.InvalidRequest, "The native Ollama tool message accepts one function result.");
                        }

                        toolResult = result;
                        break;
                    case UsageContent:
                        break;
                    default:
                        throw new SynapseException(FailureKind.CapabilityUnsupported,
                            "The native Ollama adapter does not support this content part or role combination.");
                }
            }

            if (message.Role == ChatRole.Tool)
            {
                if (toolResult is null || string.IsNullOrWhiteSpace(toolResult.CallId))
                {
                    throw new SynapseException(FailureKind.InvalidRequest, "An Ollama tool message requires a FunctionResultContent with a call ID.");
                }

                var text = toolResult.Result is string resultText ? resultText
                    : System.Text.Json.JsonSerializer.Serialize(toolResult.Result);
                if (Encoding.UTF8.GetByteCount(text) > 1024 * 1024)
                {
                    throw new SynapseException(FailureKind.InvalidRequest, "The Ollama tool result exceeds the adapter byte limit.");
                }

                var toolMessage = new Dictionary<string, object?> { ["role"] = "tool", ["content"] = text };
                if (functionNames.TryGetValue(toolResult.CallId, out var name))
                {
                    toolMessage["tool_name"] = name;
                }

                items.Add(toolMessage);
                continue;
            }

            var item = new Dictionary<string, object?> { ["role"] = message.Role.Value, ["content"] = content.ToString() };
            if (images.Count > 0)
            {
                item["images"] = images;
            }

            if (calls.Count > 0)
            {
                item["tool_calls"] = calls;
            }

            items.Add(item);
        }

        if (items.Count == 0)
        {
            throw new SynapseException(FailureKind.InvalidRequest, "Provide at least one conversation message.");
        }

        if (!string.IsNullOrEmpty(options?.Instructions))
        {
            items.Insert(0, new Dictionary<string, object?> { ["role"] = "system", ["content"] = options.Instructions });
        }

        var body = new Dictionary<string, object?>
        {
            ["model"] = model,
            ["messages"] = items,
            ["stream"] = stream
        };
        var generation = new Dictionary<string, object?>();
        if (options?.Temperature is { } temperature)
        {
            if (!float.IsFinite(temperature))
            {
                throw new SynapseException(FailureKind.InvalidRequest, "Temperature must be finite.");
            }

            generation["temperature"] = temperature;
        }

        if (options?.MaxOutputTokens is { } max)
        {
            generation["num_predict"] = max;
        }

        if (options?.TopP is { } topP) generation["top_p"] = topP;
        if (options?.TopK is { } topK) generation["top_k"] = topK;
        if (options?.Seed is { } seed) generation["seed"] = seed;
        if (options?.FrequencyPenalty is { } frequency) generation["frequency_penalty"] = frequency;
        if (options?.PresencePenalty is { } presence) generation["presence_penalty"] = presence;
        if (options?.StopSequences is { Count: > 0 } stops) generation["stop"] = stops.ToArray();
        if (generation.Count > 0)
        {
            body["options"] = generation;
        }

        if (options?.ResponseFormat is ChatResponseFormatJson json)
        {
            body["format"] = json.Schema is { } schema ? schema : "json";
        }
        else if (options?.ResponseFormat is not null && options.ResponseFormat != ChatResponseFormat.Text)
        {
            throw new SynapseException(FailureKind.CapabilityUnsupported, "The native Ollama adapter supports text, JSON mode, and JSON Schema format.");
        }

        if (options?.Tools is { Count: > 0 } tools)
        {
            var declarations = new List<Dictionary<string, object?>>();
            foreach (var tool in tools)
            {
                if (tool is not AIFunctionDeclaration declaration)
                {
                    throw new SynapseException(FailureKind.CapabilityUnsupported, "The native Ollama adapter supports function declarations only.");
                }

                declarations.Add(new Dictionary<string, object?>
                {
                    ["type"] = "function",
                    ["function"] = new Dictionary<string, object?>
                    {
                        ["name"] = declaration.Name,
                        ["description"] = declaration.Description ?? string.Empty,
                        ["parameters"] = declaration.JsonSchema
                    }
                });
            }

            body["tools"] = declarations;
        }

        return body;
    }

    private ChatResponse DecodeResponse(System.Text.Json.JsonElement root)
    {
        ThrowIfError(root);
        if (!root.TryGetProperty("message", out var message) || message.ValueKind != System.Text.Json.JsonValueKind.Object)
        {
            throw new SynapseException(FailureKind.InvalidResponse, "The Ollama response is missing a message.");
        }

        if (root.TryGetProperty("done", out var done) && done.ValueKind != System.Text.Json.JsonValueKind.True)
        {
            throw new SynapseException(FailureKind.InvalidResponse, "The non-streaming Ollama response is not marked done.");
        }

        var contents = new List<AIContent>();
        if (Text(message, "thinking") is { Length: > 0 } thinking)
        {
            contents.Add(new TextReasoningContent(thinking));
        }

        if (Text(message, "content") is { Length: > 0 } text)
        {
            contents.Add(new TextContent(text));
        }

        if (message.TryGetProperty("tool_calls", out var calls) && calls.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            contents.AddRange(DecodeToolCalls(calls));
        }

        if (contents.Count == 0)
        {
            contents.Add(new TextContent(string.Empty));
        }

        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, contents))
        {
            ModelId = Text(root, "model") ?? model,
            FinishReason = DecodeFinish(root),
            Usage = DecodeUsage(root),
            CreatedAt = DateTimeOffset.TryParse(Text(root, "created_at"), System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal, out var created) ? created : null
        };
        return response;
    }

    private IEnumerable<FunctionCallContent> DecodeToolCalls(System.Text.Json.JsonElement array)
    {
        var position = 0;
        foreach (var call in array.EnumerateArray())
        {
            var function = call.TryGetProperty("function", out var value) ? value : default;
            var name = Text(function, "name");
            if (string.IsNullOrWhiteSpace(name) || !function.TryGetProperty("arguments", out var arguments)
                || arguments.ValueKind != System.Text.Json.JsonValueKind.Object)
            {
                throw new SynapseException(FailureKind.InvalidResponse, "The Ollama response contained a malformed tool call.");
            }

            var id = Text(call, "id");
            if (string.IsNullOrWhiteSpace(id))
            {
                id = "ollama_call_" + Interlocked.Increment(ref generatedCallId).ToString(System.Globalization.CultureInfo.InvariantCulture) + "_" + position;
            }

            Dictionary<string, object?>? parsed;
            try
            {
                parsed = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object?>>(arguments.GetRawText());
            }
            catch (System.Text.Json.JsonException)
            {
                throw new SynapseException(FailureKind.InvalidResponse, "The Ollama response contained malformed tool arguments.");
            }

            if (parsed is null)
            {
                throw new SynapseException(FailureKind.InvalidResponse, "The Ollama response contained empty tool arguments.");
            }

            yield return new FunctionCallContent(id, name, parsed);
            position++;
        }
    }

    private static ChatFinishReason? DecodeFinish(System.Text.Json.JsonElement root)
    {
        var reason = Text(root, "done_reason");
        if (reason == "length")
        {
            return ChatFinishReason.Length;
        }

        if (root.TryGetProperty("message", out var message) && message.TryGetProperty("tool_calls", out var calls)
            && calls.ValueKind == System.Text.Json.JsonValueKind.Array && calls.GetArrayLength() > 0)
        {
            return ChatFinishReason.ToolCalls;
        }

        return string.IsNullOrEmpty(reason) || reason == "stop" ? ChatFinishReason.Stop : new ChatFinishReason(reason);
    }

    private static UsageDetails? DecodeUsage(System.Text.Json.JsonElement root)
    {
        long? input = root.TryGetProperty("prompt_eval_count", out var prompt) && prompt.TryGetInt64(out var promptCount) && promptCount >= 0
            ? promptCount : null;
        long? output = root.TryGetProperty("eval_count", out var eval) && eval.TryGetInt64(out var evalCount) && evalCount >= 0
            ? evalCount : null;
        return input is null && output is null ? null : new UsageDetails { InputTokenCount = input, OutputTokenCount = output };
    }

    private static void ThrowIfError(System.Text.Json.JsonElement root)
    {
        if (root.ValueKind != System.Text.Json.JsonValueKind.Object)
        {
            throw new SynapseException(FailureKind.InvalidResponse, "The Ollama response root is not a JSON object.");
        }

        if (root.TryGetProperty("error", out var error) && error.ValueKind != System.Text.Json.JsonValueKind.Null)
        {
            throw new SynapseException(FailureKind.ProviderUnavailable, "The Ollama server returned a protocol error.");
        }
    }

    private static string? Text(System.Text.Json.JsonElement value, string key) =>
        value.ValueKind == System.Text.Json.JsonValueKind.Object && value.TryGetProperty(key, out var property)
        && property.ValueKind == System.Text.Json.JsonValueKind.String ? property.GetString() : null;

    private async Task<HttpResponseMessage> SendAsync(string relativePath, Dictionary<string, object?> body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, relativePath))
        {
            Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        if (apiKey is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        HttpResponseMessage response;
        try
        {
            response = await transport.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            throw new SynapseException(FailureKind.Transport, "The Ollama endpoint could not be reached.",
                exception.StatusCode is { } code ? (int)code : null);
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        var status = (int)response.StatusCode;
        string? retryAfter = response.Headers.RetryAfter is { } header
            ? header.Delta?.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)
              ?? header.Date?.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            : null;
        response.Dispose();
        throw SynapseErrorMapper.FromStatus(status, "Ollama", retryAfter);
    }
}

internal sealed class BoundedReadStream : Stream
{
    private readonly Stream inner;
    private readonly long limit;
    private long read;

    public BoundedReadStream(Stream inner, long limit)
    {
        this.inner = inner;
        this.limit = limit;
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => read; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
    public override int Read(Span<byte> buffer)
    {
        if (read >= limit)
        {
            throw new IOException("The bounded response exceeded its byte limit.");
        }

        var allowed = (int)Math.Min(buffer.Length, limit - read);
        var got = inner.Read(buffer[..allowed]);
        read += got;
        return got;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (read >= limit)
        {
            throw new IOException("The bounded response exceeded its byte limit.");
        }

        var allowed = (int)Math.Min(buffer.Length, limit - read);
        var got = await inner.ReadAsync(buffer[..allowed], cancellationToken).ConfigureAwait(false);
        read += got;
        return got;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        await inner.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }
}
