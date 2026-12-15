using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.DependencyInjection;
using Sunmeat.Synapse.Testing;

// Offline-by-default ASP.NET Core example. Set SYNAPSE_DEMO_API_KEY before starting it.
var demoKey = Environment.GetEnvironmentVariable("SYNAPSE_DEMO_API_KEY");
if (string.IsNullOrWhiteSpace(demoKey))
{
    Console.Error.WriteLine("Set SYNAPSE_DEMO_API_KEY to start this authenticated offline example.");
    return;
}

const int maxPromptCharacters = 4000;
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 16 * 1024);
builder.Services.AddAuthorization();
builder.Services.AddSingleton<PerUserGate>();

var fake = new ScriptedChatClient((messages, _, _) =>
{
    var prompt = messages.LastOrDefault(message => message.Role == ChatRole.User)?.Text ?? string.Empty;
    return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant,
        "[offline synthetic demo] " + prompt[..Math.Min(prompt.Length, 120)]))
    {
        FinishReason = ChatFinishReason.Stop
    });
});
builder.Services.AddSynapse(synapse => synapse
    .UseChatClient(new ModelDescriptor("demo", "fixture", "synthetic-model", ModelDestination.Local,
        ModelCapabilities.Chat | ModelCapabilities.Streaming), fake, ownsClient: true)
    .Default("demo")
    .Budget(budget => budget.MaxPerDay(1m).RejectUnknownCost(false)));

var app = builder.Build();
app.Use(async (context, next) =>
{
    if (!context.Request.Headers.TryGetValue("X-Demo-Key", out var supplied)
        || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied.ToString()), Encoding.UTF8.GetBytes(demoKey)))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsync("Missing or invalid demo key.");
        return;
    }

    context.User = new ClaimsPrincipal(new ClaimsIdentity(
    [
        new Claim(ClaimTypes.NameIdentifier, "demo-user"),
        new Claim(ClaimTypes.Name, "demo-user"),
        new Claim(ClaimTypes.Role, "learner")
    ], "DemoKey"));
    await next();
});
app.UseAuthorization();

app.MapPost("/ask", async (HttpContext context, ISynapseClient ai, PerUserGate gate) =>
{
    if (!TryReadPrompt(await ReadBodyAsync(context.Request), out var prompt, out var error))
    {
        return Results.BadRequest(new { error });
    }

    var user = context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("Authenticated user is missing.");
    if (!gate.TryEnter(user))
    {
        return Results.Problem("Too many concurrent requests for this user.", statusCode: StatusCodes.Status429TooManyRequests);
    }

    try
    {
        var result = await ai.GenerateAsync(prompt, cancellationToken: context.RequestAborted);
        return Results.Json(new { answer = result.Text, alias = result.Alias, status = result.Status.ToString() });
    }
    catch (SynapseException exception)
    {
        var status = exception.Kind == FailureKind.BudgetExceeded ? StatusCodes.Status429TooManyRequests : StatusCodes.Status502BadGateway;
        return Results.Problem(exception.Message, statusCode: status, title: exception.Kind.ToString());
    }
    finally
    {
        gate.Exit(user);
    }
}).RequireAuthorization();

app.MapPost("/ask/stream", async (HttpContext context, ISynapseClient ai, PerUserGate gate) =>
{
    if (!TryReadPrompt(await ReadBodyAsync(context.Request), out var prompt, out var error))
    {
        await Results.BadRequest(new { error }).ExecuteAsync(context);
        return;
    }

    var user = context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("Authenticated user is missing.");
    if (!gate.TryEnter(user))
    {
        await Results.Problem("Too many concurrent requests for this user.", statusCode: StatusCodes.Status429TooManyRequests).ExecuteAsync(context);
        return;
    }

    try
    {
        context.Response.ContentType = "text/event-stream";
        context.Response.Headers.CacheControl = "no-cache";
        await context.Response.StartAsync(context.RequestAborted);
        await foreach (var update in ai.StreamAsync(prompt, cancellationToken: context.RequestAborted))
        {
            var payload = new
            {
                done = update.IsFinal,
                delta = update.IsFinal ? null : update.TextDelta,
                status = update.IsFinal ? update.Status?.ToString() : null
            };
            await context.Response.WriteAsync("data: " + JsonSerializer.Serialize(payload) + "\n\n", context.RequestAborted);
            await context.Response.Body.FlushAsync(context.RequestAborted);
        }
    }
    catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
    {
        // The client disconnected. No provider result is buffered or retried.
    }
    finally
    {
        gate.Exit(user);
    }
}).RequireAuthorization();

if (app.Environment.IsDevelopment())
{
    Console.WriteLine("Offline demo only. Replace the fixture with a server-side provider registration before production use.");
}

app.Run();

static async Task<string?> ReadBodyAsync(HttpRequest request)
{
    if (request.ContentLength is > 16 * 1024)
    {
        return null;
    }

    try
    {
        using var document = await JsonDocument.ParseAsync(request.Body, cancellationToken: request.HttpContext.RequestAborted);
        return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("prompt", out var value)
            && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
    catch (JsonException)
    {
        return null;
    }
}

bool TryReadPrompt(string? prompt, out string value, out string? error)
{
    value = prompt?.Trim() ?? string.Empty;
    if (value.Length == 0)
    {
        error = "A non-empty prompt is required.";
        return false;
    }

    if (value.Length > maxPromptCharacters)
    {
        error = $"Prompt exceeds {maxPromptCharacters} characters.";
        return false;
    }

    error = null;
    return true;
}

internal sealed class PerUserGate
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> gates = new(StringComparer.Ordinal);

    public bool TryEnter(string user)
    {
        var gate = gates.GetOrAdd(user, _ => new SemaphoreSlim(2, 2));
        return gate.Wait(0);
    }

    public void Exit(string user) => gates[user].Release();
}
