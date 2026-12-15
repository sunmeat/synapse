using Sunmeat.Synapse;
using Sunmeat.Synapse.Testing;

using var primary = new ScriptedChatClient().Respond("Dependency injection passes dependencies instead of constructing them.", 12, 9);
using var local = new ScriptedChatClient().Respond("DI lets a class receive the services it needs.", 8, 7);
await using var ai = Synapse.Create()
    .UseChatClient(new ModelDescriptor("cloud", "fixture", "cloud-model", ModelDestination.Remote,
        ModelCapabilities.Chat | ModelCapabilities.UsageReporting)
    { Price = new TokenPrice(1m, 2m) }, primary)
    .UseChatClient(new ModelDescriptor("local", "fixture", "local-model", ModelDestination.Local,
        ModelCapabilities.Chat | ModelCapabilities.UsageReporting), local)
    .Default("cloud")
    .Build();

var comparison = await ai.CompareAsync("Explain dependency injection.", ["cloud", "local"], maxParallelism: 2);
foreach (var item in comparison)
{
    Console.WriteLine(item.Succeeded
        ? $"[{item.Alias}] {item.Response!.Text} (input={item.Response.Usage.InputTokens}, cost={item.Response.Cost.Amount?.ToString("0.######") ?? "unknown"})"
        : $"[{item.Alias}] failed: {item.Error!.Kind}");
}

Console.WriteLine("Results are separate; agreement is not proof of correctness.");
