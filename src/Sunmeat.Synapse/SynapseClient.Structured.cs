using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

internal static class SynapseJson
{
    public static JsonSerializerOptions DefaultOptions { get; } = CreateDefaultOptions();

    private static JsonSerializerOptions CreateDefaultOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            MaxDepth = 64
        };
        return options;
    }
}

public sealed partial class SynapseClient
{
    private const int MaximumStructuredCharacters = 256 * 1024;

    /// <summary>Extracts and locally validates a typed object using strict native schema enforcement by default.</summary>
    [RequiresUnreferencedCode("Use the JsonTypeInfo<T> overload for Native AOT or trimming.")]
    [RequiresDynamicCode("Generic reflection-based JSON contracts are not Native AOT compatible; use JsonTypeInfo<T>.")]
    public async Task<T> AskAsync<T>(string prompt, SynapseRequestOptions? options = null, CancellationToken cancellationToken = default) =>
        (await GenerateStructuredAsync<T>(prompt, options, cancellationToken: cancellationToken).ConfigureAwait(false)).Value;

    /// <summary>Extracts a typed object with explicit System.Text.Json options.</summary>
    [RequiresUnreferencedCode("This overload uses reflection-based generic schema APIs; use the JsonTypeInfo<T> overload for Native AOT.")]
    [RequiresDynamicCode("This overload uses reflection-based generic schema APIs; use the JsonTypeInfo<T> overload for Native AOT.")]
    public async Task<T> AskAsync<T>(string prompt, SynapseRequestOptions? options, JsonSerializerOptions serializerOptions,
        CancellationToken cancellationToken = default) =>
        (await GenerateStructuredAsync<T>(prompt, options, serializerOptions, cancellationToken).ConfigureAwait(false)).Value;

    /// <summary>Extracts a typed object with a JsonTypeInfo contract for reflection-free serialization.</summary>
    public async Task<T> AskAsync<T>(string prompt, JsonTypeInfo<T> jsonTypeInfo, SynapseRequestOptions? options = null,
        CancellationToken cancellationToken = default) =>
        (await GenerateStructuredAsync(prompt, jsonTypeInfo, options, cancellationToken).ConfigureAwait(false)).Value;

    /// <summary>Returns a typed value together with its validated rich response and actual enforcement mode.</summary>
    [RequiresUnreferencedCode("Use the JsonTypeInfo<T> overload for Native AOT or trimming.")]
    [RequiresDynamicCode("Generic reflection-based JSON contracts are not Native AOT compatible; use JsonTypeInfo<T>.")]
    public async Task<SynapseStructuredResult<T>> GenerateStructuredAsync<T>(
        string prompt,
        SynapseRequestOptions? options = null,
        CancellationToken cancellationToken = default) =>
        await GenerateStructuredAsync<T>(prompt, options, serializerOptions: null, cancellationToken).ConfigureAwait(false);

    /// <summary>Returns a typed value using explicit serializer options.</summary>
    [RequiresUnreferencedCode("This overload uses reflection-based generic schema APIs; use the JsonTypeInfo<T> overload for Native AOT.")]
    [RequiresDynamicCode("This overload uses reflection-based generic schema APIs; use the JsonTypeInfo<T> overload for Native AOT.")]
    public async Task<SynapseStructuredResult<T>> GenerateStructuredAsync<T>(
        string prompt,
        SynapseRequestOptions? options,
        JsonSerializerOptions? serializerOptions,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ValidatePrompt(prompt);
        var serializer = serializerOptions ?? SynapseJson.DefaultOptions;
        var structured = (options ?? new SynapseRequestOptions()).StructuredOutput ?? new StructuredOutputOptions();
        var name = string.IsNullOrWhiteSpace(structured.SchemaName) ? typeof(T).Name : structured.SchemaName!;
        var format = ChatResponseFormat.ForJsonSchema<T>(serializer, name, structured.SchemaDescription);
        if (format.Schema is not { } schema)
        {
            throw new SynapseException(FailureKind.InvalidRequest, "A JSON schema could not be produced for the requested type.");
        }

        var result = await GenerateJsonElementAsync(prompt, schema, name, structured.SchemaDescription, options, cancellationToken)
            .ConfigureAwait(false);
        T value;
        try
        {
            value = result.Element.Deserialize<T>(serializer)
                ?? (default(T) is null && !typeof(T).IsValueType
                    ? default!
                    : throw new JsonException("The JSON value deserialized to null."));
        }
        catch (JsonException)
        {
            throw new SynapseException(FailureKind.InvalidStructuredOutput,
                "Structured output matched the schema but could not be deserialized into the requested type.")
                .WithAttempts(result.Response.Attempts);
        }
        catch (NotSupportedException)
        {
            throw new SynapseException(FailureKind.InvalidRequest,
                "The requested type cannot be deserialized with reflection-free serialization disabled. Supply source-generated JsonSerializerOptions or JsonTypeInfo<T>.")
                .WithAttempts(result.Response.Attempts);
        }

        return new SynapseStructuredResult<T>(value, result.Response, result.Mode);
    }

