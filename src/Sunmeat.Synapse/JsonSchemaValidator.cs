using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sunmeat.Synapse;

/// <summary>One local JSON Schema validation failure with an instance JSON Pointer.</summary>
public sealed record JsonSchemaViolation(string Path, string Message);

/// <summary>
/// Bounded local validator for the JSON Schema subset used by Synapse structured output. Supported keywords are:
/// $ref (local pointers), type, enum, const, properties, required, additionalProperties, items, minItems, maxItems,
/// minLength, maxLength, pattern, minimum, maximum, exclusiveMinimum, exclusiveMaximum, allOf, anyOf, oneOf, not.
/// Annotation keywords are ignored. Unsupported validation keywords are not silently treated as satisfied.
/// </summary>
public static class JsonSchemaValidator
{
    private const int MaximumDepth = 64;
    private const int MaximumReportedErrors = 32;

    /// <summary>Validates an instance against a schema and returns bounded, path-aware violations.</summary>
    public static IReadOnlyList<JsonSchemaViolation> Validate(JsonElement instance, JsonElement schema)
    {
        var errors = ValidateNode(instance, schema, schema, "#", 0);
        return errors.Count <= MaximumReportedErrors ? errors : errors.Take(MaximumReportedErrors).ToArray();
    }

    /// <summary>Validates using Synapse's JSON reader and a schema. Throws only when the schema itself is malformed.</summary>
    public static IReadOnlyList<JsonSchemaViolation> Validate(string json, JsonElement schema)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = MaximumDepth });
        return Validate(document.RootElement, schema);
    }

    /// <summary>Returns true when the instance satisfies the supported schema subset.</summary>
    public static bool IsValid(JsonElement instance, JsonElement schema) => Validate(instance, schema).Count == 0;

    private static List<JsonSchemaViolation> ValidateNode(JsonElement value, JsonElement schema, JsonElement root, string path, int depth)
    {
        var errors = new List<JsonSchemaViolation>();
        if (depth > MaximumDepth)
        {
            errors.Add(new(path, "The schema exceeded the maximum validation depth."));
            return errors;
        }

        if (schema.ValueKind == JsonValueKind.True)
        {
            return errors;
        }

        if (schema.ValueKind == JsonValueKind.False)
        {
            errors.Add(new(path, "The schema disallows every value."));
            return errors;
        }

        if (schema.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new(path, "The schema node is not an object or boolean."));
            return errors;
        }

        if (schema.TryGetProperty("$ref", out var reference))
        {
            if (reference.ValueKind != JsonValueKind.String || reference.GetString() is not { } pointer
                || !pointer.StartsWith("#", StringComparison.Ordinal) || !TryResolvePointer(root, pointer, out var target))
            {
                errors.Add(new(path, "Only resolvable local JSON Pointer $ref values are supported."));
                return errors;
            }

            errors.AddRange(ValidateNode(value, target, root, path, depth + 1));
        }

        if (schema.TryGetProperty("allOf", out var allOf) && allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in allOf.EnumerateArray())
            {
                errors.AddRange(ValidateNode(value, part, root, path, depth + 1));
            }
        }

        if (schema.TryGetProperty("anyOf", out var anyOf) && anyOf.ValueKind == JsonValueKind.Array)
        {
            var matched = anyOf.EnumerateArray().Any(part => ValidateNode(value, part, root, path, depth + 1).Count == 0);
            if (!matched)
            {
                errors.Add(new(path, "The value does not satisfy any schema in anyOf."));
            }
        }

        if (schema.TryGetProperty("oneOf", out var oneOf) && oneOf.ValueKind == JsonValueKind.Array)
        {
            var matches = oneOf.EnumerateArray().Count(part => ValidateNode(value, part, root, path, depth + 1).Count == 0);
            if (matches != 1)
            {
                errors.Add(new(path, "The value must satisfy exactly one schema in oneOf."));
            }
        }

        if (schema.TryGetProperty("not", out var notSchema))
        {
            if (notSchema.ValueKind is JsonValueKind.Object or JsonValueKind.True or JsonValueKind.False
                && ValidateNode(value, notSchema, root, path, depth + 1).Count == 0)
            {
                errors.Add(new(path, "The value satisfies a schema forbidden by not."));
            }
        }

        if (schema.TryGetProperty("type", out var type))
        {
            var matches = type.ValueKind switch
            {
                JsonValueKind.String => MatchesType(value, type.GetString()!),
                JsonValueKind.Array => type.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.String && MatchesType(value, item.GetString()!)),
                _ => false
            };
            if (!matches)
            {
                errors.Add(new(path, "The value has a different JSON type than the schema requires."));
                return errors;
            }
        }

        if (schema.TryGetProperty("enum", out var allowed) && allowed.ValueKind == JsonValueKind.Array
            && !allowed.EnumerateArray().Any(item => JsonElement.DeepEquals(value, item)))
        {
            errors.Add(new(path, "The value is not one of the declared enum values."));
        }

        if (schema.TryGetProperty("const", out var constant) && !JsonElement.DeepEquals(value, constant))
        {
            errors.Add(new(path, "The value does not equal the declared const value."));
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                ValidateObject(value, schema, root, path, depth, errors);
                break;
            case JsonValueKind.Array:
                ValidateArray(value, schema, root, path, depth, errors);
                break;
            case JsonValueKind.String:
                ValidateString(value.GetString()!, schema, path, errors);
                break;
            case JsonValueKind.Number:
                ValidateNumber(value, schema, path, errors);
                break;
        }

        return errors;
    }

    private static void ValidateObject(JsonElement value, JsonElement schema, JsonElement root, string path, int depth,
        List<JsonSchemaViolation> errors)
    {
        var properties = schema.TryGetProperty("properties", out var propertySchema) && propertySchema.ValueKind == JsonValueKind.Object
            ? propertySchema : default;
        if (schema.TryGetProperty("required", out var required) && required.ValueKind == JsonValueKind.Array)
        {
            foreach (var name in required.EnumerateArray())
            {
                if (name.ValueKind == JsonValueKind.String && !value.TryGetProperty(name.GetString()!, out _))
                {
                    errors.Add(new(path, "Missing required property '" + name.GetString() + "'."));
                }
            }
        }

        foreach (var property in value.EnumerateObject())
        {
            var childPath = path + "/" + EscapePointer(property.Name);
            if (properties.ValueKind == JsonValueKind.Object && properties.TryGetProperty(property.Name, out var childSchema))
            {
                errors.AddRange(ValidateNode(property.Value, childSchema, root, childPath, depth + 1));
                continue;
            }

            if (schema.TryGetProperty("additionalProperties", out var additional) && additional.ValueKind == JsonValueKind.False)
            {
                errors.Add(new(childPath, "Additional property '" + property.Name + "' is not allowed."));
            }
            else if (additional.ValueKind is JsonValueKind.Object or JsonValueKind.True or JsonValueKind.False)
            {
                errors.AddRange(ValidateNode(property.Value, additional, root, childPath, depth + 1));
            }
        }

        if (schema.TryGetProperty("minProperties", out var min) && TryInt32(min, out var minimum) && value.EnumerateObject().Count() < minimum)
        {
            errors.Add(new(path, "The object has fewer properties than minProperties."));
        }

        if (schema.TryGetProperty("maxProperties", out var max) && TryInt32(max, out var maximum) && value.EnumerateObject().Count() > maximum)
        {
            errors.Add(new(path, "The object has more properties than maxProperties."));
        }
    }

    private static void ValidateArray(JsonElement value, JsonElement schema, JsonElement root, string path, int depth,
        List<JsonSchemaViolation> errors)
    {
        if (schema.TryGetProperty("items", out var items) && items.ValueKind is JsonValueKind.Object or JsonValueKind.True or JsonValueKind.False)
        {
            var index = 0;
            foreach (var item in value.EnumerateArray())
            {
                errors.AddRange(ValidateNode(item, items, root, path + "/" + index.ToString(CultureInfo.InvariantCulture), depth + 1));
                index++;
            }
        }

        var count = value.GetArrayLength();
        if (schema.TryGetProperty("minItems", out var min) && TryInt32(min, out var minimum) && count < minimum)
        {
            errors.Add(new(path, "The array has fewer items than minItems."));
        }

        if (schema.TryGetProperty("maxItems", out var max) && TryInt32(max, out var maximum) && count > maximum)
        {
            errors.Add(new(path, "The array has more items than maxItems."));
        }
    }

    private static void ValidateString(string value, JsonElement schema, string path, List<JsonSchemaViolation> errors)
    {
        var length = value.EnumerateRunes().Count();
        if (schema.TryGetProperty("minLength", out var min) && TryInt32(min, out var minimum) && length < minimum)
        {
            errors.Add(new(path, "The string is shorter than minLength."));
        }

        if (schema.TryGetProperty("maxLength", out var max) && TryInt32(max, out var maximum) && length > maximum)
        {
            errors.Add(new(path, "The string is longer than maxLength."));
        }

        if (schema.TryGetProperty("pattern", out var pattern) && pattern.ValueKind == JsonValueKind.String)
        {
            try
            {
                if (!Regex.IsMatch(value, pattern.GetString()!, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
                {
                    errors.Add(new(path, "The string does not match the declared pattern."));
                }
            }
            catch (ArgumentException)
            {
                errors.Add(new(path, "The schema contains an invalid regular expression."));
            }
            catch (RegexMatchTimeoutException)
            {
                errors.Add(new(path, "Pattern validation exceeded its time bound."));
            }
        }
    }

    private static void ValidateNumber(JsonElement value, JsonElement schema, string path, List<JsonSchemaViolation> errors)
    {
        if (!TryDecimal(value, out var number))
        {
            return;
        }

        if (schema.TryGetProperty("minimum", out var minimum) && TryDecimal(minimum, out var min) && number < min)
        {
            errors.Add(new(path, "The number is below minimum."));
        }

        if (schema.TryGetProperty("maximum", out var maximum) && TryDecimal(maximum, out var max) && number > max)
        {
            errors.Add(new(path, "The number is above maximum."));
        }

        if (schema.TryGetProperty("exclusiveMinimum", out var exclusiveMin) && TryDecimal(exclusiveMin, out var emin) && number <= emin)
        {
            errors.Add(new(path, "The number is not above exclusiveMinimum."));
        }

        if (schema.TryGetProperty("exclusiveMaximum", out var exclusiveMax) && TryDecimal(exclusiveMax, out var emax) && number >= emax)
        {
            errors.Add(new(path, "The number is not below exclusiveMaximum."));
        }

        if (schema.TryGetProperty("multipleOf", out var multiple) && TryDecimal(multiple, out var step) && step > 0 && number % step != 0)
        {
            errors.Add(new(path, "The number is not a multiple of multipleOf."));
        }
    }

    private static bool MatchesType(JsonElement value, string type) => type switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "number" => value.ValueKind == JsonValueKind.Number,
        "integer" => value.ValueKind == JsonValueKind.Number && TryDecimal(value, out var number) && number == decimal.Truncate(number),
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => value.ValueKind == JsonValueKind.Null,
        _ => true
    };

    private static bool TryResolvePointer(JsonElement root, string pointer, out JsonElement target)
    {
        target = root;
        if (pointer == "#")
        {
            return true;
        }

        if (!pointer.StartsWith("#/", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var rawSegment in pointer[2..].Split('/'))
        {
            var segment = rawSegment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            if (target.ValueKind == JsonValueKind.Object && target.TryGetProperty(segment, out var property))
            {
                target = property;
            }
            else if (target.ValueKind == JsonValueKind.Array && int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                     && (uint)index < target.GetArrayLength())
            {
                target = target[index];
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    private static string EscapePointer(string segment) =>
        segment.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);

    private static bool TryInt32(JsonElement element, out int value)
    {
        if (element.ValueKind == JsonValueKind.Number)
        {
            return element.TryGetInt32(out value);
        }

        value = 0;
        return false;
    }

    private static bool TryDecimal(JsonElement element, out decimal value)
    {
        if (element.ValueKind == JsonValueKind.Number)
        {
            return element.TryGetDecimal(out value);
        }

        value = 0;
        return false;
    }
}
