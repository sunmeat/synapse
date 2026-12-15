using System.Diagnostics;
using Microsoft.Extensions.AI;
using Sunmeat.Synapse.Testing;

namespace Sunmeat.Synapse.Tests;

public sealed class RoutingAndPublicApiTests
{
    [Fact]
    public async Task FromChatClient_AnswersAndDoesNotDisposeUnownedClient()
    {
        var fake = new ScriptedChatClient().Respond("Hello from a test double.");
        var ai = Synapse.FromChatClient(fake, ownsClient: false);
        try
        {
            Assert.Equal("Hello from a test double.", await ai.AskAsync("Hello"));
            Assert.Equal(1, fake.CallCount);
        }
        finally
        {
            await ai.DisposeAsync();
        }

        Assert.False(fake.IsDisposed);
        var recorded = Assert.Single(fake.Requests);
        Assert.Null(recorded.Messages);
    }

    [Fact]
    public async Task OwnedClient_IsDisposedExactlyOnce()
    {
        var fake = new ScriptedChatClient().Respond("ok");
        await using (var ai = Synapse.FromChatClient(fake, ownsClient: true))
        {
            Assert.Equal("ok", await ai.AskAsync("Hello"));
        }

        Assert.True(fake.IsDisposed);
    }

    [Fact]
    public void Builder_ValidatesDuplicatesDefaultAndCapabilities()
    {
        using var first = new ScriptedChatClient();
        using var second = new ScriptedChatClient();
        var builder = Synapse.Create().AddModel("one", first).AddModel("two", second);
        Assert.Throws<InvalidOperationException>(() => builder.Build());
        Assert.Throws<ArgumentException>(() => Synapse.Create().AddModel("one", first).AddModel("ONE", second));
        Assert.Throws<InvalidOperationException>(() => Synapse.Create().AddModel("one", first).Default("missing").Build());
        Assert.Throws<ArgumentException>(() => Synapse.Create().UseChatClient(
            new ModelDescriptor("bad", "fixture", "model", ModelDestination.Local, ModelCapabilities.Embeddings), first));
    }

    [Fact]
    public void Registry_DistinguishesSupportedExperimentalAndUnknown()
    {
        using var fake = new ScriptedChatClient();
        using var ai = Synapse.Create().UseChatClient(new ModelDescriptor("one", "fixture", "future-model",
            ModelDestination.Local, ModelCapabilities.Chat | ModelCapabilities.Tools)
        {
            UnknownCapabilities = ModelCapabilities.JsonMode,
            ExperimentalCapabilities = ModelCapabilities.Vision
        }, fake).Build();

        var descriptor = ai.Models.Get("ONE");
        Assert.Equal("future-model", descriptor.ModelId);
        Assert.Equal(CapabilityState.Supported, descriptor.GetCapabilityState(ModelCapabilities.Tools));
        Assert.Equal(CapabilityState.Unknown, descriptor.GetCapabilityState(ModelCapabilities.JsonMode));
        Assert.Equal(CapabilityState.Experimental, descriptor.GetCapabilityState(ModelCapabilities.Vision));
        Assert.Equal(CapabilityState.Unsupported, descriptor.GetCapabilityState(ModelCapabilities.Embeddings));
        Assert.Single(ai.Models.Find(new ModelRequirements { Tools = true }));
        Assert.Empty(ai.Models.Find(new ModelRequirements { Streaming = true }));
        Assert.Throws<ArgumentException>(() => descriptor.GetCapabilityState(ModelCapabilities.Chat | ModelCapabilities.Tools));
    }

    [Fact]
    public async Task LocalOnly_DeniesRemoteWithoutCallingIt()
    {
        using var remote = new ScriptedChatClient().Respond("remote");
        using var local = new ScriptedChatClient().Respond("local");
        await using var ai = Synapse.Create().AddModel("remote", remote, destination: ModelDestination.Remote)
            .AddModel("local", local).Default("remote").Build();

        var error = await Assertions.ThrowsSynapseAsync(
            () => ai.AskAsync("secret", new SynapseRequestOptions { DataPolicy = DataPolicy.LocalOnly }),
            FailureKind.DataPolicyDenied);
        Assert.Equal(0, remote.CallCount);
        Assert.Equal(0, local.CallCount);
        Assert.Empty(error.Attempts);

        var localResult = await ai.AskAsync("ok", new SynapseRequestOptions { DataPolicy = DataPolicy.LocalOnly, Model = "local" });
        Assert.Equal("local", localResult);
    }

