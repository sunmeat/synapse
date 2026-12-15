using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

static Task<string> GetOrderStatusAsync(string orderId) =>
    Task.FromResult(orderId == "A-100" ? "Packed and awaiting courier" : "Unknown order");

var tool = AIFunctionFactory.Create(GetOrderStatusAsync, "get_order_status", "Returns the synthetic order status for an order ID.");
var fake = new ScriptedChatClient()
    .Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant,
        [new FunctionCallContent("call-1", "get_order_status", new Dictionary<string, object?> { ["orderId"] = "A-100" })]))
    {
        FinishReason = ChatFinishReason.ToolCalls
    })
    .Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Order A-100 is packed and awaiting the courier."))
    {
        FinishReason = ChatFinishReason.Stop
    });
await using var ai = Synapse.Create().UseChatClient(new ModelDescriptor("demo", "fixture", "synthetic-model",
    ModelDestination.Local, ModelCapabilities.Chat | ModelCapabilities.Tools), fake).Build();

var result = await ai.GenerateAsync("What is the status of order A-100?", new SynapseRequestOptions
{
    Tools = [tool],
    ToolExecution = ToolExecutionMode.Auto,
    MaxToolRounds = 3,
    ApproveToolCall = (request, _) =>
    {
        // A real application must authorize the caller and validate side effects here.
        Console.WriteLine($"Approval requested: {request.Function.Name} with {request.Call.Arguments?.Count ?? 0} argument(s).");
        return ValueTask.FromResult(true);
    }
});

Console.WriteLine(result.Text);
Console.WriteLine($"attempts={result.Attempts.Count}, invocations=1 (ledger is enforced internally)");
