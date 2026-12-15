# Native AOT and trimming

Only the core smoke path is AOT/trim claims in this review. `examples/NativeAot` uses a small reflection-free `EchoChatClient` and core only, with `PublishAot=true`, invariant globalization and size optimization. The verified command is:

```powershell
dotnet publish examples/NativeAot/NativeAot.csproj -c Release -r win-x64 --self-contained true -o .tmp/aot-publish
.tmp/aot-publish/Sunmeat.Synapse.Example.NativeAot.exe
```

The native executable was published and executed on Windows 11 x64 with SDK 11.0.101; output was `fixture: Native AOT smoke test.` The publish emitted no linker/trim warnings. The [release checklist](release-checklist.md) records artifact size and exact date. No blanket AOT claim is made for provider SDKs, Microsoft.Extensions.AI adapter code, `AIFunctionFactory` reflection binding, arbitrary serializer types, or source-generated settings not tested.

Trimming smoke: the compiled QuickStart project was published self-contained trimmed for win-x64 and executed; results are recorded in the release checklist. This path uses the scripted Testing client and generic `JsonSerializer` defaults, so do not generalize its success to arbitrary user types or provider adapters. For AOT/trim user code:

- pass source-generated `JsonSerializerOptions` with `JsonSerializerIsReflectionEnabledByDefault=false` or `JsonTypeInfo<T>` to structured output;
- register tools with explicit source-generated metadata as supported by Microsoft.Extensions.AI; reflection-based `AIFunctionFactory` may be trimmed;
- prefer direct provider SDK code or a custom reflection-free `IChatClient` when the official SDK is not AOT-verified for your feature;
- test your own published RID and inspect linker warnings.

Synapse core avoids runtime assembly discovery, dynamic codegen and remote plugin loading. `Build()` takes registrations explicitly and creates immutable snapshots. Unsupported reflection/dynamic paths fail at runtime if disabled; do not disable warnings globally. Target frameworks `net8.0;net9.0;net10.0;net11.0` compiled cleanly, but runtime and AOT verification is limited to the documented environment.