    [Fact]
    public void Router_ExplainIsDeterministicAndShowsRejections()
    {
        using var a = new ScriptedChatClient();
        using var b = new ScriptedChatClient();
        using var c = new ScriptedChatClient();
        using var ai = Synapse.Create()
            .AddModel("local-no-stream", a, ModelCapabilities.Chat)
            .AddModel("local-stream", b, ModelCapabilities.Chat | ModelCapabilities.Streaming, maxOutputTokens: 100)
            .AddModel("remote", c, ModelCapabilities.Chat | ModelCapabilities.Streaming, ModelDestination.Remote)
            .Default("local-no-stream")
            .Routing(routing => routing.Prefer("local-no-stream").Then("local-stream").Then("remote"))
            .Routing(routing => routing.Prefer("local-no-stream").Then("local-stream").Then("remote"))
            .Build();

        var first = ai.Router.Explain(new ModelRequirements { Streaming = true, DataPolicy = DataPolicy.LocalOnly });
        var second = ai.Router.Explain(new ModelRequirements { Streaming = true, DataPolicy = DataPolicy.LocalOnly });
        Assert.Equal("local-stream", first.Selected);
        Assert.Equal(first.Candidates.Select(item => (item.Alias, item.Eligible, item.Reason)),
            second.Candidates.Select(item => (item.Alias, item.Eligible, item.Reason)));
        Assert.Contains(first.Candidates, item => item.Alias == "local-no-stream" && !item.Eligible && item.Reason.Contains("capability"));
        Assert.Contains(first.Candidates, item => item.Alias == "remote" && !item.Eligible && item.Reason.Contains("LocalOnly"));
        Assert.Equal(0, a.CallCount + b.CallCount + c.CallCount);
    }

    [Fact]
    public async Task OrderedRouting_SelectsFirstEligibleLocalModel()
    {
        using var local = new ScriptedChatClient().Respond("local answer");
        using var remote = new ScriptedChatClient().Respond("remote answer");
        await using var ai = Synapse.Create().AddModel("remote", remote, destination: ModelDestination.Remote)
            .AddModel("local", local)
            .Default("remote")
            .Routing(routing => routing.Prefer("local").Then("remote"))
            .Build();

        Assert.Equal("local answer", await ai.AskAsync("Hello"));
        Assert.Equal(1, local.CallCount);
        Assert.Equal(0, remote.CallCount);
        Assert.Equal("local", ai.Router.Explain(new ModelRequirements()).Selected);
    }

    [Fact]
    public async Task ExplicitModel_OverridesRoutingPreference()
    {
        using var local = new ScriptedChatClient().Respond("local answer");
        using var remote = new ScriptedChatClient().Respond("remote answer");
        await using var ai = Synapse.Create().AddModel("remote", remote, destination: ModelDestination.Remote)
            .AddModel("local", local).Default("remote")
            .Routing(routing => routing.Prefer("local").Then("remote")).Build();

        var result = await ai.GenerateAsync("Hello", new SynapseRequestOptions { Model = "remote" });
        Assert.Equal("remote", result.Alias);
        Assert.Equal("remote answer", result.Text);
        Assert.Equal(1, remote.CallCount);
        Assert.Equal(0, local.CallCount);
    }

    [Fact]
    public async Task Fallback_TransientFailureUsesAllowedAlias()
    {
        using var primary = new ScriptedChatClient().RespondError(new SynapseException(FailureKind.RateLimited, "busy"));
        using var secondary = new ScriptedChatClient().Respond("fallback answer");
        await using var ai = Synapse.Create().AddModel("primary", primary).AddModel("secondary", secondary)
            .Default("primary").Fallback(fallback => fallback.Allow("primary", "secondary").OnTransientErrors().MaxAttempts(2)
                .Allow("primary", "secondary").OnTransientErrors().MaxAttempts(2)).Build();

        var result = await ai.GenerateAsync("Hello");
        Assert.Equal("secondary", result.Alias);
        Assert.Equal(2, result.Attempts.Count);
        Assert.Equal(FailureKind.RateLimited, result.Attempts[0].Failure);
        Assert.True(result.Attempts[0].Retryable);
        Assert.Equal("fallback answer", result.Text);
        Assert.Equal(1, secondary.CallCount);
    }

    [Fact]
    public async Task Fallback_AuthenticationFailureIsNotReplayed()
    {
        using var primary = new ScriptedChatClient().RespondError(new SynapseException(FailureKind.Authentication, "bad key", 401));
        using var secondary = new ScriptedChatClient().Respond("should not run");
        await using var ai = Synapse.Create().AddModel("primary", primary).AddModel("secondary", secondary)
            .Default("primary").Fallback(fallback => fallback.Allow("primary", "secondary").MaxAttempts(2)).Build();

        var error = await Assertions.ThrowsSynapseAsync(() => ai.AskAsync("Hello"), FailureKind.Authentication);
        Assert.Single(error.Attempts);
        Assert.Equal(0, secondary.CallCount);
    }

