using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.JsonRpc.Client;
using OmniSharp.Extensions.JsonRpc.Server;
using OmniSharp.Extensions.LanguageServer.Client;
using OmniSharp.Extensions.LanguageServer.Server;
using RDCore.SDK.Client;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Serialization;
using System.Collections.Concurrent;
using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using OmniSharpLanguageServer = OmniSharp.Extensions.LanguageServer.Server.LanguageServer;

namespace RDCore.Tests.Server;

/// <summary>
/// A server and a client that read their messages through <see cref="MessagesAsWritten"/>: a string that looks like a date reaches every kind of handler as
/// the peer wrote it, and what each side may send, and when, is what it is on OmniSharp's own input.
/// </summary>
[TestClass]
[TestCategory("Slow")]
public sealed class MessagesAsWrittenWireTests
{
    // a cap on a hang, not a budget: each wait is on the event itself.
    private static readonly TimeSpan SafetyCap = TimeSpan.FromMinutes(5);

    private static async Task<(OmniSharpLanguageServer Server, LanguageClient Client)> ConnectAsync(
        Action<LanguageServerOptions, Pipe> server, Action<LanguageClientOptions, Pipe> client, CancellationToken token)
    {
        var toServer = new Pipe();
        var toClient = new Pipe();
        var serving = OmniSharpLanguageServer.From(options => server(options.WithOutput(toClient.Writer).WithSerializer(new PullDiagnosticsLspSerializer()), toServer), token);
        var connecting = LanguageClient.From(options => client(options.WithOutput(toServer.Writer), toClient), token);
        await Task.WhenAll(serving, connecting).WaitAsync(token);
        return (await serving, await connecting);
    }

    // what a handler is given as JSON, noted, and answered.
    private static Func<JsonElement?, CancellationToken, Task<JsonElement?>> Echo(Action<string?> note) => (parameters, _) =>
    {
        note(parameters?.GetProperty("text").GetString());
        return Task.FromResult(parameters);
    };

    private static Func<JsonElement?, CancellationToken, Task> Hear(TaskCompletionSource<string?> heard) => (parameters, _) =>
    {
        heard.TrySetResult(parameters?.GetProperty("text").GetString());
        return Task.CompletedTask;
    };

    [TestMethod]
    [DataRow("2026-01-31T00:00:00")]
    [DataRow("2026-01-31T00:00:00Z")]
    [DataRow("2026-01-31T12:34:56+02:00")]
    [DataRow("2026-01-31T12:34:56.120")]
    [DataRow("/Date(1700000000000)/")]
    public async Task AStringThatLooksLikeADate_ReachesEveryKindOfHandlerAsWritten_OnBothSides(string text)
    {
        using var timeout = new CancellationTokenSource(SafetyCap);
        var got = new ConcurrentDictionary<string, string?>();
        var heardByServer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var heardByClient = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (server, client) = await ConnectAsync(
            (options, input) =>
            {
                options.WithInputAsWritten(input.Reader.AsStream());
                options.OnRequest<SessionExecuteRequest, ExecuteResult>(RDCorePlatformProtocol.SessionExecute, (request, _) =>
                {
                    got["a typed request, by the server"] = request.Source;
                    return Task.FromResult(new ExecuteResult());
                });
                ((IRDCoreLSPHandlerConfigurationBuilder)new RDCoreLanguageServerHandlersConfigurationBuilder(options))
                    .WithJsonRequest("test/echo", Echo(value => got["a JSON request, by the server"] = value))
                    .WithJsonRequest("test/refuse", (_, _) => throw new RpcErrorException(-32803, null!, text))
                    .WithJsonNotification("test/note", Hear(heardByServer));
            },
            (options, input) =>
            {
                options.OnRequest<SessionInputBoxRequest, InputBoxResult>(RDCorePlatformProtocol.SessionInputBox, (request, _) =>
                {
                    got["a typed request, by the client"] = request.Prompt;
                    return Task.FromResult(new InputBoxResult { Handled = true, Value = request.Prompt });
                });
                ((IRDCoreLSPHandlerConfigurationBuilder)new RDCoreLanguageClientHandlersConfigurationBuilder(options))
                    .WithJsonRequest("test/echo", Echo(value => got["a JSON request, by the client"] = value))
                    .WithJsonRequest("test/refuse", (_, _) => throw new RpcErrorException(-32803, null!, text))
                    .WithJsonNotification("test/note", Hear(heardByClient));
                options.WithInputAsWritten(input.Reader.AsStream());
            },
            timeout.Token);
        using var _ = server;
        using var __ = client;

        await client.SendRequest(RDCorePlatformProtocol.SessionExecute, new JObject { ["source"] = text }).Returning<JToken>(timeout.Token);
        got["a typed result, by the server"] = (await server.SendRequest(new SessionInputBoxRequest { Prompt = text }, timeout.Token)).Value;
        foreach (var (side, peer) in new (string, IResponseRouter)[] { ("the client", client), ("the server", server) })
        {
            var echoed = await peer.SendRequest("test/echo", new JObject { ["text"] = text }).Returning<JToken>(timeout.Token);
            got[$"a JSON result, by {side}"] = (string?)echoed["text"];
            got[$"an error, by {side}"] = (await Assert.ThrowsAsync<RequestException>(
                () => peer.SendRequest("test/refuse", new JObject()).Returning<JToken>(timeout.Token))).Message;
            peer.SendNotification("test/note", new JObject { ["text"] = text });
        }

        got["a notification, by the server"] = await heardByServer.Task.WaitAsync(timeout.Token);
        got["a notification, by the client"] = await heardByClient.Task.WaitAsync(timeout.Token);

        Assert.HasCount(11, got);
        foreach (var (what, read) in got)
        {
            Assert.AreEqual(text, read, what);
        }
    }

