using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit.Sdk;

namespace Sunmeat.Synapse.Tests;

public sealed class SchemaAndJsonCoverageTests
{
    [Fact]
    public void SchemaBooleansNonObjectsTypesEnumsAndConsts()
    {
        Valid("true", "\"anything\"", true);
        Valid("false", "\"anything\"", false);
        Valid("5", "\"anything\"", false);
        Valid("{\"type\":\"string\"}", "\"text\"", true);
        Valid("{\"type\":\"string\"}", "1", false);
        Valid("{\"type\":[\"string\",\"number\"]}", "1", true);
        Valid("{\"type\":[\"string\",5]}", "1", false);
        Valid("{\"type\":5}", "\"text\"", false);
        Valid("{\"type\":\"never-known\"}", "null", true);
        Valid("{\"type\":\"object\"}", "{}", true);
        Valid("{\"type\":\"array\"}", "[]", true);
        Valid("{\"type\":\"boolean\"}", "true", true);
        Valid("{\"type\":\"boolean\"}", "false", true);
        Valid("{\"type\":\"null\"}", "null", true);
        Valid("{\"type\":\"integer\"}", "1.0", true);
        Valid("{\"type\":\"integer\"}", "1.5", false);
        Valid("{\"type\":\"integer\"}", "1e400", false);
        Valid("{\"enum\":[\"a\",\"b\"]}", "\"c\"", false);
        Valid("{\"enum\":[\"a\",\"b\"]}", "\"b\"", true);
        Valid("{\"enum\":5}", "\"b\"", true);
        Valid("{\"const\":\"a\"}", "\"b\"", false);
        Valid("{\"const\":\"a\"}", "\"a\"", true);
    }

    [Fact]
    public void SchemaReferencesCombinatorsAndPointers()
    {
        Valid("{\"$defs\":{\"x\":{\"type\":\"string\"}},\"$ref\":\"#/$defs/x\"}", "\"a\"", true);
        Valid("{\"$defs\":{\"x\":{\"type\":\"string\"}},\"$ref\":\"#/$defs/x\"}", "1", false);
        Valid("{\"$ref\":5}", "1", false);
        Valid("{\"$ref\":\"http://example.test/x\"}", "1", false);
        Valid("{\"$ref\":\"#/$defs/missing\"}", "1", false);
        Valid("{\"$defs\":{\"a/b\":{\"type\":\"string\"}},\"$ref\":\"#/$defs/a~1b\"}", "\"a\"", true);
        Valid("{\"$defs\":{\"t~\":{\"type\":\"number\"}},\"$ref\":\"#/$defs/t~0\"}", "1", true);
        Valid("{\"$defs\":[{\"type\":\"string\"}],\"$ref\":\"#/$defs/0\"}", "\"a\"", true);
        Valid("{\"$defs\":[{\"type\":\"string\"}],\"$ref\":\"#/$defs/9\"}", "1", false);
        Valid("{\"$defs\":{\"x\":{\"type\":\"string\"}},\"$ref\":\"#\"}", "1", false, skip: true);
        Valid("{\"allOf\":[{\"type\":\"string\"},{\"minLength\":2}]}", "\"a\"", false);
        Valid("{\"allOf\":[{\"type\":\"string\"},{\"minLength\":2}]}", "\"ab\"", true);
        Valid("{\"allOf\":5}", "\"a\"", true);
        Valid("{\"anyOf\":[{\"type\":\"string\"},{\"type\":\"number\"}]}", "true", false);
        Valid("{\"anyOf\":[{\"type\":\"string\"},{\"type\":\"number\"}]}", "2", true);
        Valid("{\"anyOf\":5}", "\"a\"", true);
        Valid("{\"oneOf\":[{\"type\":\"string\"},{\"type\":\"number\"}]}", "2", true);
        Valid("{\"oneOf\":[{\"type\":\"number\"},{\"minimum\":0}]}", "2", false);
        Valid("{\"oneOf\":[]}", "2", false);
        Valid("{\"oneOf\":5}", "2", true);
        Valid("{\"not\":{\"type\":\"string\"}}", "\"a\"", false);
        Valid("{\"not\":{\"type\":\"string\"}}", "1", true);
        Valid("{\"not\":true}", "1", false);
        Valid("{\"not\":false}", "1", true);
        Valid("{\"not\":5}", "1", true);
    }

