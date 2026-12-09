using System.Globalization;
using System.IO.Abstractions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RDCore.SDK;
using RDCore.SDK.Client;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;
using RDCore.SDK.Workspace;

namespace RDCore.Tests.Server;

/// <summary>
/// A server given no workspace, or an empty one, as a language server whose client opens no folder is, runs in a scratch workspace of its own
/// (<see cref="ScratchWorkspace"/>), which is gone once its host is done, however its application ended. A server given a workspace makes none.
/// </summary>
[TestClass]
[DoNotParallelize] // a process has one scratch workspace: the rows would share it.
public sealed class ServerScratchWorkspaceTests
{
    public enum Ending
    {
        Returns,
        Faults,
        IsCancelled,
    }

    private static readonly string OfThisProcess =
        Path.Combine(ScratchWorkspace.Folder(new FileSystem()), Environment.ProcessId.ToString(CultureInfo.InvariantCulture));

    private sealed class Host : RDCorePlatformServerHost<App>
    {
        protected override string? LogFileName => null;
    }

    // what the application saw of its workspace while it ran: the configured one, and whether it was a folder then.
    private sealed class App(IOptions<SdkAppOptions> options) : IRDCoreServerApp
    {
        public static Ending Ends { get; set; }
        public static (string? Workspace, bool Exists)? Saw { get; set; }

        public CoreServerComponent PlatformComponent => CoreServerComponent.LanguageServer;

        public Task RunAsync(IServiceProvider provider, string[] args)
        {
            var workspace = options.Value.Workspace.WorkspaceUri;
            Saw = (workspace, Directory.Exists(workspace));
            return Ends switch
            {
                Ending.Faults => throw new InvalidOperationException("the application faulted"),
                Ending.IsCancelled => throw new OperationCanceledException(),
                _ => Task.CompletedTask,
            };
        }

        public Task<TResult> SendRequestAsync<TParams, TResult>(TParams request, CancellationToken token) where TParams : IRequest<TResult>
            => throw new NotSupportedException();
        public Task SendNotificationAsync<TParams>(TParams notification, CancellationToken token) where TParams : IRequest
            => throw new NotSupportedException();
        public void LogIfEnabled(LogLevel logLevel, string message) { }
        public void Dispose() { }
    }

    [TestInitialize]
    public void Forget() => App.Saw = null;

    [TestMethod]
    [DataRow(Ending.Returns, false, DisplayName = "no workspace, the application returns")]
    [DataRow(Ending.Faults, false, DisplayName = "no workspace, the application faults")]
    [DataRow(Ending.IsCancelled, false, DisplayName = "no workspace, the application is cancelled")]
    [DataRow(Ending.Returns, true, DisplayName = "an empty workspace, the application returns")]
    public async Task AServerGivenNoWorkspace_RunsInAScratchOne_ThatIsGoneOnceItsHostIsDone(Ending ending, bool empty)
    {
        App.Ends = ending;
        string[] args = empty ? ["--pipe-name", "rdcore-scratch-test", "--workspace", ""] : ["--pipe-name", "rdcore-scratch-test"];

        await new Host().RunMainAsync(args, _ => { });

        Assert.AreEqual((OfThisProcess, true), App.Saw, "the application ran in this process's scratch workspace");
        Assert.IsFalse(Directory.Exists(OfThisProcess), "it is gone once the host is done");
    }

    [TestMethod]
    public async Task AServerGivenAWorkspace_RunsInIt_AndMakesNone()
    {
        var folder = Directory.CreateTempSubdirectory("rdcore-given-").FullName;
        try
        {
            App.Ends = Ending.Returns;

            await new Host().RunMainAsync(["--pipe-name", "rdcore-scratch-test", "--workspace", folder], _ => { });

            Assert.AreEqual((folder, true), App.Saw);
            Assert.IsTrue(Directory.Exists(folder), "a workspace the server was given is not its to delete");
            Assert.IsFalse(Directory.Exists(OfThisProcess));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