    /// <summary>Returns a typed value using a source-generated JsonTypeInfo contract.</summary>
    public async Task<SynapseStructuredResult<T>> GenerateStructuredAsync<T>(
        string prompt,
        JsonTypeInfo<T> jsonTypeInfo,
        SynapseRequestOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ValidatePrompt(prompt);
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);
        var structured = (options ?? new SynapseRequestOptions()).StructuredOutput ?? new StructuredOutputOptions();
        var name = string.IsNullOrWhiteSpace(structured.SchemaName) ? jsonTypeInfo.Type.Name : structured.SchemaName!;
#if NET9_0_OR_GREATER
        JsonElement schema;
        try
        {
            var schemaNode = System.Text.Json.Schema.JsonSchemaExporter.GetJsonSchemaAsNode(jsonTypeInfo);
            using var schemaDocument = JsonDocument.Parse(schemaNode.ToJsonString());
            schema = schemaDocument.RootElement.Clone();
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException)
        {
            throw new SynapseException(FailureKind.InvalidRequest, "A JSON schema could not be produced for the supplied JsonTypeInfo.");
        }
#else
        var format = ChatResponseFormat.ForJsonSchema(jsonTypeInfo.Type, jsonTypeInfo.Options, name, structured.SchemaDescription);
        if (format.Schema is not { } schema)
        {
            throw new SynapseException(FailureKind.InvalidRequest, "A JSON schema could not be produced for the requested type.");
        }
#endif

        var result = await GenerateJsonElementAsync(prompt, schema, name, structured.SchemaDescription, options, cancellationToken)
            .ConfigureAwait(false);
        T value;
        try
        {
            value = result.Element.Deserialize(jsonTypeInfo)
                ?? (default(T) is null && !typeof(T).IsValueType
                    ? default!
                    : throw new JsonException("The JSON value deserialized to null."));
        }
        catch (JsonException)
        {
            throw new SynapseException(FailureKind.InvalidStructuredOutput,
                "Structured output could not be deserialized into the requested type.")
                .WithAttempts(result.Response.Attempts);
        }