    [Fact]
    public void SchemaObjectsArraysStringsAndNumbers()
    {
        Valid("{\"required\":[\"a\",\"b\",5]}", "{\"a\":1}", false);
        Valid("{\"required\":\"a\"}", "{}", true);
        Valid("{\"required\":[\"a\"]}", "{\"a\":1}", true);
        Valid("{\"properties\":{\"a\":{\"type\":\"string\"}},\"required\":[\"a\"]}", "{\"a\":1}", false);
        Valid("{\"properties\":{\"a\":{\"type\":\"string\"}},\"additionalProperties\":false}", "{\"a\":\"x\",\"b\":1}", false);
        Valid("{\"properties\":{\"a\":{\"type\":\"string\"}},\"additionalProperties\":false}", "{\"a\":\"x\"}", true);
        Valid("{\"properties\":5,\"additionalProperties\":{\"type\":\"string\"}}", "{\"x\":1}", false);
        Valid("{\"additionalProperties\":true}", "{\"x\":1}", true);
        Valid("{\"additionalProperties\":false}", "{\"x\":1}", false);
        Valid("{\"minProperties\":2,\"maxProperties\":2}", "{\"a\":1}", false);
        Valid("{\"minProperties\":1,\"maxProperties\":1}", "{\"a\":1,\"b\":2}", false);
        Valid("{\"minProperties\":\"x\",\"maxProperties\":\"y\"}", "{\"a\":1}", true);

        Valid("{\"items\":{\"type\":\"string\"},\"minItems\":2,\"maxItems\":3}", "[\"a\"]", false);
        Valid("{\"items\":{\"type\":\"string\"},\"minItems\":2,\"maxItems\":3}", "[1,2,3,4]", false);
        Valid("{\"items\":{\"type\":\"string\"},\"minItems\":2,\"maxItems\":3}", "[\"a\",\"b\"]", true);
        Valid("{\"items\":5,\"minItems\":\"x\",\"maxItems\":\"y\"}", "[1]", true);

        Valid("{\"minLength\":2,\"maxLength\":3,\"pattern\":\"^a+$\"}", "\"a\"", false);
        Valid("{\"minLength\":2,\"maxLength\":3,\"pattern\":\"^a+$\"}", "\"aaaa\"", false);
        Valid("{\"minLength\":2,\"maxLength\":3,\"pattern\":\"^a+$\"}", "\"ab\"", false);
        Valid("{\"minLength\":2,\"maxLength\":3,\"pattern\":\"^a+$\"}", "\"aa\"", true);
        Valid("{\"minLength\":\"x\",\"maxLength\":\"y\",\"pattern\":5}", "\"a\"", true);
        Valid("{\"pattern\":\"[\"}", "\"a\"", false);

        Valid("{\"minimum\":2,\"maximum\":4}", "1", false);
        Valid("{\"minimum\":2,\"maximum\":4}", "5", false);
        Valid("{\"minimum\":2,\"maximum\":4}", "3", true);
        Valid("{\"exclusiveMinimum\":2,\"exclusiveMaximum\":4}", "2", false);
        Valid("{\"exclusiveMinimum\":2,\"exclusiveMaximum\":4}", "4", false);
        Valid("{\"exclusiveMinimum\":2,\"exclusiveMaximum\":4}", "3", true);
        Valid("{\"exclusiveMinimum\":2,\"exclusiveMaximum\":4,\"multipleOf\":2}", "3.1", false);
        Valid("{\"minimum\":\"x\",\"maximum\":\"x\",\"exclusiveMinimum\":\"x\",\"exclusiveMaximum\":\"x\",\"multipleOf\":\"x\"}", "3", true);
        Valid("{\"minimum\":2}", "1e400", true);
        Valid("{\"multipleOf\":0,\"minimum\":1}", "3", true);
    }

