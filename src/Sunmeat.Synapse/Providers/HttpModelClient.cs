using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

internal sealed partial class HttpModelClient(Protocol protocol, Uri endpoint, string model, string? embeddingModel,
    string? key, HttpClient? transport, bool local, bool reportStreamUsage) :
    IChatClient, IEmbeddingGenerator<string, Embedding<float>>
{
    private const int ResponseLimit = 4 * 1024 * 1024;
    private static readonly HttpClient RemoteTransport = CreateTransport(true);
    private static readonly HttpClient LocalTransport = CreateTransport(false);
    private HttpClient Transport => transport ?? (local ? LocalTransport : RemoteTransport);

    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var (path, body) = ChatPayload(messages, options, stream: false);
        using var response = await SendAsync(path, body, cancellationToken).ConfigureAwait(false);
        using var document = await ReadDocumentAsync(response, cancellationToken).ConfigureAwait(false);
        var data = DecodeChat(document.RootElement, stream: false);
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, data.Text))
        {
            ModelId = model,
            FinishReason = data.Finish,
            Usage = data.Usage
        };
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var (path, body) = ChatPayload(messages, options, stream: true);
        using var response = await SendAsync(path, body, cancellationToken).ConfigureAwait(false);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var bounded = new BoundedReadStream(stream, ResponseLimit);
        using var reader = new StreamReader(bounded, new UTF8Encoding(false, true));
        var complete = false;
        var received = false;
        await foreach (var payload in ReadEventsAsync(reader, protocol == Protocol.Ollama, cancellationToken).ConfigureAwait(false))
        {
            if (payload == "[DONE]" && protocol == Protocol.OpenAI)
            {
                complete = true;
                break;
            }

            using var document = Parse(payload);
            var data = DecodeChat(document.RootElement, stream: true);
            complete |= data.Terminal;
            if (data.Text.Length > 0 || data.Usage is not null || data.Finish is not null)
            {
                received = true;
                var update = new ChatResponseUpdate(ChatRole.Assistant, data.Text) { ModelId = model, FinishReason = data.Finish };
                if (data.Usage is not null)
                {
                    update.Contents.Add(new UsageContent(data.Usage));
                }

                yield return update;
            }
        }

        if (!complete || !received)
        {
            throw Invalid("The provider stream ended without a complete response.");
        }
    }

    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (embeddingModel is null || options is not null)
        {
            throw new NotSupportedException("This adapter requires a configured embedding model and uses its default dimensions.");
        }

        var inputs = new JsonArray(values.Select(value => (JsonNode?)JsonValue.Create(value)).ToArray());
        var body = new JsonObject { ["model"] = embeddingModel, ["input"] = inputs };
        using var response = await SendAsync(protocol == Protocol.Ollama ? "api/embed" : "embeddings", body, cancellationToken)
            .ConfigureAwait(false);
        using var document = await ReadDocumentAsync(response, cancellationToken).ConfigureAwait(false);
        var root = document.RootElement;
        var vectors = protocol == Protocol.Ollama ? Field(root, "embeddings") : Field(root, "data");
        if (vectors.ValueKind != JsonValueKind.Array || vectors.GetArrayLength() != inputs.Count)
        {
            throw Invalid("The provider returned an unexpected number of embeddings.");
        }

        var entries = new Embedding<float>[inputs.Count];
        var index = 0;
        foreach (var vector in vectors.EnumerateArray())
        {
            var positionValue = Field(vector, "index");
            if (protocol != Protocol.Ollama && positionValue.ValueKind != JsonValueKind.Number)
            {
                throw Invalid("The embedding index is missing.");
            }

            int position = protocol == Protocol.Ollama ? index : positionValue.TryGetInt32(out var positionNumber) ? positionNumber : -1;
            var array = protocol == Protocol.Ollama ? vector : Field(vector, "embedding");
            if ((uint)position >= entries.Length || entries[position] is not null ||
                array.ValueKind != JsonValueKind.Array || array.GetArrayLength() == 0)
            {
                throw Invalid("The provider returned an invalid embedding.");
            }

            var numbers = new float[array.GetArrayLength()];
            int coordinate = 0;
            foreach (var number in array.EnumerateArray())
            {
                if (number.ValueKind != JsonValueKind.Number || !number.TryGetSingle(out var value) || !float.IsFinite(value))
                {
                    throw Invalid("The provider returned an invalid embedding coordinate.");
                }

                numbers[coordinate++] = value;
            }

            entries[position] = new Embedding<float>(numbers) { ModelId = embeddingModel };
            index++;
        }

        return new GeneratedEmbeddings<Embedding<float>>(entries)
        {
            Usage = protocol == Protocol.Ollama ? Counts(root, "prompt_eval_count", null, null)
                : Counts(Field(root, "usage"), "prompt_tokens", null, "total_tokens")
        };
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose() { }

    private async Task<HttpResponseMessage> SendAsync(string path, JsonObject body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, path))
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        };
        if (key is not null)
        {
            switch (protocol)
            {
                case Protocol.Anthropic:
                    request.Headers.Add("x-api-key", key);
                    break;
                case Protocol.Gemini:
                    request.Headers.Add("x-goog-api-key", key);
                    break;
                default:
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                    break;
            }
        }

        if (protocol == Protocol.Anthropic)
        {
            request.Headers.Add("anthropic-version", "2023-06-01");
        }

        HttpResponseMessage response;
        try
        {
            response = await Transport.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            throw new SynapseException(FailureKind.Unavailable, "The model endpoint could not be reached.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SynapseException(FailureKind.Unavailable, "The model endpoint did not respond in time.");
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            int status = (int)response.StatusCode;
            var kind = status switch
            {
                401 or 403 => FailureKind.Authentication,
                429 => FailureKind.RateLimited,
                408 or 500 or 502 or 503 or 504 or 529 => FailureKind.Unavailable,
                _ => FailureKind.Rejected
            };
            throw new SynapseException(kind, "The model endpoint returned an unsuccessful HTTP status.", status);
        }
    }

    private static async Task<JsonDocument> ReadDocumentAsync(HttpResponseMessage response, CancellationToken token)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var bounded = new BoundedReadStream(stream, ResponseLimit);
        try
        {
            return await JsonDocument.ParseAsync(bounded, cancellationToken: token).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            throw Invalid("The provider returned malformed JSON.");
        }
    }

    private static JsonDocument Parse(string payload)
    {
        try
        {
            return JsonDocument.Parse(payload);
        }
        catch (JsonException)
        {
            throw Invalid("The provider returned a malformed stream event.");
        }
    }

    private static async IAsyncEnumerable<string> ReadEventsAsync(StreamReader reader, bool ndjson,
        [EnumeratorCancellation] CancellationToken token)
    {
        var data = new StringBuilder();
        string? line;
        while ((line = await reader.ReadLineAsync(token).ConfigureAwait(false)) is not null)
        {
            if (ndjson)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    yield return line;
                }

                continue;
            }

            if (line.Length == 0 && data.Length > 0)
            {
                yield return data.ToString();
                data.Clear();
            }
            else if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                if (data.Length > 0)
                {
                    data.Append('\n');
                }

                data.Append(line.AsSpan(5).TrimStart(' '));
            }
        }
    }

    private static HttpClient CreateTransport(bool useProxy) => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = useProxy,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    })
    { Timeout = Timeout.InfiniteTimeSpan };

    private static SynapseException Invalid(string message) => new(FailureKind.InvalidResponse, message);
}
