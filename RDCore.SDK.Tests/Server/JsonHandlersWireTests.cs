using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.JsonRpc.Server;
using OmniSharp.Extensions.LanguageServer.Client;
using RDCore.SDK.Client;
using RDCore.SDK.Client.Connection;
using RDCore.SDK.Platform;
using RDCore.SDK.Server;
using System.Collections.Concurrent;
using System.IO.Pipelines;
using System.Text.Json;
using OmniSharpLanguageServer = OmniSharp.Extensions.LanguageServer.Server.LanguageServer;

namespace RDCore.Tests.Server;

/// <summary>
/// A handler of one method whose parameters and answer are JSON as written (<see cref="IRDCoreLSPHandlerConfigurationBuilder.WithJsonRequest"/>,
/// <see cref="IRDCoreLSPHandlerConfigurationBuilder.WithJsonNotification"/>, <see cref="OmniSharpJson.SendJsonNotification"/>), over the wire: what the
/// peer writes reaches it as written, its answer and its refusal reach the peer, a cancelled request cancels its token, a request is answered while another
/// waits, and notifications are handled in the order they were sent.
/// </summary>
[TestClass]
[TestCategory("Slow")]
public sealed class JsonHandlersWireTests
{
    // a cap on a hang, not a budget: each wait is on the event itself, which a loaded machine gives as late as it does.
    private static readonly TimeSpan SafetyCap = TimeSpan.FromMinutes(5);

