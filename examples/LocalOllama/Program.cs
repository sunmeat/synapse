using Sunmeat.Synapse;
using Sunmeat.Synapse.Ollama;

// Live local example: start the Ollama server and install a model yourself before running.
var model = Environment.GetEnvironmentVariable("SYNAPSE_OLLAMA_MODEL");
if (string.IsNullOrWhiteSpace(model))
{
    Console.WriteLine("Set SYNAPSE_OLLAMA_MODEL to a model already installed in your local Ollama server.");
    Console.WriteLine("Example: SYNAPSE_OLLAMA_MODEL=your-model dotnet run --project examples/LocalOllama");
    Console.WriteLine("Synapse does not start servers, pull models, or download weights.");
    return;
}

var endpoint = new Uri(Environment.GetEnvironmentVariable("OLLAMA_HOST") ?? "http://localhost:11434");
await using var ai = Synapse.Create()
    .UseOllama("local", endpoint, model)
    .Default("local")
    .Build();

Console.WriteLine("This is a live local inference request. Local computation consumes your machine resources; the server may be remote if OLLAMA_HOST is not loopback.");
Console.WriteLine(await ai.AskAsync("Explain interfaces in one sentence."));
