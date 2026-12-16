using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class CoverageHardeningTests
{
    [Fact]
    public void Usage_NullableNormalizationAndSums()
    {
        Assert.Equal(SynapseUsage.Unavailable, SynapseUsage.From(null));
        var empty = SynapseUsage.From(new UsageDetails());
        Assert.Equal(UsageSource.Unavailable, empty.Source);
        var cleaned = SynapseUsage.From(new UsageDetails
        {
            InputTokenCount = 1,
            OutputTokenCount = -1,
            TotalTokenCount = null,
            CachedInputTokenCount = 0,
            ReasoningTokenCount = null
        });
        Assert.Equal((1L, null, null, 0L, (long?)null, UsageSource.Reported),
            (cleaned.InputTokens, cleaned.OutputTokens, cleaned.TotalTokens, cleaned.CachedInputTokens, cleaned.ReasoningTokens, cleaned.Source));
        Assert.Equal(SynapseUsage.Unavailable, SynapseUsage.Sum([]));
        var sum = SynapseUsage.Sum([
            new SynapseUsage(2, 3, 5, 1, 1, UsageSource.Reported),
            new SynapseUsage(4, 5, 9, 2, 1, UsageSource.Reported)
        ]);
        Assert.Equal((6L, 8L, 14L, 3L, 2L, UsageSource.Reported),
            (sum.InputTokens, sum.OutputTokens, sum.TotalTokens, sum.CachedInputTokens, sum.ReasoningTokens, sum.Source));
        var unavailable = SynapseUsage.Sum([new SynapseUsage(1, 1, 2, null, null, UsageSource.Reported),
            SynapseUsage.Unavailable]);
        Assert.Equal(SynapseUsage.Unavailable, unavailable);
        var missing = SynapseUsage.Sum([
            new SynapseUsage(1, null, 2, null, null, UsageSource.Reported),
            new SynapseUsage(2, 3, null, null, null, UsageSource.Reported)
        ]);
        Assert.Null(missing.OutputTokens);
        Assert.Null(missing.TotalTokens);
        Assert.Throws<OverflowException>(() => SynapseUsage.Sum([
            new SynapseUsage(long.MaxValue, 0, 0, 0, 0, UsageSource.Reported),
            new SynapseUsage(1, 0, 0, 0, 0, UsageSource.Reported)
        ]));
        var cached = SynapseUsage.From(new UsageDetails { InputTokenCount = 0, OutputTokenCount = 0, TotalTokenCount = 0, CachedInputTokenCount = 0 });
        Assert.Equal(UsageSource.Reported, cached.Source);
    }

    [Fact]
    public void Cost_UnknownAndAddition()
    {
        var unknown = SynapseCost.Unknown("EUR", billingUnknown: true);
        Assert.False(unknown.IsKnown);
        Assert.True(unknown.IsEstimate);
        Assert.Equal("EUR", unknown.Currency);
        Assert.True(unknown.BillingUnknown);
        var left = new SynapseCost(1.5m, "USD");
        var right = new SynapseCost(2.5m, "USD", BillingUnknown: true);
        var plus = SynapseCost.Add(left, right);
        Assert.Equal((4m, true), (plus.Amount!.Value, plus.BillingUnknown));
        Assert.False(SynapseCost.Add(left, unknown).IsKnown);
        Assert.False(SynapseCost.Add(left, new SynapseCost(2m, "EUR")).IsKnown);
    }

    [Fact]
    public void Pricing_CoversUnknownCachedOverflowAndEstimateBranches()
    {
        var price = new TokenPrice(1m, 2m, 0.5m);
        Assert.False(Pricing.Estimate(null, SynapseUsage.Unavailable).IsKnown);
        Assert.False(Pricing.Estimate(price, SynapseUsage.Unavailable).IsKnown);
        Assert.False(Pricing.Estimate(price, new SynapseUsage(null, 1, null, null, null, UsageSource.Reported)).IsKnown);
        Assert.False(Pricing.Estimate(price, new SynapseUsage(1, null, null, null, null, UsageSource.Reported)).IsKnown);
        var usage = new SynapseUsage(10, 5, 15, 2, 1, UsageSource.Reported);
        var estimate = Pricing.Estimate(price, usage);
        Assert.Equal(1m * 8 / 1_000_000m + 0.5m * 2 / 1_000_000m + 2m * 5 / 1_000_000m, estimate.Amount);
        var noCacheRate = Pricing.Estimate(new TokenPrice(1m, 2m), new SynapseUsage(10, 5, 15, 1, null, UsageSource.Reported));
        Assert.False(noCacheRate.IsKnown);
        var tooManyCached = Pricing.Estimate(price, new SynapseUsage(10, 5, 15, 11, null, UsageSource.Reported));
        Assert.False(tooManyCached.IsKnown);
        var negativeCached = Pricing.Estimate(price, new SynapseUsage(10, 5, 15, -1, null, UsageSource.Reported));
        Assert.False(negativeCached.IsKnown);
        var zeroCached = Pricing.Estimate(price, new SynapseUsage(10, 5, 15, 0, null, UsageSource.Reported));
        Assert.True(zeroCached.IsKnown);
        var overflowPrice = new TokenPrice(decimal.MaxValue, 0m);
        Assert.False(Pricing.Estimate(overflowPrice, new SynapseUsage(1_000_000, 1, null, null, null, UsageSource.Reported)).IsKnown);

        Assert.False(Pricing.EstimateEmbedding(null, SynapseUsage.Unavailable).IsKnown);
        Assert.False(Pricing.EstimateEmbedding(price, SynapseUsage.Unavailable).IsKnown);
        Assert.True(Pricing.EstimateEmbedding(price, new SynapseUsage(10, null, null, 2, null, UsageSource.Reported)).IsKnown);
        Assert.False(Pricing.EstimateEmbedding(price, new SynapseUsage(10, null, null, 11, null, UsageSource.Reported)).IsKnown);
        Assert.False(Pricing.EstimateEmbedding(new TokenPrice(1m, 0m), new SynapseUsage(10, null, null, 2, null, UsageSource.Reported)).IsKnown);
        Assert.False(Pricing.EstimateEmbedding(new TokenPrice(decimal.MaxValue, 0m),
            new SynapseUsage(1_000_000, null, null, null, null, UsageSource.Reported)).IsKnown);
    }

    [Fact]
    public void Pricing_InputUpperBoundCoversContentShapesAndTools()
    {
        static void Sample(string value) { }
        var tool = AIFunctionFactory.Create(Sample, "sample", "description");
        var options = new ChatOptions
        {
            Instructions = "be concise",
            Tools = [tool],
            MaxOutputTokens = 128
        };
        var messages = new ChatMessage[]
        {
            new(ChatRole.System, "system"),
            new(ChatRole.User, [
                new TextContent("hello"),
                new FunctionCallContent("call", "sample", new Dictionary<string, object?> { ["x"] = 1 }),
                new FunctionCallContent("call2", "sample", null),
                new FunctionResultContent("call", "result"),
                new FunctionResultContent("call", new Dictionary<string, object?> { ["y"] = true }),
                new FunctionResultContent("call", new object()),
                new DataContent(new byte[] { 1, 2 }, "application/octet-stream")
            ])
        };
        var estimate = Pricing.EstimateInputUpperBound(messages, options, Utf8ByteTokenEstimator.Instance);
        Assert.True(estimate > 1024 * 1024);
        Assert.True(Pricing.EstimateInputUpperBound([], null, Utf8ByteTokenEstimator.Instance) == 0);
        Assert.Equal(4, Utf8ByteTokenEstimator.Instance.EstimateUpperBound("abcd"));
        Assert.Throws<ArgumentNullException>(() => Utf8ByteTokenEstimator.Instance.EstimateUpperBound(null!));
        var optionsWithoutTools = new ChatOptions { MaxOutputTokens = 10 };
        Assert.True(Pricing.EstimateInputUpperBound([new ChatMessage(ChatRole.User, "x")], optionsWithoutTools, Utf8ByteTokenEstimator.Instance) > 0);
    }

    [Fact]
    public void Pricing_TryReserveCoversManualMissingPriceCurrencyOutputAndOverflow()
    {
        var descriptor = new ModelDescriptor("p", "fixture", "m", ModelDestination.Local, TestSupport.Full)
        {
            Price = new TokenPrice(1m, 2m),
            MaxOutputTokens = 100
        };
        var policy = new BudgetPolicy { Currency = "USD", MaxPerRequest = 5m, RejectUnknownCost = true };
        Assert.True(Pricing.TryReserve(descriptor, [], null, new SynapseRequestOptions { CostReservation = 1m },
            Utf8ByteTokenEstimator.Instance, policy, out var manual, out _));
        Assert.Equal(1m, manual);
        var noPrice = descriptor with { Price = null };
        Assert.False(Pricing.TryReserve(noPrice, [], null, new SynapseRequestOptions(), Utf8ByteTokenEstimator.Instance, policy, out _, out var p));
        Assert.Contains("no caller-supplied price", p);
        Assert.False(Pricing.TryReserve(descriptor, [], null, new SynapseRequestOptions(), Utf8ByteTokenEstimator.Instance,
            policy with { Currency = "EUR" }, out _, out var c));
        Assert.Contains("currency", c);
        Assert.False(Pricing.TryReserve(descriptor with { MaxOutputTokens = null }, [], new ChatOptions(), new SynapseRequestOptions(),
            Utf8ByteTokenEstimator.Instance, policy, out _, out var o));
        Assert.Contains("maximum output token", o);
        Assert.True(Pricing.TryReserve(descriptor, [new ChatMessage(ChatRole.User, "x")], new ChatOptions { MaxOutputTokens = 10 },
            new SynapseRequestOptions(), Utf8ByteTokenEstimator.Instance, policy, out var amount, out _));
        Assert.True(amount > 0);
        var free = descriptor with { Price = new TokenPrice(0m, 0m), MaxOutputTokens = 100 };
        Assert.False(Pricing.TryReserve(free, [], null, new SynapseRequestOptions(), Utf8ByteTokenEstimator.Instance, policy, out _, out _));
        var overflow = descriptor with { Price = new TokenPrice(decimal.MaxValue, decimal.MaxValue), MaxOutputTokens = int.MaxValue };
        Assert.False(Pricing.TryReserve(overflow, [new ChatMessage(ChatRole.User, "x")], new ChatOptions { MaxOutputTokens = int.MaxValue },
            new SynapseRequestOptions(), Utf8ByteTokenEstimator.Instance, policy with { Currency = "USD" }, out _, out var e));
        Assert.Contains("decimal range", e);
    }

    [Fact]
    public void Results_StatusErrorMappingClassificationAndNormalization()
    {
        foreach (var (status, expectedKind) in new Dictionary<int, FailureKind>
        {
            [401] = FailureKind.Authentication,
            [402] = FailureKind.Authorization,
            [403] = FailureKind.Authorization,
            [408] = FailureKind.ProviderUnavailable,
            [425] = FailureKind.ProviderUnavailable,
            [429] = FailureKind.RateLimited,
            [500] = FailureKind.ProviderUnavailable,
            [503] = FailureKind.ProviderUnavailable,
            [400] = FailureKind.InvalidRequest,
            [404] = FailureKind.InvalidRequest,
            [405] = FailureKind.InvalidRequest,
            [409] = FailureKind.InvalidRequest,
            [413] = FailureKind.InvalidRequest,
            [415] = FailureKind.InvalidRequest,
            [422] = FailureKind.InvalidRequest,
            [300] = FailureKind.Transport,
            [301] = FailureKind.Transport,
            [302] = FailureKind.Transport,
            [303] = FailureKind.Transport,
            [307] = FailureKind.Transport,
            [308] = FailureKind.Transport,
            [418] = FailureKind.Unknown
        })
        {
            Assert.Equal(expectedKind, SynapseErrorMapper.FromStatus(status, "fixture").Kind);
        }

        Assert.Null(SynapseErrorMapper.ParseRetryAfter("  "));
        Assert.Equal(TimeSpan.FromSeconds(2), SynapseErrorMapper.ParseRetryAfter("2"));
        Assert.Equal(TimeSpan.Zero, SynapseErrorMapper.ParseRetryAfter(DateTimeOffset.UtcNow.AddSeconds(-5).ToString("R")));
        Assert.True(SynapseErrorMapper.ParseRetryAfter(DateTimeOffset.UtcNow.AddSeconds(10).ToString("R")) > TimeSpan.Zero);
        Assert.Throws<ArgumentException>(() => SynapseErrorMapper.FromStatus(500, " "));

        var error = new ErrorContent("The model refused the request") { ErrorCode = "refusal" };
        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, [error]));
        Assert.Equal(SynapseStatus.Refused, ResponseClassification.Classify(response));
        Assert.Equal(SynapseStatus.Blocked, ResponseClassification.Classify(new ChatResponse(
            new ChatMessage(ChatRole.Assistant, [new ErrorContent("blocked by safety") { ErrorCode = "content_filter" }]))));
        Assert.Equal(SynapseStatus.Failed, ResponseClassification.Classify(new ChatResponse(
            new ChatMessage(ChatRole.Assistant, [new ErrorContent("other") { ErrorCode = "other" }]))));
        Assert.Equal(SynapseStatus.Blocked, ResponseClassification.Classify(new ChatResponse(new ChatMessage(ChatRole.Assistant, "x")) { FinishReason = ChatFinishReason.ContentFilter }));
        Assert.Equal(SynapseStatus.Incomplete, ResponseClassification.Classify(new ChatResponse(new ChatMessage(ChatRole.Assistant, "x")) { FinishReason = ChatFinishReason.Length }));
        Assert.Equal(FailureKind.Refusal, ResponseClassification.FailureFor(SynapseStatus.Refused, "refused\nlong").Kind);
        Assert.Equal(FailureKind.ContentBlocked, ResponseClassification.FailureFor(SynapseStatus.Blocked, new string('x', 500)).Kind);
        Assert.Equal(FailureKind.InvalidResponse, ResponseClassification.FailureFor(SynapseStatus.Incomplete).Kind);
        Assert.Equal(FailureKind.Unknown, ResponseClassification.FailureFor(SynapseStatus.Failed).Kind);
        Assert.Equal(FailureKind.Unknown, ResponseClassification.FailureFor(SynapseStatus.Success).Kind);

        var original = new SynapseException(FailureKind.Unknown, "x");
        Assert.Same(original, ExceptionNormalizer.Normalize(original, null, default));
        var translated = new SynapseException(FailureKind.RateLimited, "translated");
        Assert.Same(translated, ExceptionNormalizer.Normalize(new Exception(), _ => translated, default));
        Assert.Equal(FailureKind.Unknown, ExceptionNormalizer.Normalize(new Exception(), _ => null, default).Kind);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Equal(FailureKind.Cancelled, ExceptionNormalizer.Normalize(new OperationCanceledException(), null, cts.Token).Kind);
        Assert.Equal(FailureKind.Timeout, ExceptionNormalizer.Normalize(new OperationCanceledException(), null, default).Kind);
        Assert.Equal(FailureKind.Timeout, ExceptionNormalizer.Normalize(new TimeoutException(), null, default).Kind);
        Assert.Equal(FailureKind.Transport, ExceptionNormalizer.Normalize(new HttpRequestException("x", null, System.Net.HttpStatusCode.BadGateway), null, default).Kind);
        Assert.Equal(FailureKind.Transport, ExceptionNormalizer.Normalize(new HttpRequestException("x"), null, default).Kind);
        Assert.Equal(FailureKind.InvalidResponse, ExceptionNormalizer.Normalize(new JsonException("bad"), null, default).Kind);
        Assert.Equal(FailureKind.Unknown, ExceptionNormalizer.Normalize(new InvalidOperationException("bad"), null, default).Kind);
    }

    [Fact]
    public void EndpointPolicy_AllowsHttpsAndLoopbackRejectsUnsafeShapes()
    {
        Assert.Equal(new Uri("https://example.test/v1"), SynapseEndpointPolicy.ValidateBaseUri(new Uri("https://example.test/v1")));
        Assert.Equal(new Uri("http://localhost:11434"), SynapseEndpointPolicy.ValidateBaseUri(new Uri("http://localhost:11434")));
        Assert.Equal(new Uri("http://127.0.0.1:8080"), SynapseEndpointPolicy.ValidateBaseUri(new Uri("http://127.0.0.1:8080")));
        foreach (var value in new[]
                 {
                     "http://example.test/v1", "ftp://example.test", "https://user:pass@example.test",
                     "https://example.test/?q=1", "https://example.test/#fragment", "/relative"
                 })
        {
            Assert.Throws<ArgumentException>(() => SynapseEndpointPolicy.ValidateBaseUri(new Uri(value, UriKind.RelativeOrAbsolute)));
        }

        Assert.Throws<ArgumentNullException>(() => SynapseEndpointPolicy.ValidateBaseUri(null!));
        Assert.True(SynapseEndpointPolicy.IsLoopback(new Uri("https://localhost")));
        Assert.False(SynapseEndpointPolicy.IsLoopback(new Uri("ftp://localhost")));
        Assert.False(SynapseEndpointPolicy.IsLoopback(new Uri("/relative", UriKind.Relative)));
    }
}
