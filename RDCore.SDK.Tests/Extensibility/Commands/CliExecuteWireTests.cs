using Microsoft.Extensions.DependencyInjection;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.JsonRpc.Server;
using OmniSharp.Extensions.LanguageServer.Client;
using OmniSharp.Extensions.LanguageServer.Protocol.Server;
using RDCore.SDK.Extensibility.Commands;
using RDCore.SDK.Platform.Commands;
using System.Collections.Concurrent;
using System.IO.Pipelines;
using OmniSharpLanguageServer = OmniSharp.Extensions.LanguageServer.Server.LanguageServer;

namespace RDCore.Tests.Extensibility.Commands;

/// <summary>
/// A verb an extension contributes to <c>rdc</c>, run in the extension's process over the wire (<see cref="CliVerbRequests.Execute"/>): it is made with the
/// services of the connection, given the arguments, the workspace and the working folder, and what it writes comes back as notifications of the run, a line
/// at a time and the rest when it ends; their count and its exit code are the answer. A verb the extension does not have is refused.
/// </summary>
[TestClass]
[TestCategory("Slow")]
public sealed class CliExecuteWireTests
{
    // a cap on a hang, not a budget: each wait is on the answer itself, which a loaded machine gives as late as it does.
    private static readonly TimeSpan SafetyCap = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Writes two lines and the start of a third, and ends with the number of its arguments.
    /// </summary>
    /// <param name="server">The extension's connection, which the verb is made with.</param>
    public sealed class Counting(ILanguageServerFacade server) : ICliVerb
    {
        /// <inheritdoc/>
        public Task<int> ExecuteAsync(CliVerbRun run, CancellationToken token)
        {
            ArgumentNullException.ThrowIfNull(server);
            run.Out.Write("first\nsec");
            run.Out.WriteLine("ond");
            run.Error.Write($"partial {string.Join(" ", run.Arguments)} of {run.Workspace} in {run.WorkingFolder}");
            return Task.FromResult(run.Arguments.Count);
        }
    }

    private sealed class Provided : IProvidedCliVerb
    {
        public string Name => "count";

        public string[] Aliases => ["c"];

        public string Summaries => string.Empty;

        public CliVerbWorkspace Workspace => CliVerbWorkspace.CurrentFolder;

        public Type VerbType => typeof(Counting);
    }

    private static async Task<(OmniSharpLanguageServer Extension, LanguageClient LanguageServer)> ConnectAsync(
        Action<CliOutputParams> heard, CancellationToken token)
    {
        var toServer = new Pipe();
        var toClient = new Pipe();
        var serving = OmniSharpLanguageServer.From(server => server
            .WithInput(toServer.Reader)
            .WithOutput(toClient.Writer)
            .WithServices(services => services.AddSingleton(new ExtensionCliVerbs([new Provided()])))
            .WithHandler<CliExecuteHandler>(), token);
        var connecting = LanguageClient.From(client => client
            .WithInput(toClient.Reader)
            .WithOutput(toServer.Writer)
            .OnNotification<CliOutputParams>(CliVerbRequests.Output, heard, new JsonRpcHandlerOptions { RequestProcessType = RequestProcessType.Serial }),
            token);
        await Task.WhenAll(serving, connecting);
        return (await serving, await connecting);
    }

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public async Task AVerb_RunsWithItsArguments_ItsOutputComesBackAsItIsWritten_AndItsExitCodeIsTheAnswer()
    {
        using var timeout = new CancellationTokenSource(SafetyCap);
        var heard = new ConcurrentQueue<CliOutputParams>();
        var all = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (extension, languageServer) = await ConnectAsync(output =>
        {
            heard.Enqueue(output);
            if (heard.Count == 3)
            {
                all.TrySetResult();
            }
        }, timeout.Token);
        using var _ = extension;
        using var __ = languageServer;

        var answer = await languageServer.SendRequest<CliExecuteResult>(
            new CliExecuteParams { RunId = "run-1", Verb = "C", Arguments = ["a", "b"], Workspace = "/work/space", WorkingFolder = "/work" }, timeout.Token);

        // the notifications were sent before the answer; the client may hand them over after it.
        await all.Task.WaitAsync(timeout.Token);

        Assert.AreEqual(2, answer.ExitCode);
        Assert.AreEqual(3, answer.Outputs, "the answer counts what the run sent before it");
        var said = heard.ToArray();
        Assert.IsTrue(said.All(output => output.RunId == "run-1"));
        CollectionAssert.AreEqual(
            new[] { "first\n", "second" + Environment.NewLine }, said.Where(output => !output.IsError).Select(output => output.Text).ToArray());
        CollectionAssert.AreEqual(
            new[] { "partial a b of /work/space in /work" }, said.Where(output => output.IsError).Select(output => output.Text).ToArray());
    }

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public async Task AVerbTheExtensionDoesNotHave_IsRefused()
    {
        using var timeout = new CancellationTokenSource(SafetyCap);
        var (extension, languageServer) = await ConnectAsync(_ => { }, timeout.Token);
        using var _ = extension;
        using var __ = languageServer;

        var refused = await Assert.ThrowsAsync<RequestException>(
            () => languageServer.SendRequest<CliExecuteResult>(new CliExecuteParams { RunId = "run-1", Verb = "other" }, timeout.Token));

        Assert.AreEqual(-32803, refused.ErrorCode, "RequestFailed, whose message is the reason");
        StringAssert.Contains(refused.Message, "other");
    }
}
