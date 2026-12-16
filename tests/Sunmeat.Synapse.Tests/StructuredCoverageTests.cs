using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class StructuredCoverageTests
{
    private const string ProductJson = """{"name":"Notebook","price":12.50,"currency":"EUR"}""";

    [Fact]
    public async Task StructuredOverloads_OptionsSourceGeneratedAndJsonElementWork()
    {
        using var fake = new ScriptedChatClient().Respond(ProductJson).Respond(ProductJson).Respond(ProductJson)
            .Respond("""{"answer":42}""");
        await using var ai = TestSupport.Single("primary", fake).Build();
        var options = new SynapseRequestOptions
        {
            StructuredOutput = new StructuredOutputOptions { SchemaName = "product_schema", SchemaDescription = "A product" }
        };
        var first = await ai.AskAsync<Product>("extract", TestJsonContext.Default.Product, options);
        Assert.Equal("Notebook", first.Name);
        var second = await ai.AskAsync<Product>("extract", options, TestJsonContext.Default.Options);
        Assert.Equal("EUR", second.Currency);
        var third = await ai.GenerateStructuredAsync<Product>("extract", TestJsonContext.Default.Product, options);
        Assert.Equal(StructuredOutputMode.NativeSchema, third.Mode);
        using var schema = JsonDocument.Parse("""{"type":"object","properties":{"answer":{"type":"integer"}},"required":["answer"]}""");
        var json = await ai.AskJsonAsync("extract", schema.RootElement.Clone());
        Assert.Equal(42, json.GetProperty("answer").GetInt32());

        using var invalidSchema = JsonDocument.Parse("[]");
        await Assert.ThrowsAsync<ArgumentException>(() => ai.AskJsonAsync("x", invalidSchema.RootElement.Clone()));
        await Assert.ThrowsAsync<ArgumentNullException>(() => ai.GenerateStructuredAsync<Product>("extract", (JsonTypeInfo<Product>)null!));
    }

    [Fact]
    public async Task Structured_RejectsCacheAndAutoToolsCombinations()
    {
        var tool = AIFunctionFactory.Create((string value) => value, "echo");
        using var fake = new ScriptedChatClient().Respond("unused");
        await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary").WithCache(4, TimeSpan.FromMinutes(1)).Build();
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateStructuredAsync<Product>("extract",
            new SynapseRequestOptions { CacheMode = CacheMode.Use, CachePartition = "tenant" }), FailureKind.InvalidRequest);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateStructuredAsync<Product>("extract", new SynapseRequestOptions
        {
            Tools = [tool],
            ToolExecution = ToolExecutionMode.Auto,
            ApproveToolCall = (_, _) => ValueTask.FromResult(true)
        }), FailureKind.InvalidRequest);
        await Assertions.ThrowsSynapseAsync(() => ai.AskJsonAsync("extract", JsonDocument.Parse("""{"type":"string"}""").RootElement.Clone(),
            new SynapseRequestOptions { CacheMode = CacheMode.Use, CachePartition = "tenant" }), FailureKind.InvalidRequest);
        Assert.Equal(0, fake.CallCount);
    }

    [Fact]
    public async Task Structured_EmptyOversizeAndInvalidOutputsAreTypedRepairsOrFailures()
    {
        using (var fake = new ScriptedChatClient().Respond(""))
        {
            await using var ai = TestSupport.Single("primary", fake).Build();
            await Assertions.ThrowsSynapseAsync(() => ai.AskAsync<Product>("extract"), FailureKind.InvalidStructuredOutput);
        }

        using (var fake = new ScriptedChatClient().Respond(new string('x', 256 * 1024 + 1)))
        {
            await using var ai = TestSupport.Single("primary", fake).Build();
            await Assertions.ThrowsSynapseAsync(() => ai.AskAsync<Product>("extract"), FailureKind.InvalidStructuredOutput);
        }

        using (var fake = new ScriptedChatClient().Respond("""{"name":"Notebook","price":"bad","currency":"EUR"}""").Respond(ProductJson))
        {
            await using var ai = TestSupport.Single("primary", fake).Build();
            var result = await ai.GenerateStructuredAsync<Product>("extract", new SynapseRequestOptions
            {
                StructuredOutput = new StructuredOutputOptions { RepairAttempts = 1 }
            });
            Assert.Equal("Notebook", result.Value.Name);
            Assert.Equal(2, fake.CallCount);
            Assert.Equal(2, result.Response.Attempts.Count);
        }
    }

    [Fact]
    public async Task Structured_DeserializationNullForNonNullableValueTypeIsInvalidStructured()
    {
        using var fake = new ScriptedChatClient().Respond("null");
        await using var ai = TestSupport.Single("primary", fake).Build();
        await Assertions.ThrowsSynapseAsync(() => ai.AskAsync<int?>("extract"), FailureKind.InvalidStructuredOutput);
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Product))]
internal partial class TestJsonContext : JsonSerializerContext
{
}