    // OmniSharp holds what none of its output filters lets through until the server, or the client, has started. Which filters there are is what the input
    // could change: what they let through once both sides are initialized is the same with OmniSharp's own input.
    [TestMethod]
    [DataRow(false, DisplayName = "a client")]
    [DataRow(true, DisplayName = "a client whose error answers are let through")]
    public async Task WhatEachSideMaySend_BeforeItHasStarted_IsWhatItIsOnOmniSharpsOwnInput(bool answersErrors)
    {
        using var timeout = new CancellationTokenSource(SafetyCap);

        async Task<(bool Server, bool Client)> LetsThroughAsync(bool asWritten)
        {
            var (server, client) = await ConnectAsync(
                (options, input) => _ = asWritten ? options.WithInputAsWritten(input.Reader.AsStream()) : options.WithLifecycleReceiver().WithInput(input.Reader),
                (options, input) =>
                {
                    if (answersErrors)
                    {
                        options.WithErrorAnswersDuringInitialize();
                    }

                    _ = asWritten ? options.WithInputAsWritten(input.Reader.AsStream()) : options.WithInput(input.Reader);
                },
                timeout.Token);
            using (server)
            using (client)
            {
                var message = new OutgoingNotification { Method = "test/note" };
                return (((IServiceProvider)server).GetServices<IOutputFilter>().Any(filter => filter.ShouldOutput(message)),
                    ((IServiceProvider)client).GetServices<IOutputFilter>().Any(filter => filter.ShouldOutput(message)));
            }
        }

        Assert.AreEqual(await LetsThroughAsync(asWritten: false), await LetsThroughAsync(asWritten: true));
    }

    [TestMethod]
    public async Task WhatAServerSendsAsItHandlesInitialize_ComesAfterItsAnswer()
    {
        using var timeout = new CancellationTokenSource(SafetyCap);
        var toServer = new Pipe();
        var toClient = new Pipe();
        var serving = OmniSharpLanguageServer.From(options => options
            .WithInputAsWritten(toServer.Reader.AsStream())
            .WithOutput(toClient.Writer)
            .OnInitialize((server, _, _) =>
            {
                server.SendNotification("test/early");
                return Task.CompletedTask;
            }), timeout.Token);

        // a client of LSP 3 by its capabilities: the server has started once it is told "initialized".
        await SendAsync(toServer.Writer, """
            {"jsonrpc":"2.0","id":1,"method":"initialize","params":{"processId":null,"rootUri":null,"capabilities":{"workspace":{}}}}
            """, timeout.Token);
        using var received = toClient.Reader.AsStream();
        var first = await ReceiveAsync(received, timeout.Token);
        await SendAsync(toServer.Writer, """{"jsonrpc":"2.0","method":"initialized","params":{}}""", timeout.Token);
        using var server = await serving.WaitAsync(timeout.Token);
        var second = await ReceiveAsync(received, timeout.Token);

        Assert.AreEqual(1, (int?)first["id"], first.ToString());
        Assert.IsNotNull(first["result"]);
        Assert.AreEqual("test/early", (string?)second["method"], second.ToString());
    }

