using System.Text.Json;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class PrimitiveTests
{
    [Fact]
    public void PromptTemplate_RendersNamedValuesLiterallyAndRejectsUnknownVariables()
    {
        var template = PromptTemplate.Parse("Explain {{topic}} for {{audience}}.", "explain", "1.2", "en");
        var rendered = template.Render(new Dictionary<string, string>
        {
            ["topic"] = "CQRS",
            ["audience"] = "junior .NET developers"
        });
        Assert.Equal("Explain CQRS for junior .NET developers.", rendered);
        Assert.Equal("1.2", template.Version);
        Assert.Equal("en", template.Language);
        Assert.Throws<ArgumentException>(() => template.Render(new Dictionary<string, string> { ["topic"] = "x" }));
        Assert.Throws<ArgumentException>(() => template.Render(new Dictionary<string, string>
        {
            ["topic"] = "x",
            ["audience"] = "y",
            ["extra"] = "z"
        }));
    }

    [Fact]
    public void PromptTemplate_InjectedValueIsNotReEvaluatedAndBracesCanBeEscaped()
    {
        var template = PromptTemplate.Parse("A={{a}} B={{b}} literal {brace}", "injection", "1");
        var rendered = template.Render(new Dictionary<string, string>
        {
            ["a"] = "{{b}}",
            ["b"] = "value"
        });
        Assert.Equal("A={{b}} B=value literal {brace}", rendered);
        Assert.Equal("Literal {{topic}} stays", PromptTemplate.Parse("Literal {{{{topic}}}} stays").Render(
            new Dictionary<string, string>()));
        Assert.Throws<ArgumentException>(() => PromptTemplate.Parse("{{not valid}}"));
        Assert.Throws<ArgumentException>(() => PromptTemplate.Parse("{{unclosed"));
        Assert.Throws<ArgumentException>(() => PromptTemplate.Parse(string.Empty));
    }

    [Fact]
    public void JsonSchema_ValidatesTypesRequiredAdditionalPropertiesEnumRangesAndNesting()
    {
        const string schemaText = """
        {
          "$defs": {"price": {"type": "number", "minimum": 0, "maximum": 1000}},
          "type": "object",
          "required": ["name", "price", "currency", "lines"],
          "additionalProperties": false,
          "properties": {
            "name": {"type": "string", "minLength": 1, "maxLength": 20},
            "price": {"$ref": "#/$defs/price"},
            "currency": {"type": "string", "enum": ["EUR", "USD"]},
            "lines": {"type": "array", "minItems": 1, "items": {"type": "object", "required": ["sku"], "properties": {"sku": {"type": "string"}}}}
          }
        }
        """;
        using var schema = JsonDocument.Parse(schemaText);
        using var valid = JsonDocument.Parse("""{"name":"N","price":12.5,"currency":"EUR","lines":[{"sku":"A"}]}""");
        Assert.Empty(JsonSchemaValidator.Validate(valid.RootElement, schema.RootElement));

        using var invalid = JsonDocument.Parse("""{"name":"","price":-1,"currency":"GBP","lines":[],"extra":true}""");
        var errors = JsonSchemaValidator.Validate(invalid.RootElement, schema.RootElement);
        Assert.Contains(errors, error => error.Path == "#/name");
        Assert.Contains(errors, error => error.Path == "#/price");
        Assert.Contains(errors, error => error.Path == "#/currency");
        Assert.Contains(errors, error => error.Path == "#/lines");
        Assert.Contains(errors, error => error.Path == "#/extra");
        using var missing = JsonDocument.Parse("{}");
        Assert.Equal(4, JsonSchemaValidator.Validate(missing.RootElement, schema.RootElement).Count);
    }

    [Fact]
    public void JsonSchema_ValidatesCombinatorsStringsNumbersAndNullableTypes()
    {
        using var schema = JsonDocument.Parse("""
        {"type":"object","properties":{
          "maybe":{"type":["string","null"]},
          "choice":{"oneOf":[{"type":"integer","multipleOf":2},{"type":"string","pattern":"^[A-Z]+$"}]},
          "small":{"type":"number","exclusiveMinimum":0,"exclusiveMaximum":1}
        }}
        """);
        using var valid = JsonDocument.Parse("""{"maybe":null,"choice":"ABC","small":0.5}""");
        Assert.Empty(JsonSchemaValidator.Validate(valid.RootElement, schema.RootElement));
        using var invalid = JsonDocument.Parse("""{"maybe":4,"choice":"abc","small":1}""");
        var errors = JsonSchemaValidator.Validate(invalid.RootElement, schema.RootElement);
        Assert.Contains(errors, error => error.Path == "#/maybe");
        Assert.Contains(errors, error => error.Path == "#/choice");
        Assert.Contains(errors, error => error.Path == "#/small");
    }

    [Fact]
    public void JsonSchema_RejectsMalformedReferencesAndDepthBombsWithoutHanging()
    {
        using var schema = JsonDocument.Parse("""{"$ref":"https://example.invalid/schema"}""");
        using var value = JsonDocument.Parse("{}");
        Assert.Contains(JsonSchemaValidator.Validate(value.RootElement, schema.RootElement),
            error => error.Message.Contains("local", StringComparison.OrdinalIgnoreCase));
        var bom = new string('[', 70) + "1" + new string(']', 70);
        using var bomb = JsonDocument.Parse(bom, new JsonDocumentOptions { MaxDepth = 80 });
        using var arraySchema = JsonDocument.Parse("""{"type":"array","items":{"$ref":"#"}}""");
        var errors = JsonSchemaValidator.Validate(bomb.RootElement, arraySchema.RootElement);
        Assert.Contains(errors, error => error.Message.Contains("depth", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(400, FailureKind.InvalidRequest)]
    [InlineData(401, FailureKind.Authentication)]
    [InlineData(403, FailureKind.Authorization)]
    [InlineData(408, FailureKind.ProviderUnavailable)]
    [InlineData(429, FailureKind.RateLimited)]
    [InlineData(500, FailureKind.ProviderUnavailable)]
    [InlineData(529, FailureKind.ProviderUnavailable)]
    [InlineData(418, FailureKind.Unknown)]
    public void ErrorMapper_ClassifiesStatusesWithoutProviderBodies(int status, FailureKind expected)
    {
        var error = SynapseErrorMapper.FromStatus(status, "fixture");
        Assert.Equal(expected, error.Kind);
        Assert.Equal(status, error.StatusCode);
        Assert.Equal("http_" + status, error.ProviderErrorCode);
        Assert.DoesNotContain("fixture", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ErrorMapper_ParsesRetryAfterSecondsAndDateAndIgnoresInvalidValues()
    {
        Assert.Equal(TimeSpan.FromSeconds(7), SynapseErrorMapper.ParseRetryAfter("7"));
        Assert.Null(SynapseErrorMapper.ParseRetryAfter("nonsense"));
        Assert.Null(SynapseErrorMapper.ParseRetryAfter("-2"));
        var future = DateTimeOffset.UtcNow.AddSeconds(30).ToString("R");
        var parsed = SynapseErrorMapper.ParseRetryAfter(future);
        Assert.InRange(parsed!.Value.TotalSeconds, 1, 30);
        Assert.True(SynapseErrorMapper.FromStatus(429, "fixture", "3").RetryAfter >= TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task RequestOptions_ValidateUnsafeRangesBeforeAnyProviderCall()
    {
        using var fake = new ScriptedChatClient();
        await using var ai = TestSupport.Single("primary", fake).Build();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ai.AskAsync("x", new SynapseRequestOptions { TransientRetries = 3 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ai.AskAsync("x", new SynapseRequestOptions { Timeout = TimeSpan.Zero }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ai.AskAsync("x", new SynapseRequestOptions { CostReservation = 0m }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ai.AskAsync("x", new SynapseRequestOptions
        {
            StructuredOutput = new StructuredOutputOptions { RepairAttempts = 3 }
        }));
        await Assert.ThrowsAsync<ArgumentException>(() => ai.AskAsync("x", new SynapseRequestOptions { CacheMode = CacheMode.Use }));
        Assert.Equal(0, fake.CallCount);
    }
}
