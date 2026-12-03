using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using OmniSharp.Extensions.LanguageServer.Protocol.Server;
using RDCore.SDK.Client;
using RDCore.SDK.Extensibility.Diagnostics;
using RDCore.SDK.Model.Diagnostics;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;
using RDCore.SDK.Server.Services;
using RDCore.SDK.Server.Services.States;

namespace RDCore.SDK.Extensibility;

/// <summary>
/// The server of an extension, as the platform starts it (<see cref="CoreServerComponent.Extension"/>): it reports the findings of its analyzers on
/// each document the language server sends it, when it has any.
/// </summary>
/// <remarks>
/// <para>
/// An extension's app derives from it, gives its <see cref="Analyzers"/>, and adds its own handlers and services in
/// <see cref="ConfigureHandlers"/> and <see cref="ConfigureServices"/>, after the base's.
/// </para>
/// <para>
/// The diagnostics of the findings are made by the factory of the prefix the extension's assembly declares (<see cref="DiagnosticFactory.DeclaredBy"/>).
/// </para>
/// </remarks>
/// <param name="options">The application's options.</param>
/// <param name="serverStateProvider">The state of the server's lifecycle.</param>
/// <param name="healthCheckService">The health check of the derived app.</param>
/// <param name="transportLayer">The connection the language server speaks to the extension over.</param>
/// <param name="logger">The derived app's logger, which writes to its log file.</param>
public class RDCoreExtensionServerApp(
    IOptions<SdkAppOptions> options,
    IServerStateProvider serverStateProvider,
    IHealthCheckService<RDCoreExtensionServerApp> healthCheckService,
    ILanguageServerProtocolTransportLayer transportLayer,
    ILogger<RDCoreExtensionServerApp> logger)
    : RDCoreServerApp(options, serverStateProvider, healthCheckService, transportLayer, logger)
{
    /// <inheritdoc/>
    public override CoreServerComponent PlatformComponent => CoreServerComponent.Extension;

    /// <summary>
    /// The analyzers the extension runs on each document the language server sends it (<see cref="AnalyzerDiagnosticsHandler"/>); none by default, and
    /// then the extension serves no <c>rdcore/diagnostics/document</c>.
    /// </summary>
    protected virtual IReadOnlyList<IModuleAnalyzer> Analyzers => [];

    /// <inheritdoc/>
    protected override void ConfigureHandlers(IRDCoreLSPHandlerConfigurationBuilder builder)
    {
        if (Analyzers.Count > 0)
        {
            builder.WithHandler<AnalyzerDiagnosticsHandler>();
        }
    }

    /// <inheritdoc/>
    protected override void ConfigureServices(IServiceCollection services)
    {
        if (Analyzers.Count == 0)
        {
            return;
        }

        services.AddSingleton<ICoreDiagnosticsFactory>(DiagnosticFactory.DeclaredBy(GetType().Assembly));
        foreach (var analyzer in Analyzers)
        {
            services.AddSingleton(analyzer);
        }
    }

    /// <inheritdoc/>
    protected override void RegisterServerCapabilities(ILanguageServer server, ClientCapabilities clientCapabilities)
    {
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
    }
}
