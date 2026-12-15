using System.Text.Json;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class StructuredAndToolsTests
{
    private const string ProductJson = """{"name":"Notebook","price":12.50,"currency":"EUR"}""";

    [Fact]
    public async Task NativeStructuredOutput_RequestsSchemaAndDeserializesValidatedValue()
    {
        ChatResponseFormat? capturedFormat = null;
        var fake = new ScriptedChatClient((_, options, _) =>
        {
            capturedFormat = options?.ResponseFormat;
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, ProductJson)));
        });
        await using var ai = TestSupport.Single("primary", fake).Build();

        var product = await ai.AskAsync<Product>("Extract the product.");

        Assert.Equal(new Product("Notebook", 12.50m, "EUR"), product);
        var format = Assert.IsType<ChatResponseFormatJson>(capturedFormat);
        Assert.NotNull(format.Schema);
        Assert.Contains("price", format.Schema!.Value.GetRawText());
        Assert.True(fake.Requests[0].ContentWasCaptured);
    }

    [Fact]
    public async Task StructuredOutput_StrictRejectsMissingNativeCapabilityBeforeNetwork()
    {
        var fake = new ScriptedChatClient();
        await using var ai = TestSupport.Single("primary", fake, ModelCapabilities.Chat).Build();

        await Assertions.ThrowsSynapseAsync(() => ai.AskAsync<Product>("Extract."), FailureKind.CapabilityUnsupported);
        Assert.Equal(0, fake.CallCount);
    }

    [Fact]
    public async Task StructuredOutput_PromptOnlyIsExplicitAndInjectsSchemaInstruction()
    {
        var fake = new ScriptedChatClient().RecordContent().Respond(ProductJson);
        await using var ai = TestSupport.Single("primary", fake, ModelCapabilities.Chat).Build();

        var result = await ai.GenerateStructuredAsync<Product>("Extract.",
            new SynapseRequestOptions { StructuredOutput = new StructuredOutputOptions { Mode = StructuredOutputMode.PromptOnly } });

        Assert.Equal(StructuredOutputMode.PromptOnly, result.Mode);
        Assert.Equal(StructuredOutputMode.PromptOnly, result.Response.StructuredMode);
        var firstMessage = fake.Requests.Single().Messages![0];
        Assert.Equal(ChatRole.System, firstMessage.Role);
        Assert.Contains("JSON Schema", firstMessage.Text);
        Assert.Equal("EUR", result.Value.Currency);
    }

    [Fact]
    public async Task StructuredOutput_ExplicitFallbackToJsonModeIsWarnedAndRecorded()
    {
        var fake = new ScriptedChatClient((_, options, _) =>
        {
            var format = Assert.IsType<ChatResponseFormatJson>(options?.ResponseFormat);
            Assert.Null(format.Schema);
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, ProductJson)));
        });
        await using var ai = TestSupport.Single("primary", fake, ModelCapabilities.Chat | ModelCapabilities.JsonMode).Build();

        var result = await ai.GenerateStructuredAsync<Product>("Extract.",
            new SynapseRequestOptions { StructuredOutput = new StructuredOutputOptions { AllowFallback = true } });

        Assert.Equal(StructuredOutputMode.JsonMode, result.Mode);
        Assert.Equal(StructuredOutputMode.JsonMode, result.Response.StructuredMode);
        Assert.Contains(result.Response.Warnings, warning => warning.Contains("downgraded", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StructuredOutput_InvalidJsonOrSchemaRaisesTypedPathAwareError()
    {
        var fake = new ScriptedChatClient().Respond("""{"name":"Notebook","price":"not-a-number","currency":"EUR"}""");
        await using var ai = TestSupport.Single("primary", fake).Build();

        var error = await Assertions.ThrowsSynapseAsync(() => ai.AskAsync<Product>("Extract."), FailureKind.InvalidStructuredOutput);
        Assert.Contains("#/price", error.Message);
        Assert.Single(error.Attempts);
    }

    [Fact]
    public async Task StructuredOutput_RefusalIsNotMalformedJsonAndIsNotRepaired()
    {
        var fake = new ScriptedChatClient().Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, "no"))
        {
            FinishReason = ChatFinishReason.ContentFilter
        });
        await using var ai = TestSupport.Single("primary", fake).Build();
        var options = new SynapseRequestOptions { StructuredOutput = new StructuredOutputOptions { RepairAttempts = 1 } };

        var error = await Assertions.ThrowsSynapseAsync(() => ai.AskAsync<Product>("Extract.", options), FailureKind.ContentBlocked);
        Assert.Equal(1, fake.CallCount);
        Assert.Single(error.Attempts);
    }

    [Fact]
    public async Task StructuredOutput_RepairIsAdditionalBudgetedAttempt()
    {
        var calls = 0;
        var fake = new ScriptedChatClient((_, _, _) =>
        {
            var current = Interlocked.Increment(ref calls);
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, current == 1 ? "not json" : ProductJson)));
        });
        var price = new TokenPrice(1m, 2m);
        await using var ai = Synapse.Create().UseChatClient(new ModelDescriptor("primary", "fixture", "model",
            ModelDestination.Local, TestSupport.Full)
        { Price = price }, fake).Default("primary")
            .Budget(budget => budget.MaxPerRequest(1m).MaxPerDay(10m)).Build();

        var result = await ai.GenerateStructuredAsync<Product>("Extract.", new SynapseRequestOptions
        {
            CostReservation = 0.002m,
            StructuredOutput = new StructuredOutputOptions { RepairAttempts = 1 }
        });

        Assert.Equal("Notebook", result.Value.Name);
        Assert.Equal(2, fake.CallCount);
        Assert.Equal(2, result.Response.Attempts.Count);
        Assert.True(ai.Usage.GetSnapshot().SpentToday > 0);
        Assert.Equal(0, ai.Usage.GetSnapshot().ReservedToday);
    }

    [Fact]
    public async Task StructuredOutput_CancellationAfterInvalidFirstAttemptStopsRepair()
    {
        using var cancellation = new CancellationTokenSource();
        var fake = new ScriptedChatClient((_, _, _) =>
        {
            cancellation.Cancel();
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "not json")));
        });
        await using var ai = TestSupport.Single("primary", fake).Build();
        var pending = ai.AskAsync<Product>("Extract.", new SynapseRequestOptions
        {
            StructuredOutput = new StructuredOutputOptions { RepairAttempts = 1 }
        }, cancellation.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Equal(1, fake.CallCount);
    }

    [Fact]
    public async Task ManualTools_ReturnCallsWithoutExecutingOrAllowingArbitraryInvocation()
    {
        var invocations = 0;
        var function = AIFunctionFactory.Create((Func<string>)(() =>
        {
            Interlocked.Increment(ref invocations);
            return "must-not-run";
        }), "get_value");
        var fake = new ScriptedChatClient().Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant,
            [new FunctionCallContent("call-1", "get_value", new Dictionary<string, object?>())]))
        {
            FinishReason = ChatFinishReason.ToolCalls
        });
        await using var ai = TestSupport.Single("primary", fake).Build();

        var result = await ai.GenerateAsync("Call it.", new SynapseRequestOptions
        {
            Tools = [function],
            ToolExecution = ToolExecutionMode.Manual
        });

        Assert.Equal(0, invocations);
        var call = Assert.Single(result.Response.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>());
        Assert.Equal("call-1", call.CallId);
        Assert.NotNull(fake.Requests.Single().Options?.Tools);
    }

    [Fact]
    public async Task AutoTools_RequireApprovalExecuteOnceAndReturnFinalAnswer()
    {
        var invocations = 0;
        var approvals = 0;
        var function = AIFunctionFactory.Create((string value) =>
        {
            Interlocked.Increment(ref invocations);
            return "echo:" + value;
        }, "echo");
        var fake = new ScriptedChatClient()
            .RecordContent()
            .Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant,
            [
                new FunctionCallContent("call-1", "echo", new Dictionary<string, object?> { ["value"] = "hello" }),
                new FunctionCallContent("call-2", "echo", new Dictionary<string, object?> { ["value"] = "world" })
            ]))
            {
                FinishReason = ChatFinishReason.ToolCalls
            })
            .Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, "complete")) { FinishReason = ChatFinishReason.Stop });
        await using var ai = TestSupport.Single("primary", fake).Build();

        var result = await ai.GenerateAsync("Run tools.", new SynapseRequestOptions
        {
            Tools = [function],
            ToolExecution = ToolExecutionMode.Auto,
            MaxToolRounds = 3,
            ApproveToolCall = (request, _) =>
            {
                approvals++;
                Assert.Equal("echo", request.Function.Name);
                return ValueTask.FromResult(true);
            }
        });

        Assert.Equal("complete", result.Text);
        Assert.Equal(2, invocations);
        Assert.Equal(2, approvals);
        Assert.Equal(2, fake.CallCount);
        Assert.Equal(2, result.Attempts.Count);
        var secondRequest = fake.Requests[1];
        var resultContents = secondRequest.Messages!.SelectMany(message => message.Contents).OfType<FunctionResultContent>().ToArray();
        Assert.Equal(2, resultContents.Length);
        Assert.Equal("call-1", resultContents[0].CallId);
        Assert.Equal("echo:hello", resultContents[0].Result?.ToString());
        foreach (var forwarded in fake.Requests[0].Options!.Tools!)
        {
            Assert.False(forwarded is AIFunction);
        }
    }

    [Fact]
    public async Task AutoTools_InvalidArgumentsFailBeforeApprovalOrInvocation()
    {
        var invocations = 0;
        var approvals = 0;
        var function = AIFunctionFactory.Create((string value) =>
        {
            Interlocked.Increment(ref invocations);
            return value;
        }, "echo");
        var fake = new ScriptedChatClient().Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant,
            [new FunctionCallContent("bad-1", "echo", new Dictionary<string, object?> { ["wrong"] = "value" })]))
        {
            FinishReason = ChatFinishReason.ToolCalls
        });
        await using var ai = TestSupport.Single("primary", fake).Build();

        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("Run.", new SynapseRequestOptions
        {
            Tools = [function],
            ToolExecution = ToolExecutionMode.Auto,
            ApproveToolCall = (_, _) =>
            {
                approvals++;
                return ValueTask.FromResult(true);
            }
        }), FailureKind.ToolFailed);

        Assert.Equal(0, approvals);
        Assert.Equal(0, invocations);
        Assert.Equal(1, fake.CallCount);
    }

    [Fact]
    public async Task AutoTools_DeniedApprovalPreventsSideEffect()
    {
        var invocations = 0;
        var function = AIFunctionFactory.Create((string value) =>
        {
            Interlocked.Increment(ref invocations);
            return value;
        }, "echo");
        var fake = new ScriptedChatClient().Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant,
            [new FunctionCallContent("call-1", "echo", new Dictionary<string, object?> { ["value"] = "hi" })]))
        {
            FinishReason = ChatFinishReason.ToolCalls
        });
        await using var ai = TestSupport.Single("primary", fake).Build();

        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("Run.", new SynapseRequestOptions
        {
            Tools = [function],
            ToolExecution = ToolExecutionMode.Auto,
            ApproveToolCall = (_, _) => ValueTask.FromResult(false)
        }), FailureKind.ToolFailed);
        Assert.Equal(0, invocations);
        Assert.Equal(1, fake.CallCount);
    }

    [Fact]
    public async Task AutoTools_RoundLimitIsBoundedAndDoesNotExecuteCallFromExhaustedRound()
    {
        var invocations = 0;
        var function = AIFunctionFactory.Create((string value) =>
        {
            Interlocked.Increment(ref invocations);
            return value;
        }, "echo");
        var fake = new ScriptedChatClient((_, _, _) => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant,
            [new FunctionCallContent(Guid.NewGuid().ToString("N"), "echo", new Dictionary<string, object?> { ["value"] = "loop" })]))
        {
            FinishReason = ChatFinishReason.ToolCalls
        }));
        await using var ai = TestSupport.Single("primary", fake).Build();

        var error = await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("Loop.", new SynapseRequestOptions
        {
            Tools = [function],
            ToolExecution = ToolExecutionMode.Auto,
            MaxToolRounds = 2,
            ApproveToolCall = (_, _) => ValueTask.FromResult(true)
        }), FailureKind.ToolFailed);
        Assert.Contains("round", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, invocations);
        Assert.Equal(2, fake.CallCount);
    }
}
