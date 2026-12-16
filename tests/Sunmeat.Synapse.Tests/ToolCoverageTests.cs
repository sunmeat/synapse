using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class ToolCoverageTests
{
    [Fact]
    public async Task AutoTools_RejectsUnsafeCombinationsAndInvalidAllowlists()
    {
        var function = AIFunctionFactory.Create((string value) => value, "echo");
        using var fake = new ScriptedChatClient().Respond("unused");
        await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary").WithCache(4, TimeSpan.FromMinutes(1)).Build();
        static ValueTask<bool> Approve(ToolApprovalRequest request, CancellationToken token) => ValueTask.FromResult(true);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", new SynapseRequestOptions
        {
            StructuredOutput = new StructuredOutputOptions(),
            Tools = [function],
            ToolExecution = ToolExecutionMode.Auto,
            ApproveToolCall = Approve
        }), FailureKind.InvalidRequest);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", new SynapseRequestOptions
        {
            CacheMode = CacheMode.Use,
            CachePartition = "tenant",
            Tools = [function],
            ToolExecution = ToolExecutionMode.Auto,
            ApproveToolCall = Approve
        }), FailureKind.InvalidRequest);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", new SynapseRequestOptions
        {
            Tools = [function],
            ToolExecution = ToolExecutionMode.Auto
        }), FailureKind.Configuration);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", new SynapseRequestOptions
        {
            Tools = [function],
            ToolExecution = ToolExecutionMode.Auto,
            ApproveToolCall = Approve
        }, new ChatOptions { Tools = [function] }), FailureKind.InvalidRequest);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", new SynapseRequestOptions
        {
            Tools = null,
            ToolExecution = ToolExecutionMode.Auto,
            ApproveToolCall = Approve
        }), FailureKind.InvalidRequest);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", new SynapseRequestOptions
        {
            Tools = [function, function],
            ToolExecution = ToolExecutionMode.Auto,
            ApproveToolCall = Approve
        }), FailureKind.Configuration);
        await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", new SynapseRequestOptions
        {
            Tools = [null!],
            ToolExecution = ToolExecutionMode.Auto,
            ApproveToolCall = Approve
        }), FailureKind.Configuration);
        Assert.Equal(0, fake.CallCount);
    }

    [Fact]
    public async Task AutoTools_RejectsMalformedCallsBeforeApproval()
    {
        var function = AIFunctionFactory.Create((string value) => value, "echo");
        var calls = new FunctionCallContent[]
        {
            new("bad-1", "echo", new Dictionary<string, object?> { ["value"] = "x" }) { InformationalOnly = true },
            new("bad-2", "echo", new Dictionary<string, object?> { ["value"] = "x" }) { Exception = new InvalidOperationException("x") },
            new("bad-3", "unknown", new Dictionary<string, object?>()),
            new("bad-6", "echo", null),
            new("bad-7", "echo", new Dictionary<string, object?> { ["value"] = new object() })
        };
        for (var callIndex = 0; callIndex < calls.Length; callIndex++)
        {
            var call = calls[callIndex];
            using var fake = new ScriptedChatClient().Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, [call]))
            {
                FinishReason = ChatFinishReason.ToolCalls
            });
            await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary").Build();
            var approvals = 0;
            try
            {
                await ai.GenerateAsync("x", new SynapseRequestOptions
                {
                    Tools = [function],
                    ToolExecution = ToolExecutionMode.Auto,
                    ApproveToolCall = (_, _) =>
                    {
                        approvals++;
                        return ValueTask.FromResult(true);
                    }
                });
                throw new Xunit.Sdk.XunitException($"Malformed call case {callIndex} was accepted.");
            }
            catch (SynapseException error)
            {
                Assert.True(error.Kind == FailureKind.ToolFailed,
                    $"Malformed call case {callIndex}: expected ToolFailed, got {error.Kind}: {error.Message}");
            }

            Assert.Equal(0, approvals);
        }

        using var duplicateFake = new ScriptedChatClient().Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant,
        [
            new FunctionCallContent("same", "echo", new Dictionary<string, object?> { ["value"] = "x" }),
            new FunctionCallContent("same", "echo", new Dictionary<string, object?> { ["value"] = "y" })
        ]))
        { FinishReason = ChatFinishReason.ToolCalls });
        await using var duplicateAi = Synapse.Create().AddModel("primary", duplicateFake).Default("primary").Build();
        await Assertions.ThrowsSynapseAsync(() => duplicateAi.GenerateAsync("x", new SynapseRequestOptions
        {
            Tools = [function],
            ToolExecution = ToolExecutionMode.Auto,
            ApproveToolCall = (_, _) => ValueTask.FromResult(true)
        }), FailureKind.ToolFailed);
        using var tooMany = new ScriptedChatClient().Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant,
        [
            new FunctionCallContent("one", "echo", new Dictionary<string, object?> { ["value"] = "x" }),
            new FunctionCallContent("two", "echo", new Dictionary<string, object?> { ["value"] = "y" })
        ]))
        { FinishReason = ChatFinishReason.ToolCalls });
        await using var tooManyAi = Synapse.Create().AddModel("primary", tooMany).Default("primary").Build();
        await Assertions.ThrowsSynapseAsync(() => tooManyAi.GenerateAsync("x", new SynapseRequestOptions
        {
            Tools = [function],
            ToolExecution = ToolExecutionMode.Auto,
            MaxToolCalls = 1,
            ApproveToolCall = (_, _) => ValueTask.FromResult(true)
        }), FailureKind.ToolFailed);
    }

    [Fact]
    public async Task AutoTools_ApprovalFailuresAreSanitizedAndRespectDeadlines()
    {
        var function = AIFunctionFactory.Create((string value) => value, "echo");
        static ChatResponse Call() => new ChatResponse(new ChatMessage(ChatRole.Assistant,
            [new FunctionCallContent("call-1", "echo", new Dictionary<string, object?> { ["value"] = "x" })]))
        { FinishReason = ChatFinishReason.ToolCalls };

        using (var fake = new ScriptedChatClient().Respond(Call()))
        {
            await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary").Build();
            var error = await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", new SynapseRequestOptions
            {
                Tools = [function],
                ToolExecution = ToolExecutionMode.Auto,
                ApproveToolCall = (_, _) => throw new InvalidOperationException("secret")
            }), FailureKind.ToolFailed);
            Assert.DoesNotContain("secret", error.Message);
        }

        using (var fake = new ScriptedChatClient().Respond(Call()))
        {
            await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary").Build();
            await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", new SynapseRequestOptions
            {
                Tools = [function],
                ToolExecution = ToolExecutionMode.Auto,
                ApproveToolCall = (_, _) => throw new SynapseException(FailureKind.Authentication, "bad")
            }), FailureKind.Authentication);
        }

        using (var fake = new ScriptedChatClient().Respond(Call()))
        {
            await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary").Build();
            await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", new SynapseRequestOptions
            {
                Timeout = TimeSpan.FromMilliseconds(40),
                Tools = [function],
                ToolExecution = ToolExecutionMode.Auto,
                ApproveToolCall = async (_, token) =>
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                    return true;
                }
            }), FailureKind.Timeout);
        }

        using (var fake = new ScriptedChatClient().Respond(Call()))
        {
            await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary").Build();
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(40));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ai.GenerateAsync("x", new SynapseRequestOptions
            {
                Tools = [function],
                ToolExecution = ToolExecutionMode.Auto,
                ApproveToolCall = async (_, token) =>
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                    return true;
                }
            }, cancellationToken: cts.Token));
        }
    }

    [Fact]
    public async Task AutoTools_InvocationSerializationAndSizeFailuresAreContained()
    {
        static ChatResponse Call(string name) => new ChatResponse(new ChatMessage(ChatRole.Assistant,
            [new FunctionCallContent("call-1", name, new Dictionary<string, object?> { ["value"] = "x" })]))
        { FinishReason = ChatFinishReason.ToolCalls };
        var throws = AIFunctionFactory.Create((Func<string>)(() => throw new InvalidOperationException("secret")), "throws");
        using (var fake = new ScriptedChatClient().Respond(Call("throws")))
        {
            await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary").Build();
            var error = await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", new SynapseRequestOptions
            {
                Tools = [throws],
                ToolExecution = ToolExecutionMode.Auto,
                ApproveToolCall = (_, _) => ValueTask.FromResult(true)
            }), FailureKind.ToolFailed);
            Assert.DoesNotContain("secret", error.Message);
        }

        var tooLarge = AIFunctionFactory.Create((Func<string>)(() => new string('x', 100)), "large");
        using (var fake = new ScriptedChatClient().Respond(Call("large")))
        {
            await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary").Build();
            await Assertions.ThrowsSynapseAsync(() => ai.GenerateAsync("x", new SynapseRequestOptions
            {
                Tools = [tooLarge],
                ToolExecution = ToolExecutionMode.Auto,
                MaxToolResultBytes = 10,
                ApproveToolCall = (_, _) => ValueTask.FromResult(true)
            }), FailureKind.ToolFailed);
        }

        var returnsObject = AIFunctionFactory.Create((Func<Product>)(() => new Product("name", 2m, "USD")), "product");
        using (var fake = new ScriptedChatClient().Respond(Call("product")).Respond("done"))
        {
            await using var ai = Synapse.Create().AddModel("primary", fake).Default("primary").Build();
            var result = await ai.GenerateAsync("x", new SynapseRequestOptions
            {
                Tools = [returnsObject],
                ToolExecution = ToolExecutionMode.Auto,
                ApproveToolCall = (_, _) => ValueTask.FromResult(true)
            });
            Assert.Equal("done", result.Text);
            Assert.Equal(2, fake.CallCount);
        }
    }
}
