using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RDCore.SDK.Server.Configuration;
using RDCore.SDK.Server.Services;
using RDCore.SDK.Server.Services.States;
using RDCore.SDK.Workspace;
using System.IO.Abstractions;

namespace RDCore.SDK.Server;

/// <summary>
/// Simplifies implementing a <c>RDCore</c> <em>LSP server</em> application.
/// </summary>
/// <remarks>
/// 🧩 Override templated methods to customize your application.<br/>
/// <list type="bullet">
/// <item>Implement (<c>override</c>) <see cref="AppHost{TApp}.ConfigureExternalLogging(IServiceCollection, ILoggingBuilder, IConfiguration)"/> to override the default <see cref="ILoggingBuilder"/> providers.</item>
/// </list>
/// </remarks>
public class RDCorePlatformServerHost<TApp>() : AppHost<TApp>() 
    where TApp : class, IRDCoreServerApp
{
    /// <summary>
    /// The service that manages the operational state of the language server. Resolved from the built
    /// host so it is the same singleton the app, the lifecycle handlers and the health check share.
    /// </summary>
    protected IServerStateProvider ServerStateProvider
        => HostServices?.GetService<IServerStateProvider>()
           ?? throw new InvalidOperationException("The server state provider is not available until the host is built.");
    /// <summary>
    /// Gets the application exit code corresponding to the current <see cref="ServerState"/>.
    /// </summary>
    public override int ExitCode => HostServices?.GetService<IServerStateProvider>()?.State.ExitCode ?? 1;

    /// <summary>
    /// A server writes nothing to its console (<see cref="AppHost{TApp}.WritesToConsole"/>): its client is on a pipe, and its log is in its file.
    /// </summary>
    protected override bool WritesToConsole => false;

    /// <summary>
    /// A server logs to a file named for its executable (<c>RDCore.LanguageServer.log</c>, <c>RDCore.ParseServer.log</c>, <c>RDCore.Diagnostics.log</c>), unless
    /// it names another (<see cref="AppHost{TApp}.LogFileName"/>).
    /// </summary>
    protected override string? LogFileName => $"{Info.Name}.log";

    // the workspace this server made for itself when it was given none; deleted when the host is disposed of.
    private ScratchWorkspace? _scratch;

    /// <summary>
    /// Reads the server's command line into its configuration. A server is started on a pipe (<c>--pipe-name</c>); one that is given no workspace
    /// (<c>--workspace</c>), or an empty one, as a language server whose client opens no folder is, is started on a scratch workspace of its own
    /// (<see cref="ScratchWorkspace"/>), which it deletes when the host is disposed of (<see cref="AppHost{TApp}.RunMainAsync(string[])"/>).
    /// </summary>
    /// <param name="configuration">The configuration of the application host being built, which the command line's settings are added to.</param>
    /// <param name="services">The services of the application host being built.</param>
    /// <param name="args">The command-line arguments the server was started with.</param>
    /// <exception cref="ArgumentException">The command line does not parse.</exception>
    /// <exception cref="ArgumentNullException">The command line names no pipe.</exception>
    protected override void Configure(IConfigurationBuilder configuration, IServiceCollection services, string[] args)
    {
        var parsed = SdkCommandLine.Parse(args)
            ?? throw new ArgumentException($"Could not parse command-line arguments: {string.Join(" ", args)}");

        // a server app cannot start without a pipe name:
        _ = parsed.PipeName ?? throw new ArgumentNullException(nameof(SdkAppCommandLineArgs.PipeName));

        // nor without a workspace, which every component reads from a folder: the servers it starts are told this one.
        if (string.IsNullOrEmpty(parsed.WorkspaceUri))
        {
            _scratch ??= ScratchWorkspace.Create(new FileSystem());
            parsed = parsed with { WorkspaceUri = _scratch.Root };
        }

        configuration.AddInMemoryCollection(parsed.ToConfigurationOverrides());
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _scratch?.Dispose();
            _scratch = null;
        }
    }
}
