using Microsoft.Extensions.AI;
using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

var fake = new ScriptedChatClient();
await using var ai = Synapse.Create()
    .UseChatClient(new ModelDescriptor("demo", "fixture", "synthetic-priced-model", ModelDestination.Local,
        ModelCapabilities.Chat)
    {
        Price = new TokenPrice(input: 1m, output: 100m),
        MaxOutputTokens = 1000
    }, fake)
    .Budget(budget => budget.Currency("USD").MaxPerRequest(0.05m).MaxPerDay(2m).RejectUnknownCost())
    .Build();

try
{
    await ai.GenerateAsync("This would reserve more than five cents.", chatOptions: new ChatOptions { MaxOutputTokens = 1000 });
}
catch (SynapseException error) when (error.Kind == FailureKind.BudgetExceeded)
{
    Console.WriteLine("Denied locally: " + error.Message);
    Console.WriteLine($"Provider calls: {fake.CallCount}; spent: {ai.Usage.GetSnapshot().SpentToday:F2} USD");
}

Console.WriteLine("Budgets are local admission controls, not a guarantee of a provider invoice.");