    [TestMethod]
    public async Task WhatAClientSendsBeforeItIsInitialized_ComesAfterInitialized()
    {
        using var timeout = new CancellationTokenSource(SafetyCap);
        var toServer = new Pipe();
        var toClient = new Pipe();
        var connecting = LanguageClient.From(options => options
            .WithOutput(toServer.Writer)
            .OnInitialized((client, _, _, _) =>
            {
                client.SendNotification("test/early");
                return Task.CompletedTask;
            })
            .WithInputAsWritten(toClient.Reader.AsStream()), timeout.Token);

        using var received = toServer.Reader.AsStream();
        var initialize = await ReceiveAsync(received, timeout.Token);
        var answer = new JObject { ["jsonrpc"] = "2.0", ["id"] = initialize["id"], ["result"] = new JObject { ["capabilities"] = new JObject() } };
        await SendAsync(toClient.Writer, answer.ToString(), timeout.Token);
        var next = await ReceiveAsync(received, timeout.Token);
        using var client = await connecting.WaitAsync(timeout.Token);
        var last = await ReceiveAsync(received, timeout.Token);

        Assert.AreEqual("initialize", (string?)initialize["method"]);
        Assert.AreEqual("initialized", (string?)next["method"], next.ToString());
        Assert.AreEqual("test/early", (string?)last["method"], last.ToString());
    }

    // the client's loop is over once it has completed its reader, which disposes the stream.
    [TestMethod]
    public async Task AnInputThatEndsInsideAMessage_EndsTheLoopThatReadsIt()
    {
        using var timeout = new CancellationTokenSource(SafetyCap);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        PipeWriter? toClient = null;
        var (server, client) = await ConnectAsync(
            (options, input) => options.WithInputAsWritten(input.Reader.AsStream()),
            (options, input) =>
            {
                toClient = input.Writer;
                options.WithInputAsWritten(new NotedDisposal(input.Reader.AsStream(), ended));
            },
            timeout.Token);
        using var _ = server;
        using var __ = client;

        await toClient!.WriteAsync(Encoding.ASCII.GetBytes("Content-Length: 80\r\n\r\n{\"jsonrpc\":"), timeout.Token);
        await toClient.CompleteAsync();

        await ended.Task.WaitAsync(timeout.Token);
    }

    // a stream that says when it is disposed.
    private sealed class NotedDisposal(Stream inner, TaskCompletionSource disposed) : Stream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => inner.ReadAsync(buffer, cancellationToken);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => inner.ReadAsync(buffer, offset, count, cancellationToken);

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
                disposed.TrySetResult();
            }

            base.Dispose(disposing);
        }
    }

    private static async Task SendAsync(PipeWriter writer, string body, CancellationToken token)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        _ = await writer.WriteAsync(Encoding.ASCII.GetBytes($"Content-Length: {bytes.Length}\r\n\r\n"), token);
        _ = await writer.WriteAsync(bytes, token);
    }

    private static async Task<JObject> ReceiveAsync(Stream received, CancellationToken token)
    {
        var header = new StringBuilder();
        var one = new byte[1];
        while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            await received.ReadExactlyAsync(one, token);
            header.Append((char)one[0]);
        }

        var body = new byte[int.Parse(header.ToString()["Content-Length: ".Length..].Trim(), System.Globalization.CultureInfo.InvariantCulture)];
        await received.ReadExactlyAsync(body, token);
        return JObject.Parse(Encoding.UTF8.GetString(body));
    }
}
