using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Sunmeat.Synapse.ProviderContractTests;

internal sealed record CapturedRequest(string Method, Uri Uri, string Body, string? Authorization, IReadOnlyDictionary<string, string> Headers);

internal sealed class FixtureTransport : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, string, CancellationToken, Task<HttpResponseMessage>> responder;

    public FixtureTransport(Func<HttpRequestMessage, string, CancellationToken, Task<HttpResponseMessage>> responder)
    {
        this.responder = responder;
    }

    public List<CapturedRequest> Requests { get; } = [];

    public HttpClient CreateClient() => new(this) { Timeout = Timeout.InfiniteTimeSpan };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var headers = request.Headers.ToDictionary(header => header.Key, header => string.Join(",", header.Value), StringComparer.OrdinalIgnoreCase);
        Requests.Add(new CapturedRequest(request.Method.Method, request.RequestUri!, body,
            request.Headers.Authorization?.ToString(), headers));
        return await responder(request, body, cancellationToken).ConfigureAwait(false);
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new ReplayContent(json, "application/json") };

    public static HttpResponseMessage Sse(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new ReplayContent(body, "text/event-stream") };

    public static HttpResponseMessage Ndjson(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new ReplayContent(body, "application/x-ndjson") };

    public static JsonElement ParseBody(CapturedRequest request) => JsonDocument.Parse(request.Body).RootElement.Clone();
}

/// <summary>A replayable in-memory HTTP body. It returns a fresh stream on each read so SDK response disposal is safe.</summary>
internal sealed class ReplayContent : HttpContent
{
    private readonly byte[] bytes;

    public ReplayContent(string body, string mediaType)
    {
        bytes = Encoding.UTF8.GetBytes(body);
        Headers.ContentType = new MediaTypeHeaderValue(mediaType) { CharSet = "utf-8" };
    }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
        stream.WriteAsync(bytes, 0, bytes.Length);

    protected override Task<Stream> CreateContentReadStreamAsync() =>
        Task.FromResult<Stream>(new NonSeekableContentStream(bytes, readOnly: true));

    protected override bool TryComputeLength(out long length)
    {
        length = bytes.Length;
        return true;
    }
}

internal sealed class NonSeekableContentStream(byte[] bytes, bool readOnly) : MemoryStream(bytes, writable: !readOnly)
{
    public override bool CanSeek => false;
}

public sealed record Product(string Name, decimal Price, string Currency);

internal static class ProviderTestSupport
{
    public static async Task<List<SynapseStreamUpdate>> CollectAsync(SynapseRequestOptions options, Func<Task<IAsyncEnumerable<SynapseStreamUpdate>>> factory)
    {
        var updates = new List<SynapseStreamUpdate>();
        await foreach (var update in await factory())
        {
            updates.Add(update);
        }

        return updates;
    }
}
