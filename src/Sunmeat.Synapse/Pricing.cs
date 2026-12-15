using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Sunmeat.Synapse;

/// <summary>Estimates an upper bound for the tokens a model request may consume.</summary>
public interface ITokenEstimator
{
    /// <summary>Returns a conservative planning estimate for text and serialized schema content.</summary>
    long EstimateUpperBound(string text);
}

/// <summary>
/// UTF-8 byte-length estimator. It is an upper planning bound for common tokenizers, not an exact tokenizer.
/// </summary>
public sealed class Utf8ByteTokenEstimator : ITokenEstimator
{
    /// <summary>Shared stateless instance.</summary>
    public static Utf8ByteTokenEstimator Instance { get; } = new();

    /// <inheritdoc />
    public long EstimateUpperBound(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Encoding.UTF8.GetByteCount(text);
    }
}

internal static class Pricing
{
    private const decimal Million = 1_000_000m;

    public static SynapseCost Estimate(TokenPrice? price, SynapseUsage usage)
    {
        var currency = price?.Currency ?? "USD";
        if (price is null || usage.Source != UsageSource.Reported || usage.InputTokens is not { } input
            || usage.OutputTokens is not { } output || input < 0 || output < 0)
        {
            return SynapseCost.Unknown(currency);
        }

        decimal cached = 0;
        long regularInput = input;
        if (usage.CachedInputTokens is > 0)
        {
            if (price.CachedInput is null || usage.CachedInputTokens > input)
            {
                return SynapseCost.Unknown(currency);
            }

            cached = usage.CachedInputTokens.Value;
            regularInput = input - usage.CachedInputTokens.Value;
        }
        else if (usage.CachedInputTokens is < 0)
        {
            return SynapseCost.Unknown(currency);
        }

        // Reasoning tokens are normally a subset of output tokens; they are deliberately not added again.
        try
        {
            var amount = regularInput * price.Input / Million
                + (decimal)cached * (price.CachedInput ?? 0m) / Million
                + output * price.Output / Million;
            return new SynapseCost(amount, currency, true, false);
        }
        catch (OverflowException)
        {
            return SynapseCost.Unknown(currency);
        }
    }

    public static SynapseCost EstimateEmbedding(TokenPrice? price, SynapseUsage usage)
    {
        var currency = price?.Currency ?? "USD";
        if (price is null || usage.Source != UsageSource.Reported || usage.InputTokens is not { } input || input < 0)
        {
            return SynapseCost.Unknown(currency);
        }

        var cached = usage.CachedInputTokens is > 0 ? usage.CachedInputTokens.Value : 0;
        if (cached > input || (cached > 0 && price.CachedInput is null))
        {
            return SynapseCost.Unknown(currency);
        }

        try
        {
            var amount = (input - cached) * price.Input / Million
                + cached * (price.CachedInput ?? 0m) / Million;
            return new SynapseCost(amount, currency, true, false);
        }
        catch (OverflowException)
        {
            return SynapseCost.Unknown(currency);
        }
    }

    public static long EstimateInputUpperBound(
        IEnumerable<ChatMessage> messages,
        ChatOptions? chatOptions,
        ITokenEstimator estimator)
    {
        long total = 0;
        void Add(long value)
        {
            total = value > long.MaxValue - total ? long.MaxValue : total + value;
        }

        void AddText(string? text)
        {
            if (!string.IsNullOrEmpty(text))
            {
                Add(estimator.EstimateUpperBound(text));
            }
        }

        AddText(chatOptions?.Instructions);
        foreach (var message in messages)
        {
            // Role names and message framing are small in practice; reserve sixteen bytes per message and role.
            Add(16);
            AddText(message.Role.Value);
            foreach (var content in message.Contents)
            {
                switch (content)
                {
                    case TextContent text:
                        AddText(text.Text);
                        break;
                    case FunctionCallContent call:
                        AddText(call.CallId);
                        AddText(call.Name);
                        if (call.Arguments is not null)
                        {
                            if (JsonValueConversion.TryToElement(call.Arguments, out var argumentElement))
                            {
                                Add(estimator.EstimateUpperBound(argumentElement.GetRawText()));
                            }
                            else
                            {
                                Add(64 * 1024);
                            }
                        }

                        break;
                    case FunctionResultContent result:
                        if (result.Result is string value)
                        {
                            Add(estimator.EstimateUpperBound(value));
                        }
                        else if (JsonValueConversion.TryToElement(result.Result, out var resultElement))
                        {
                            Add(estimator.EstimateUpperBound(resultElement.GetRawText()));
                        }
                        else
                        {
                            // An arbitrary typed result may have a larger JSON representation than ToString().
                            Add(1024 * 1024);
                        }

                        break;
                    default:
                        AddText(content.ToString());
                        break;
                }
            }
        }

        if (chatOptions?.Tools is { } tools)
        {
            foreach (var tool in tools)
            {
                if (tool is AIFunctionDeclaration declaration)
                {
                    Add(estimator.EstimateUpperBound(declaration.JsonSchema.GetRawText()));
                    AddText(declaration.Name);
                    AddText(declaration.Description);
                }
            }
        }

        return total;
    }

    public static bool TryReserve(
        ModelDescriptor descriptor,
        IReadOnlyList<ChatMessage> messages,
        ChatOptions? chatOptions,
        SynapseRequestOptions options,
        ITokenEstimator estimator,
        BudgetPolicy policy,
        out decimal amount,
        out string? reason)
    {
        amount = 0;
        reason = null;
        if (options.CostReservation is { } manual)
        {
            amount = manual;
            return true;
        }

        var price = descriptor.Price;
        if (price is null)
        {
            reason = "The selected model has no caller-supplied price.";
            return false;
        }

        if (!string.Equals(price.Currency, policy.Currency, StringComparison.Ordinal))
        {
            reason = "The model price currency differs from the local budget currency.";
            return false;
        }

        var input = EstimateInputUpperBound(messages, chatOptions, estimator);
        var output = chatOptions?.MaxOutputTokens ?? descriptor.MaxOutputTokens;
        if (price.Output > 0 && output is null or <= 0)
        {
            reason = "A maximum output token limit is required to bound output cost.";
            return false;
        }

        try
        {
            var outputBound = output ?? 0;
            var cachedRate = Math.Max(price.Input, price.CachedInput ?? 0m);
            amount = input * cachedRate / 1_000_000m + outputBound * price.Output / 1_000_000m;
            return amount > 0;
        }
        catch (OverflowException)
        {
            reason = "The computed reservation exceeded decimal range.";
            return false;
        }
    }
}
