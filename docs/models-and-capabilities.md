# Models and capabilities

`ModelDescriptor` is immutable, credential-free metadata. Required positional fields are alias, provider, explicit model ID, destination and capability flags. Optional fields include `EndpointId`, `Deployment`, `UnknownCapabilities`, `ExperimentalCapabilities`, context window, max output, `Price`, `EmbeddingPrice`, region, provenance and verification date.

```csharp
var descriptor = ai.Models.Get("primary");
var state = descriptor.GetCapabilityState(ModelCapabilities.NativeJsonSchema);
var matching = ai.Models.Find(new ModelRequirements
{
    Streaming = true,
    StructuredOutput = true,
    MinimumContextTokens = 32_000,
    DataPolicy = DataPolicy.LocalOnly
});
```

`ModelCapabilities` flags: `Chat`, `Streaming`, `Tools`, `ParallelTools`, `JsonMode`, `NativeJsonSchema`, `Vision`, `Embeddings`, `Reasoning`, `SystemRole`, `DeveloperRole`, `UsageReporting`, `ProviderTools`. `CapabilityState` is `Supported`, `Unsupported`, `Unknown`, `Experimental`; only `Supported` passes a requirement. Unknown is never treated as yes. `Find` filters descriptors immutably and makes no request.

`ModelRequirements` convenience booleans map to flags: `StructuredOutput` requires either native schema or JSON mode; other booleans require their matching capability. `RequiredCapabilities` adds explicit flags. Unknown context falls closed when a minimum is required. Registry is a snapshot created by `Build()`. Remote discovery/model listing and atomic reload are not implemented in 1.0.0; model-capability claims are application-declared provenance. No exhaustive model-name enum is used. Future model IDs work when explicitly configured with honestly declared capabilities.
