using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

var fake = new ScriptedChatClient((_, options, _) =>
{
    if (options?.ResponseFormat is not ChatResponseFormatJson { Schema: not null })
    {
        throw new InvalidOperationException("The example expected native JSON Schema enforcement.");
    }

    return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant,
        """{"name":"Notebook","price":12.50,"currency":"EUR"}""")));
});
await using var ai = Synapse.Create().UseChatClient(new ModelDescriptor("demo", "fixture", "synthetic-model",
    ModelDestination.Local, ModelCapabilities.Chat | ModelCapabilities.NativeJsonSchema), fake).Build();

var product = await ai.AskAsync<Product>("Extract the product from: Notebook, 12.50 EUR.");
Console.WriteLine($"{product.Name}: {product.Price:F2} {product.Currency}");

public sealed record Product(string Name, decimal Price, string Currency);