    [Fact]
    public async Task Retry_IsOptInBoundedAndHasNoRealBackoffInTests()
    {
        using var recovered = new ScriptedChatClient()
            .RespondError(new SynapseException(FailureKind.RateLimited, "busy", retryAfter: TimeSpan.FromSeconds(1)))
            .Respond("recovered");
        await using var ai = Synapse.Create().AddModel("primary", recovered).Default("primary")
            .Retry(retry => retry.BaseDelay(TimeSpan.Zero).MaxDelay(TimeSpan.Zero).Jitter(0)).Build();

        var result = await ai.GenerateAsync("Hello", new SynapseRequestOptions { TransientRetries = 1 });
        Assert.Equal("recovered", result.Text);
        Assert.Equal(2, result.Attempts.Count);

        using var alwaysFails = new ScriptedChatClient()
            .RespondError(new SynapseException(FailureKind.RateLimited, "busy"))
            .RespondError(new SynapseException(FailureKind.RateLimited, "busy"));
        await using var bounded = Synapse.Create().AddModel("primary", alwaysFails).Default("primary")
            .Retry(retry => retry.BaseDelay(TimeSpan.Zero).MaxDelay(TimeSpan.Zero).Jitter(0)).Build();
        var error = await Assertions.ThrowsSynapseAsync(
            () => bounded.AskAsync("Hello", new SynapseRequestOptions { TransientRetries = 1 }), FailureKind.RateLimited);
        Assert.Equal(2, error.Attempts.Count);
        Assert.Equal(2, alwaysFails.CallCount);
    }

    [Fact]
    public async Task UnicodeInputAndOutputArePreservedExactly()
    {
        const string input = "Ґ Є І Ї CJK 漢字 RTL مرحبا emoji 🧠 e\u0301";
        var fake = new ScriptedChatClient((messages, _, _) =>
            Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, messages.Single().Text)))).RecordContent();
        await using var ai = Synapse.FromChatClient(fake);
        Assert.Equal(input, await ai.AskAsync(input));
        Assert.Equal(input, fake.Requests.Single().Messages!.Single().Text);
    }

    [Fact]
    public async Task CallerCancellation_RemainsOperationCanceled()
    {
        var fake = new ScriptedChatClient((_, _, token) => WaitForever(token));
        await using var ai = Synapse.FromChatClient(fake);
        using var cancellation = new CancellationTokenSource();
        var pending = ai.AskAsync("Hello", cancellationToken: cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);

        static async Task<ChatResponse> WaitForever(CancellationToken token)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new UnreachableException();
        }
    }

    [Fact]
    public async Task TotalDeadline_BecomesSanitizedTimeout()
    {
        var fake = new ScriptedChatClient(async (_, _, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, "unreachable"));
        });
        await using var ai = Synapse.FromChatClient(fake);
        await Assertions.ThrowsSynapseAsync(
            () => ai.AskAsync("Hello", new SynapseRequestOptions { Timeout = TimeSpan.FromMilliseconds(30) }),
            FailureKind.Timeout);
    }

    [Fact]
    public async Task EmptyInputIncompleteAndRefusedOutputsAreNotSuccessfulText()
    {
        using var empty = new ScriptedChatClient().Respond("x", 1, 1);
        await using (var ai = Synapse.FromChatClient(empty))
        {
            await Assert.ThrowsAsync<ArgumentException>(() => ai.AskAsync(string.Empty));
            var noMessages = new ChatMessage[] { new(ChatRole.User, []) };
            await Assert.ThrowsAsync<ArgumentException>(() => ai.GenerateAsync(noMessages));
        }

        using var incomplete = new ScriptedChatClient()
            .Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, "partial")) { FinishReason = ChatFinishReason.Length })
            .Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, "partial")) { FinishReason = ChatFinishReason.Length });
        await using (var ai = Synapse.FromChatClient(incomplete))
        {
            var rich = await ai.GenerateAsync("Hello");
            Assert.Equal(SynapseStatus.Incomplete, rich.Status);
            Assert.Equal("partial", rich.Text);
            await Assertions.ThrowsSynapseAsync(() => ai.AskAsync("Hello"), FailureKind.InvalidResponse);
        }

        using var refused = new ScriptedChatClient()
            .Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, "cannot")) { FinishReason = ChatFinishReason.ContentFilter })
            .Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, "cannot")) { FinishReason = ChatFinishReason.ContentFilter });
        await using (var ai = Synapse.FromChatClient(refused))
        {
            var rich = await ai.GenerateAsync("Hello");
            Assert.Equal(SynapseStatus.Blocked, rich.Status);
            await Assertions.ThrowsSynapseAsync(() => ai.AskAsync("Hello"), FailureKind.ContentBlocked);
        }
    }
}
