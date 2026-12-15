using System.Collections;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sunmeat.Synapse;

/// <summary>A small reflection-free JSON writer for common tool argument/result shapes.</summary>
internal static class JsonValueConversion
{
    private const int MaximumDepth = 64;

    public static bool TryToElement(object? value, out JsonElement element)
    {
        try
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                Write(writer, value, 0, new HashSet<object>(ReferenceEqualityComparer.Instance));
            }

            using var document = JsonDocument.Parse(stream.ToArray());
            element = document.RootElement.Clone();
            return true;
        }
        catch (Exception exception) when (exception is NotSupportedException or InvalidOperationException or ArgumentException)
        {
            element = default;
            return false;
        }
    }

    private static void Write(Utf8JsonWriter writer, object? value, int depth, HashSet<object> seen)
    {
        if (depth > MaximumDepth)
        {
            throw new InvalidOperationException("Tool value exceeded the maximum JSON depth.");
        }

        switch (value)
        {
            case null:
                writer.WriteNullValue();
                return;
            case JsonElement element:
                element.WriteTo(writer);
                return;
            case JsonNode node:
                node.WriteTo(writer);
                return;
            case string text:
                writer.WriteStringValue(text);
                return;
            case bool boolean:
                writer.WriteBooleanValue(boolean);
                return;
            case byte number:
                writer.WriteNumberValue(number);
                return;
            case sbyte number:
                writer.WriteNumberValue(number);
                return;
            case short number:
                writer.WriteNumberValue(number);
                return;
            case ushort number:
                writer.WriteNumberValue(number);
                return;
            case int number:
                writer.WriteNumberValue(number);
                return;
            case uint number:
                writer.WriteNumberValue(number);
                return;
            case long number:
                writer.WriteNumberValue(number);
                return;
            case ulong number:
                writer.WriteNumberValue(number);
                return;
            case float number when float.IsFinite(number):
                writer.WriteNumberValue(number);
                return;
            case double number when double.IsFinite(number):
                writer.WriteNumberValue(number);
                return;
            case decimal number:
                writer.WriteNumberValue(number);
                return;
            case IDictionary<string, object?> dictionary:
                WriteDictionary(writer, dictionary, depth, seen);
                return;
            case IReadOnlyDictionary<string, object?> dictionary:
                WriteDictionary(writer, dictionary, depth, seen);
                return;
        }

        if (value is IEnumerable enumerable)
        {
            if (!seen.Add(value))
            {
                throw new InvalidOperationException("Tool value contains a cycle.");
            }

            try
            {
                writer.WriteStartArray();
                foreach (var item in enumerable)
                {
                    Write(writer, item, depth + 1, seen);
                }

                writer.WriteEndArray();
            }
            finally
            {
                seen.Remove(value);
            }

            return;
        }

        throw new NotSupportedException("The value shape is not JSON-representable without reflection.");
    }

    private static void WriteDictionary(Utf8JsonWriter writer, IEnumerable<KeyValuePair<string, object?>> dictionary,
        int depth, HashSet<object> seen)
    {
        if (!seen.Add(dictionary))
        {
            throw new InvalidOperationException("Tool value contains a cycle.");
        }

        try
        {
            writer.WriteStartObject();
            foreach (var pair in dictionary)
            {
                writer.WritePropertyName(pair.Key);
                Write(writer, pair.Value, depth + 1, seen);
            }

            writer.WriteEndObject();
        }
        finally
        {
            seen.Remove(dictionary);
        }
    }
}
