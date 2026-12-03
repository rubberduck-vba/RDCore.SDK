using CommandLine;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;

namespace RDCore.SDK.Client;

/// <summary>
/// Simplifies implementing a <c>RDCore</c> <em>LSP client</em> application.
/// </summary>
/// <remarks>
/// 🧩 <c>override</c> templated methods to customize your application.<br/>
/// <list type="bullet">
/// <item>Implement <see cref="AppHost{TApp}.Configure(IConfigurationBuilder, IServiceCollection, string[])"/> to override the default <see cref="IConfiguration"/> providers.</item>
/// <item>Implement <see cref="AppHost{TApp}.ConfigureExternalLogging(IServiceCollection, ILoggingBuilder, IConfiguration)"/> to override the default <see cref="ILoggingBuilder"/> providers.</item>
/// </list>
/// </remarks>
/// <typeparam name="TApp">A specific class type implementing <see cref="IRDCoreClientApp"/>.</typeparam>
public abstract class RDCoreLanguageClientHost<TApp>() : AppHost<TApp>()
    where TApp : class, IRDCoreClientApp
{
    protected sealed override void Configure(IConfigurationBuilder configuration, IServiceCollection services, string[] args)
    {
        // a --help or --version command line never reaches here: AppHost.RunAsync answers it and returns
        // before any of this runs, because the parser's answer to one is a default instance that would
        // fail the workspace guard below.
        // 🚧 TODO: a bare `-h` is not one of those — it parses, and leaves the declared Help flag null
        // rather than true, because it is declared `bool?` where a flag wants `bool`. So it still falls
        // into the guard below and exits -1.
        var parsed = SdkCommandLine.Parse(args);

        // a client app cannot start without a workspace:
        _ = parsed.WorkspaceUri ?? throw new ArgumentNullException(nameof(SdkAppCommandLineArgs.WorkspaceUri));

        var overrides = parsed.ToConfigurationOverrides().ToDictionary(pair => pair.Key, pair => pair.Value);
        foreach (var (key, value) in ConfigureOverrides(args, parsed))
        {
            overrides[key] = value;
        }
        configuration.AddInMemoryCollection(overrides);
    }

    /// <summary>
    /// Override to supply additional command-line argument configuration overrides.
    /// </summary>
    /// <param name="initialArgs">The command-line arguments as received.</param>
    /// <param name="baseArgs">The arguments as base SDK app configuration.</param>
    /// <returns></returns>
    protected virtual IEnumerable<(string, string?)> ConfigureOverrides(string[] initialArgs, SdkAppCommandLineArgs baseArgs) => [];

    /// <summary>
    /// Keeps the client <em>process</em> alive for the lifetime of the JSON-RPC connection: runs <see cref="RunSessionAsync"/>, then tears the client
    /// down whether the session ended, faulted or was cancelled.
    /// </summary>
    /// <remarks>
    /// <see cref="RDCoreClientApp.RunAsync(IServiceProvider, string[])"/> returns as soon as the language client is
    /// connected and initialized. A <strong>standalone</strong> client process (e.g. <c>rdc.exe</c>) must not exit at
    /// that point, otherwise the transport pipe closes and the language server tears down. The teardown is the host's, so an override of
    /// <see cref="RunSessionAsync"/> does not repeat it: the host is asked to stop (<see cref="IHostApplicationLifetime.StopApplication"/>), then the
    /// child server gets its graceful LSP <c>shutdown</c> and <c>exit</c> (<see cref="RDCoreClientApp.ShutdownAsync"/>) before the host tears down.
    /// </remarks>
    protected override async Task AfterAppRunAsync(IServiceProvider provider)
    {
        var lifetime = provider.GetRequiredService<IHostApplicationLifetime>();
        try
        {
            await RunSessionAsync(provider, lifetime.ApplicationStopping);
        }
        finally
        {
            lifetime.StopApplication();
            await provider.GetRequiredService<TApp>().ShutdownAsync();
        }
    }

    /// <summary>
    /// The session: what the client process does while the connection is up, and the process ends when it returns.
    /// </summary>
    /// <remarks>
    /// The base implementation waits until the host is asked to stop (Ctrl+C / <c>SIGTERM</c>, surfaced as
    /// <see cref="IHostApplicationLifetime.ApplicationStopping"/>) or <see cref="AppHost{TApp}.ProcessTokenSource"/> is cancelled, which is what a client
    /// with no user interface wants. Override it for a client whose session is something else, such as a shell, or a single request: return when the
    /// session is over, and do not stop the host or shut the client down, which the caller does afterwards, whatever the way the session ends.
    /// </remarks>
    /// <param name="provider">The services of the running host.</param>
    /// <param name="stopping">Cancelled when the host is asked to stop (<see cref="IHostApplicationLifetime.ApplicationStopping"/>).</param>
    protected virtual async Task RunSessionAsync(IServiceProvider provider, CancellationToken stopping)
    {
        var shutdown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        static void Signal(object? state) => ((TaskCompletionSource)state!).TrySetResult();
        using var lifetimeRegistration = stopping.Register(Signal, shutdown);
        using var processRegistration = ProcessTokenSource.Token.Register(Signal, shutdown);

        LogIfEnabled(LogLevel.Information, "🔌 Language client connected. Press Ctrl+C to disconnect and exit.");
        await shutdown.Task;
        LogIfEnabled(LogLevel.Information, "🔌 Shutdown signal received; disconnecting language client...");
    }
}
