using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Newtonsoft.Json.Linq;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.LanguageServer.Client;
using OmniSharp.Extensions.LanguageServer.Protocol.Client;
using OmniSharp.Extensions.LanguageServer.Server;
using RDCore.SDK.Server;
using System.Collections.Concurrent;
using System.IO.Pipelines;
using OmniSharpLanguageServer = OmniSharp.Extensions.LanguageServer.Server.LanguageServer;

namespace RDCore.Tests.Server;

/// <summary>
/// OmniSharp's router writes the parameters of everything it routes as text for a logging scope. A server's named parameters are not written, and its handlers get them as sent.
/// </summary>
[TestClass]
[TestCategory("Slow")]
public sealed class ParametersNotWrittenForAScopeTests
{
    // a cap on a hang, not a budget: each wait is on the event itself.
    private static readonly TimeSpan SafetyCap = TimeSpan.FromMinutes(5);

    // the "Params" of each scope OmniSharp begins, by method.
    private sealed class Scopes : ILoggerProvider, ILogger, IDisposable
    {
        public ConcurrentQueue<(string Method, string? Params)> Written { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable BeginScope<TState>(TState state) where TState : notnull
        {
            if (state is KeyValuePair<string, string>[] pairs && pairs.ToDictionary(pair => pair.Key, pair => pair.Value) is var scope
                && scope.TryGetValue("Params", out var parameters))
            {
                Written.Enqueue((scope["Method"], parameters));
            }

            return this;
        }

        public bool IsEnabled(LogLevel logLevel) => false;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) { }

        public void Dispose() { }
    }

    [TestMethod]
    public async Task TheParametersAServerRoutes_AreNotWrittenAsText_AndReachTheHandlerAsSent()
    {
        using var timeout = new CancellationTokenSource(SafetyCap);
        var scopes = new Scopes();
        var requested = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var noted = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var toServer = new Pipe();
        var toClient = new Pipe();
        var serving = OmniSharpParts.StartAsRDCoreAsync(options =>
        {
            options.WithOutput(toClient.Writer).WithInputAsWritten(toServer.Reader.AsStream());
            options.ConfigureLogging(logging => logging.AddProvider(scopes));
            options.OnJsonRequest("test/request", (parameters, _) =>
            {
                requested.TrySetResult(parameters.ToString());
                return Task.FromResult<JToken>(new JValue(true));
            });
            options.OnJsonNotification("test/note", (parameters, _) =>
            {
                noted.TrySetResult(parameters.ToString());
                return Task.CompletedTask;
            });
        }, timeout.Token);
        var connecting = LanguageClient.From(options => options.WithInput(toClient.Reader).WithOutput(toServer.Writer), timeout.Token);
        await Task.WhenAll(serving, connecting).WaitAsync(timeout.Token);
        using var server = await serving;
        using var client = await connecting;
        var sent = new JObject
        {
            ["text"] = new string('x', 10_000),
            ["date"] = "2026-01-31T00:00:00",
            ["nested"] = new JObject { ["items"] = new JArray(1, JValue.CreateNull(), true) },
        };

        _ = await client.SendRequest("test/request", sent).Returning<JToken>(timeout.Token);
        client.SendNotification("test/note", sent);

        Assert.AreEqual(sent.ToString(), await requested.Task.WaitAsync(timeout.Token));
        Assert.AreEqual(sent.ToString(), await noted.Task.WaitAsync(timeout.Token));
        CollectionAssert.AreEqual(
            new (string, string?)[] { ("test/request", ""), ("test/note", "") },
            scopes.Written.Where(scope => scope.Method.StartsWith("test/", StringComparison.Ordinal)).ToArray());
    }
}
