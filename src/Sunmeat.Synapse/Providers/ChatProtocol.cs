using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

internal sealed partial class HttpModelClient
{
    private (string Path, JsonObject Body) ChatPayload(IEnumerable<ChatMessage> messages, ChatOptions? options, bool stream)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (options is { Tools.Count: > 0 } or { ResponseFormat: not null } or { ModelId: not null } or
            { ConversationId: not null } or { RawRepresentationFactory: not null } or { ContinuationToken: not null }
            or { AdditionalProperties.Count: > 0 } or { Reasoning: not null } or { AllowBackgroundResponses: true }
            or { TopP: not null } or { TopK: not null } or { FrequencyPenalty: not null } or { PresencePenalty: not null }
            or { Seed: not null } or { StopSequences.Count: > 0 } or { ToolMode: not null })
        {
            throw new NotSupportedException("The built-in transport supports text, instructions, temperature and output limits. Use a compatible IChatClient for other options.");
        }

        var items = new JsonArray();
        var instructions = new List<string>();
        if (!string.IsNullOrEmpty(options?.Instructions))
        {
            instructions.Add(options.Instructions);
        }

        foreach (var message in messages)
        {
            if (message.Contents.Any(content => content is not TextContent) ||
                (message.Role != ChatRole.User && message.Role != ChatRole.Assistant && message.Role != ChatRole.System))
            {
                throw new NotSupportedException("The built-in transport accepts system, user and assistant text messages.");
            }

            if (message.Role == ChatRole.System && protocol is Protocol.Anthropic or Protocol.Gemini)
            {
                if (items.Count != 0)
                {
                    throw new NotSupportedException("Place system messages before the conversation for this provider.");
                }

                instructions.Add(message.Text);
                continue;
            }

            var role = message.Role.Value;
            JsonNode item = protocol == Protocol.Gemini
                ? new JsonObject { ["role"] = message.Role == ChatRole.Assistant ? "model" : "user", ["parts"] = Parts(message.Text) }
                : new JsonObject { ["role"] = role, ["content"] = message.Text };
            items.Add(item);
        }

        if (items.Count == 0)
        {
            throw new ArgumentException("Provide at least one conversation message.", nameof(messages));
        }

        var body = new JsonObject();
        if (protocol != Protocol.Gemini)
        {
            body["model"] = model;
            body["stream"] = stream;
            body["messages"] = items;
        }

        string system = string.Join("\n\n", instructions);
        var max = options?.MaxOutputTokens;
        var temp = options?.Temperature;
        if (max is <= 0 || temp is { } temperature && !float.IsFinite(temperature))
        {
            throw new ArgumentException("Output limits and temperature must be valid finite values.", nameof(options));
        }

