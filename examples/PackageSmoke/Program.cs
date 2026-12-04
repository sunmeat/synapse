using System.Net;
using System.Text;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

using var fixture = new ScriptedChatClient((_, _, _) =>
    Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, """{"ok":true}"""))));

var services = new ServiceCollection().AddSynapse(builder => builder.UseChatClient(
    new("fixture", "scripted", "offline", ModelDestination.Local, ModelCapabilities.Chat | ModelCapabilities.Streaming),
    fixture).WithBudget(new UsdBudget(1m)));

await using var scope = services.BuildServiceProvider();
var ai = scope.GetRequiredService<SynapseClient>();
var policy = new SynapseRequestOptions { LocalOnly = true, CostReservation = .1m };
Check(ai.Explain(policy).Single().Eligible);
Check((await ai.AskJsonAsync("Verify", value => value.GetProperty("ok").GetBoolean(), policy)).GetProperty("ok").GetBoolean());

var text = new StringBuilder();
await foreach (var update in ai.StreamAsync([new(ChatRole.User, "Verify")], policy))
{
    text.Append(update.Text);
}

Check(text.ToString() == """{"ok":true}""");
try
{
    await ai.AskAsync("Budget denial", policy with { CostReservation = 1m });
    throw new InvalidOperationException("Expected budget denial.");
}
catch (SynapseException error) when (error.Kind == FailureKind.BudgetDenied)
{
}

using var transport = new HttpClient(new FixtureHandler());
await using var local = Synapse.Create().UseOllama("local", new("http://localhost:11434/"), "fixture", transport: transport).Build();
Check(await local.AskAsync("Ping", new() { LocalOnly = true }) == "fixture only");

Console.WriteLine("Package smoke passed: routing, JSON, streaming, budget, DI and Ollama fixture.");

static void Check(bool condition)
{
    if (!condition)
    {
        throw new InvalidOperationException("Package smoke assertion failed.");
    }
}

sealed class FixtureHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri?.AbsolutePath != "/api/chat")
        {
            throw new InvalidOperationException("Unexpected fixture route.");
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"message":{"content":"fixture only"},"done":true,"done_reason":"stop"}""")
        });
    }
}