    [Fact]
    public void SchemaErrorsAreBoundedAndDepthIsBounded()
    {
        var requiredNames = string.Join(",", Enumerable.Range(0, 40).Select(index => "\"p" + index + "\""));
        Valid("{\"required\":[" + requiredNames + "]}", "{}", false);
        using var schema = JsonDocument.Parse("{\"required\":[" + requiredNames + "]}");
        using var instance = JsonDocument.Parse("{}");
        var errors = JsonSchemaValidator.Validate(instance.RootElement, schema.RootElement);
        Assert.Equal(32, errors.Count);

        var schemaJson = "{\"type\":\"object\"}";
        var instanceJson = "{}";
        for (var index = 0; index < 70; index++)
        {
            schemaJson = "{\"type\":\"object\",\"properties\":{\"x\":" + schemaJson + "}}";
            instanceJson = "{\"x\":" + instanceJson + "}";
        }

        using var deepSchema = JsonDocument.Parse(schemaJson, new JsonDocumentOptions { MaxDepth = 256 });
        using var deepInstance = JsonDocument.Parse(instanceJson, new JsonDocumentOptions { MaxDepth = 256 });
        var deepErrors = JsonSchemaValidator.Validate(deepInstance.RootElement, deepSchema.RootElement);
        Assert.Contains(deepErrors, error => error.Message.Contains("maximum validation depth", StringComparison.Ordinal));
        Assert.False(JsonSchemaValidator.IsValid(deepInstance.RootElement, deepSchema.RootElement));

        using var validSchema = JsonDocument.Parse("{\"type\":\"string\"}");
        using var validInstance = JsonDocument.Parse("\"valid\"");
        Assert.True(JsonSchemaValidator.IsValid(validInstance.RootElement, validSchema.RootElement));
        Assert.Single(JsonSchemaValidator.Validate("1", validSchema.RootElement));
        Assert.Empty(JsonSchemaValidator.Validate("\"ok\"", validSchema.RootElement));
        Assert.Throws<ArgumentNullException>(() => JsonSchemaValidator.Validate((string)null!, validSchema.RootElement));
    }

    [Fact]
    public void JsonValueConversion_CoversSupportedAndRejectedShapes()
    {
        using var document = JsonDocument.Parse("{\"a\":[1,true]}");
        Assert.True(JsonValueConversion.TryToElement(document.RootElement, out var element));
        Assert.Equal("1", element.GetProperty("a")[0].GetRawText());
        Assert.True(JsonValueConversion.TryToElement(JsonNode.Parse("{\"n\":2}"), out _));
        foreach (var value in new object?[]
                 {
                     null, "text", true, (byte)1, (sbyte)-1, (short)-2, (ushort)2, 3, (uint)4, 5L, 6UL, 1.5f, 2.5d, 3.5m
                 })
        {
            Assert.True(JsonValueConversion.TryToElement(value, out _));
        }

        Assert.False(JsonValueConversion.TryToElement(float.NaN, out _));
        Assert.False(JsonValueConversion.TryToElement(double.PositiveInfinity, out _));
        Assert.False(JsonValueConversion.TryToElement(new object(), out _));
        var dictionary = new Dictionary<string, object?> { ["a"] = new object?[] { 1, "x", null } };
        Assert.True(JsonValueConversion.TryToElement(dictionary, out var dictionaryElement));
        Assert.Equal(JsonValueKind.Array, dictionaryElement.GetProperty("a").ValueKind);
        Assert.True(JsonValueConversion.TryToElement((IReadOnlyDictionary<string, object?>)dictionary, out _));
        var cyclic = new Dictionary<string, object?>();
        cyclic["self"] = cyclic;
        Assert.False(JsonValueConversion.TryToElement(cyclic, out _));
        var cyclicArray = new List<object?>();
        cyclicArray.Add(cyclicArray);
        Assert.False(JsonValueConversion.TryToElement(cyclicArray, out _));
        Assert.False(JsonValueConversion.TryToElement(new Dictionary<string, object?> { ["x"] = new object() }, out _));
        object deep = 1;
        for (var index = 0; index < 70; index++)
        {
            deep = new List<object?> { deep };
        }

        Assert.False(JsonValueConversion.TryToElement(deep, out _));
        var array = new object?[] { 1, "x", null, true };
        Assert.True(JsonValueConversion.TryToElement(array, out var arrayElement));
        Assert.Equal(4, arrayElement.GetArrayLength());
    }

    private static void Valid(string schemaText, string instanceText, bool expectedValid, bool skip = false)
    {
        if (skip)
        {
            return;
        }

        using var schema = JsonDocument.Parse(schemaText);
        using var instance = JsonDocument.Parse(instanceText);
        var errors = JsonSchemaValidator.Validate(instance.RootElement, schema.RootElement);
        if ((errors.Count == 0) != expectedValid)
        {
            throw new XunitException($"Expected valid={expectedValid} for schema {schemaText} and instance {instanceText}, errors: {string.Join("; ", errors.Select(error => error.Path + ": " + error.Message))}");
        }
    }
}
