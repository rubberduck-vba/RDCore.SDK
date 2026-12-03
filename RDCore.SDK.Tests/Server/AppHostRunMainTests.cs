using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RDCore.SDK;
using RDCore.SDK.Client;
using RDCore.SDK.Server;

namespace RDCore.Tests.Server;

/// <summary>
/// A server's <c>Main</c> runs its host, arms the watchdog with the exit code, and then disposes of the host: a server that does not arm it can be kept
/// alive past its exit by a background thread that does not stop.
/// </summary>
[TestClass]
public sealed class AppHostRunMainTests
{
    // what happened, in order: the watchdog armed with a code, or the host disposed of.
    private sealed class Events
    {
        public List<string> InOrder { get; } = [];
    }

    private sealed class RecordingAppHost(Events events, Func<string[], bool>? answers = null) : AppHost<RecordingAppHost.App>
    {
        protected override void Configure(IConfigurationBuilder configuration, IServiceCollection services, string[] args) { }

        public override bool TryAnswerCommandLine(string[] args, out int exitCode)
        {
            exitCode = 0;
            return answers?.Invoke(args) ?? false;
        }

        protected override void Dispose(bool disposing)
        {
            events.InOrder.Add("disposed");
            base.Dispose(disposing);
        }

        internal sealed class App : IRDCoreApp
        {
            public CoreServerComponent PlatformComponent => CoreServerComponent.LanguageServer;
            public Task RunAsync(IServiceProvider provider, string[] args) => Task.CompletedTask;
            public void LogIfEnabled(LogLevel logLevel, string message) { }
            public void Dispose() { }
        }
    }

    [TestMethod]
    public async Task AHostThatRuns_ArmsTheWatchdogWithItsExitCode_ThenIsDisposed()
    {
        var events = new Events();

        var code = await new RecordingAppHost(events).RunMainAsync([], armed => events.InOrder.Add($"armed {armed}"));

        Assert.AreEqual(0, code);
        CollectionAssert.AreEqual(new[] { "armed 0", "disposed" }, events.InOrder);
    }

    [TestMethod]
    public async Task AHostThatThrows_ExitsWithMinusOne_AndStillArmsTheWatchdog_ThenIsDisposed()
    {
        var events = new Events();
        var host = new RecordingAppHost(events, _ => throw new InvalidOperationException("the command line could not be read"));

        var code = await host.RunMainAsync([], armed => events.InOrder.Add($"armed {armed}"));

        Assert.AreEqual(-1, code);
        CollectionAssert.AreEqual(new[] { "armed -1", "disposed" }, events.InOrder);
    }
}