        return new SynapseStructuredResult<T>(value, result.Response, result.Mode);
    }

    /// <summary>Returns a schema-validated JSON value. Use a typed overload for typed deserialization.</summary>
    public async Task<JsonElement> AskJsonAsync(
        string prompt,
        JsonElement schema,
        SynapseRequestOptions? options = null,
        CancellationToken cancellationToken = default) =>
        (await GenerateJsonElementAsync(prompt, schema, "response", description: null, options, cancellationToken)
            .ConfigureAwait(false)).Element;

    private async Task<StructuredJsonOutcome> GenerateJsonElementAsync(
        string prompt,
        JsonElement schema,
        string name,
        string? description,
        SynapseRequestOptions? options,
        CancellationToken cancellationToken)
    {
        if (schema.ValueKind is not (JsonValueKind.Object or JsonValueKind.True or JsonValueKind.False))
        {
            throw new ArgumentException("A JSON Schema object or boolean is required.", nameof(schema));
        }

        options ??= new SynapseRequestOptions();
        RequestValidation.Validate(options);
        var structured = options.StructuredOutput ?? new StructuredOutputOptions();
        if (options.CacheMode == CacheMode.Use || options.ToolExecution == ToolExecutionMode.Auto && options.Tools is { Count: > 0 })
        {
            throw new SynapseException(FailureKind.InvalidRequest,
                "Structured-output operations cannot be combined with caching or automatic tool execution.");
        }

        var spec = new StructuredSpec(schema.Clone(), name, description, structured);
        var messages = new List<ChatMessage> { new(ChatRole.User, prompt) };
        var usages = new List<SynapseUsage>();
        var costs = new List<SynapseCost>();
        var attempts = new List<SynapseAttempt>();
        var warnings = new List<string>();
        var started = timeProvider.GetTimestamp();
        for (var attempt = 0; attempt <= structured.RepairAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var outcome = await GenerateSingleAsync(messages, options, chatOptions: null, spec, true, cancellationToken)
                .ConfigureAwait(false);
            var response = outcome.Response;
            usages.Add(response.Usage);
            costs.Add(response.Cost);
            foreach (var item in response.Attempts)
            {
                attempts.Add(item with { Sequence = attempts.Count + 1 });
            }

            foreach (var warning in response.Warnings)
            {
                if (!warnings.Contains(warning, StringComparer.Ordinal))
                {
                    warnings.Add(warning);
                }
            }

            response = response with
            {
                Attempts = attempts.ToArray(),
                Usage = SynapseUsage.Sum(usages),
                Cost = AggregateCost(costs),
                Latency = timeProvider.GetElapsedTime(started),
                Warnings = warnings.ToArray()
            };
            if (response.Status != SynapseStatus.Success)
            {
                throw ResponseClassification.FailureFor(response.Status).WithAttempts(attempts.ToArray());
            }

            var text = response.Response.Text;
            if (text.Length == 0 || text.Length > MaximumStructuredCharacters)
            {
                warnings.Add("Structured output was empty or exceeded the local size limit.");
                if (attempt == structured.RepairAttempts)
                {
                    throw InvalidStructured("The structured response is empty or exceeds the local size limit.", attempts);
                }
            }
            else
            {
                List<JsonSchemaViolation> violations = [];
                try
                {
                    using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 64 });
                    violations = JsonSchemaValidator.Validate(document.RootElement, schema).ToList();
                    if (violations.Count == 0)
                    {
                        var element = document.RootElement.Clone();
                        var final = response with
                        {
                            Warnings = warnings.ToArray(),
                            StructuredMode = outcome.StructuredMode
                        };
                        return new StructuredJsonOutcome(element, final, outcome.StructuredMode ?? structured.Mode);
                    }
                }
                catch (JsonException)
                {
                    violations.Add(new("$", "The response is not one valid JSON value."));
                }

                if (attempt == structured.RepairAttempts)
                {
                    var first = violations[0];
                    throw InvalidStructured(
                        "Structured output failed local validation at " + first.Path + ": " + first.Message, attempts);
                }

                var summary = string.Join("; ", violations.Take(4).Select(violation => violation.Path + " " + violation.Message));
                messages.Add(new ChatMessage(ChatRole.Assistant, text));
                messages.Add(new ChatMessage(ChatRole.User,
                    "Your previous response did not match the required JSON Schema. Correct these errors: " + summary
                    + ". Return only one JSON value and no Markdown."));
            }
        }

        throw InvalidStructured("Structured output failed local validation.", attempts);
    }

    private static SynapseException InvalidStructured(string message, IReadOnlyList<SynapseAttempt> attempts) =>
        new SynapseException(FailureKind.InvalidStructuredOutput, message).WithAttempts(attempts);

    private static SynapseCost AggregateCost(IReadOnlyList<SynapseCost> costs)
    {
        if (costs.Count == 0)
        {
            return SynapseCost.Unknown();
        }

        var total = costs[0];
        for (var i = 1; i < costs.Count; i++)
        {
            total = SynapseCost.Add(total, costs[i]);
        }

        return total;
    }

    internal static string StructuredPrompt(StructuredSpec spec) =>
        "Return exactly one JSON value that conforms to this JSON Schema. Do not include Markdown fences or commentary.\n"
        + spec.Schema.GetRawText();

    private sealed record StructuredJsonOutcome(JsonElement Element, SynapseResponse Response, StructuredOutputMode Mode);
}