        switch (protocol)
        {
            case Protocol.Anthropic:
                if (system.Length != 0) body["system"] = system;
                body["max_tokens"] = max ?? 1024;
                if (temp is not null) body["temperature"] = temp.Value;
                return ("messages", body);
            case Protocol.Gemini:
                body["contents"] = items;
                if (system.Length != 0)
                {
                    body["systemInstruction"] = new JsonObject { ["parts"] = Parts(system) };
                }

                if (max is not null || temp is not null)
                {
                    var generation = new JsonObject();
                    if (max is not null) generation["maxOutputTokens"] = max.Value;
                    if (temp is not null) generation["temperature"] = temp.Value;
                    body["generationConfig"] = generation;
                }

                return ($"models/{Uri.EscapeDataString(model)}:{(stream ? "streamGenerateContent?alt=sse" : "generateContent")}", body);
            case Protocol.Ollama:
                InsertSystem(items, system);
                if (max is not null || temp is not null)
                {
                    var generation = new JsonObject();
                    if (max is not null) generation["num_predict"] = max.Value;
                    if (temp is not null) generation["temperature"] = temp.Value;
                    body["options"] = generation;
                }

                return ("api/chat", body);
            default:
                InsertSystem(items, system);
                if (max is not null) body[reportStreamUsage ? "max_completion_tokens" : "max_tokens"] = max.Value;
                if (temp is not null) body["temperature"] = temp.Value;
                if (stream && reportStreamUsage)
                {
                    body["stream_options"] = new JsonObject { ["include_usage"] = true };
                }

                return ("chat/completions", body);
        }
    }

    private static void InsertSystem(JsonArray items, string system)
    {
        if (system.Length != 0)
        {
            items.Insert(0, new JsonObject { ["role"] = "system", ["content"] = system });
        }
    }

    private static JsonArray Parts(string text) => new(new JsonObject { ["text"] = text });

    private ChatData DecodeChat(JsonElement root, bool stream)
    {
        if (root.ValueKind != JsonValueKind.Object || Field(root, "error").ValueKind != JsonValueKind.Undefined)
        {
            throw Invalid("The provider returned a protocol error.");
        }

        string text;
        string? finish;
        bool terminal;
        UsageDetails? usage;
        switch (protocol)
        {
            case Protocol.Anthropic:
                var eventType = Text(root, "type");
                var delta = Field(root, "delta");
                var block = Field(root, "content_block");
                if (!stream && Field(root, "content").ValueKind != JsonValueKind.Array)
                {
                    throw Invalid("The provider response is missing content.");
                }

                text = stream ? (Text(delta, "text") ?? Text(block, "text") ?? "") : JoinedText(Field(root, "content"));
                finish = Text(stream ? delta : root, "stop_reason");
                var anthUsage = eventType == "message_start" ? Field(Field(root, "message"), "usage") : Field(root, "usage");
                usage = Counts(anthUsage, "input_tokens", "output_tokens", null);
                // message_start may report an initial output count later superseded by message_delta.
                if (eventType == "message_start" && usage is not null) usage.OutputTokenCount = null;
                terminal = eventType == "message_stop";
                break;
            case Protocol.Gemini:
                if (Text(Field(root, "promptFeedback"), "blockReason") is not null)
                {
                    throw new SynapseException(FailureKind.Rejected, "The provider blocked the prompt.");
                }

                var candidate = First(Field(root, "candidates"));
                if (!stream && candidate.ValueKind != JsonValueKind.Object)
                {
                    throw Invalid("The provider response is missing a candidate.");
                }

                text = JoinedText(Field(Field(candidate, "content"), "parts"));
                finish = Text(candidate, "finishReason");
                terminal = finish is not null;
                usage = !stream || terminal ? Counts(Field(root, "usageMetadata"), "promptTokenCount", "candidatesTokenCount", "totalTokenCount") : null;
                break;
            case Protocol.Ollama:
                var message = Field(root, "message");
                if (!stream && message.ValueKind != JsonValueKind.Object)
                {
                    throw Invalid("The provider response is missing a message.");
                }

                text = Text(message, "content") ?? "";
                finish = Text(root, "done_reason");
                terminal = Field(root, "done").ValueKind == JsonValueKind.True;
                usage = terminal ? Counts(root, "prompt_eval_count", "eval_count", null) : null;
                break;
            default:
                var choice = First(Field(root, "choices"));
                var content = Field(choice, stream ? "delta" : "message");
                if (!stream && content.ValueKind != JsonValueKind.Object)
                {
                    throw Invalid("The provider response is missing a choice message.");
                }

                if (!string.IsNullOrEmpty(Text(content, "refusal")))
                {
                    throw new SynapseException(FailureKind.Rejected, "The provider refused to answer.");
                }

                text = Text(content, "content") ?? "";
                finish = Text(choice, "finish_reason");
                terminal = false;
                usage = Counts(Field(root, "usage"), "prompt_tokens", "completion_tokens", "total_tokens");
                break;
        }

        if (finish is "content_filter" or "SAFETY" or "BLOCKLIST" or "PROHIBITED_CONTENT" or "RECITATION" or "refusal")
        {
            throw new SynapseException(FailureKind.Rejected, "The provider filtered or refused the output.");
        }

        if (finish is "tool_calls" or "tool_use")
        {
            throw Invalid("This transport received an unsupported tool call.");
        }

        ChatFinishReason? normalized = finish switch
        {
            "end_turn" or "stop_sequence" or "stop" or "STOP" => ChatFinishReason.Stop,
            "length" or "max_tokens" or "MAX_TOKENS" => ChatFinishReason.Length,
            _ => null
        };
        return new(text, normalized, usage, terminal);
    }

    private static JsonElement Field(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var property) ? property : default;

    private static JsonElement First(JsonElement array) =>
        array.ValueKind == JsonValueKind.Array && array.GetArrayLength() > 0 ? array[0] : default;

    private static string? Text(JsonElement value, string key)
    {
        var field = Field(value, key);
        return field.ValueKind == JsonValueKind.String ? field.GetString() : null;
    }

    private static string JoinedText(JsonElement array) => array.ValueKind == JsonValueKind.Array
        ? string.Concat(array.EnumerateArray().Select(value => Text(value, "text"))) : "";

    private static UsageDetails? Counts(JsonElement payload, string inputKey, string? outputKey, string? totalKey)
    {
        var input = Count(payload, inputKey);
        var output = Count(payload, outputKey);
        var total = Count(payload, totalKey);
        return input is null && output is null && total is null ? null
            : new UsageDetails { InputTokenCount = input, OutputTokenCount = output, TotalTokenCount = total };
    }

    private static long? Count(JsonElement payload, string? key)
    {
        var field = key is null ? default : Field(payload, key);
        return field.ValueKind == JsonValueKind.Number && field.TryGetInt64(out var count) && count >= 0 ? count : null;
    }

    private sealed record ChatData(string Text, ChatFinishReason? Finish, UsageDetails? Usage, bool Terminal);
}