    private static async Task<(OmniSharpLanguageServer Server, LanguageClient Client)> ConnectAsync(
        Action<IRDCoreLSPHandlerConfigurationBuilder> server, Action<IRDCoreLSPHandlerConfigurationBuilder> client, CancellationToken token)
    {
        var toServer = new Pipe();
        var toClient = new Pipe();
        var serving = OmniSharpLanguageServer.From(options =>
        {
            options.WithInput(toServer.Reader).WithOutput(toClient.Writer);
            server(new RDCoreLanguageServerHandlersConfigurationBuilder(options));
        }, token);
        var connecting = LanguageClient.From(options =>
        {
            options.WithInput(toClient.Reader).WithOutput(toServer.Writer);
            client(new RDCoreLanguageClientHandlersConfigurationBuilder(options));
        }, token);
        await Task.WhenAll(serving, connecting);
        return (await serving, await connecting);
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public async Task ARequest_ReachesItsHandlerAsWritten_AndItsAnswerReachesThePeerAsWritten()
    {
        using var timeout = new CancellationTokenSource(SafetyCap);
        string? received = null;
        var (server, client) = await ConnectAsync(
            builder => builder.WithJsonRequest("ext/echo", (parameters, _) =>
            {
                received = parameters?.GetRawText();
                return Task.FromResult<JsonElement?>(Json("""{"echo":[1,"two",{"at":"2026-11-29T10:20:30"}],"none":null}"""));
            }),
            _ => { }, timeout.Token);
        using var _ = server;
        using var __ = client;

        var answer = await new OmniSharpPlatformChannel(client).SendRequestAsync(
            "ext/echo", Json("""{"runId":"r1","filter":{"tests":["A.B"]}}"""), timeout.Token);

        Assert.AreEqual("""{"runId":"r1","filter":{"tests":["A.B"]}}""", received);
        Assert.AreEqual("""{"echo":[1,"two",{"at":"2026-11-29T10:20:30"}],"none":null}""", answer?.GetRawText());
    }

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public async Task AHandlerThatAnswersNothing_IsAnsweredNull()
    {
        using var timeout = new CancellationTokenSource(SafetyCap);
        var (server, client) = await ConnectAsync(
            builder => builder.WithJsonRequest("ext/none", (_, _) => Task.FromResult<JsonElement?>(null)),
            _ => { }, timeout.Token);
        using var _ = server;
        using var __ = client;

        var answer = await new OmniSharpPlatformChannel(client).SendRequestAsync("ext/none", Json("{}"), timeout.Token);

        Assert.IsNull(answer);
    }

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public async Task ARefusal_ReachesThePeer_WithItsCodeAndMessage()
    {
        using var timeout = new CancellationTokenSource(SafetyCap);
        var (server, client) = await ConnectAsync(
            builder => builder.WithJsonRequest("ext/refused", (_, _) => throw new RpcErrorException(-32803, null!, "No such test 'A.B'.")),
            _ => { }, timeout.Token);
        using var _ = server;
        using var __ = client;

        var refused = await Assert.ThrowsAsync<RequestException>(
            () => new OmniSharpPlatformChannel(client).SendRequestAsync("ext/refused", Json("{}"), timeout.Token));

        Assert.AreEqual(-32803, refused.ErrorCode);
        Assert.AreEqual("No such test 'A.B'.", refused.Message);
    }

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public async Task ARequestThePeerCancels_CancelsItsHandlersToken()
    {
        using var timeout = new CancellationTokenSource(SafetyCap);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (server, client) = await ConnectAsync(
            builder => builder.WithJsonRequest("ext/long", async (_, token) =>
            {
                started.TrySetResult();
                try
                {
                    await Task.Delay(Timeout.Infinite, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    // heard from the handler's own wait: a registration it disposes as it wakes may never run its callback.
                    cancelled.TrySetResult();
                    throw;
                }

                return null;
            }),
            _ => { }, timeout.Token);
        using var _ = server;
        using var __ = client;
        using var asked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);

        var answering = new OmniSharpPlatformChannel(client).SendRequestAsync("ext/long", Json("{}"), asked.Token);
        await started.Task.WaitAsync(timeout.Token);
        await asked.CancelAsync();

        await cancelled.Task.WaitAsync(timeout.Token);
        await Assert.ThrowsAsync<OperationCanceledException>(() => answering);
    }

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public async Task ARequest_IsAnswered_WhileAnotherWaits()
    {
        using var timeout = new CancellationTokenSource(SafetyCap);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (server, client) = await ConnectAsync(
            builder => builder
                .WithJsonRequest("ext/run", async (_, token) =>
                {
                    started.TrySetResult();
                    await released.Task.WaitAsync(token);
                    return Json("\"ran\"");
                })
                .WithJsonRequest("ext/discover", (_, _) => Task.FromResult<JsonElement?>(Json("\"found\""))),
            _ => { }, timeout.Token);
        using var _ = server;
        using var __ = client;
        var channel = new OmniSharpPlatformChannel(client);

        var running = channel.SendRequestAsync("ext/run", Json("{}"), timeout.Token);
        await started.Task.WaitAsync(timeout.Token);
        var found = await channel.SendRequestAsync("ext/discover", Json("{}"), timeout.Token);
        Assert.IsFalse(running.IsCompleted, "the run waits for its release");
        released.SetResult();

        Assert.AreEqual("found", found?.GetString());
        Assert.AreEqual("ran", (await running)?.GetString());
    }

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public async Task Notifications_AreHandledInTheOrderTheyWereSent_AsTheyWereWritten()
    {
        const int Count = 50;
        using var timeout = new CancellationTokenSource(SafetyCap);
        var heard = new ConcurrentQueue<string?>();
        var all = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (server, client) = await ConnectAsync(
            _ => { },
            builder => builder.WithJsonNotification("ext/result", async (parameters, _) =>
            {
                // a handler that yields: the next one waits for it.
                await Task.Yield();
                heard.Enqueue(parameters?.GetRawText());
                if (heard.Count == Count)
                {
                    all.TrySetResult();
                }
            }),
            timeout.Token);
        using var _ = server;
        using var __ = client;

        for (var index = 0; index < Count; index++)
        {
            server.SendJsonNotification("ext/result", Json($$"""{"index":{{index}}}"""));
        }

        await all.Task.WaitAsync(timeout.Token);

        CollectionAssert.AreEqual(Enumerable.Range(0, Count).Select(index => $$"""{"index":{{index}}}""").ToArray(), heard.ToArray());
    }
}
