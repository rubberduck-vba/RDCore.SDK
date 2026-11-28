using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using OmniSharp.Extensions.LanguageServer.Protocol;
using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using OmniSharp.Extensions.LanguageServer.Protocol.Server;
using OmniSharp.Extensions.LanguageServer.Protocol.Workspace;
using OmniSharp.Extensions.LanguageServer.Server;
using System.Diagnostics.CodeAnalysis;

namespace RDCore.SDK.Server.Configuration;

internal static class ClientConfigurationOptions
{
    // the configuration section a server asks its client for (LSP 3.17 §Configuration Request), when it is started and whenever the client says it changed.
    // workspace.configuration is what says a client answers workspace/configuration; workspace/didChangeConfiguration is a notification any client may send,
    // and workspace.didChangeConfiguration says only whether the client registers for it dynamically. OmniSharp 0.19.9 asks, and reads the notification,
    // only for a client that declares the latter: a client that declares workspace.configuration alone is one whose notification is registered statically.
    // A client that declares the latter but answers no workspace/configuration is not asked: OmniSharp would ask it as it starts, and set its settings to the
    // answer when the answer comes (nothing, or an error) over the settings the client pushed in the meantime. With no section to ask for, it asks nothing,
    // and still takes the settings the client pushes.
    // The section is added once the client said it answers, never added and then removed: OmniSharp asks again 50 ms after its sections change, on a timer,
    // and a section added as the server is built could be asked for while it initializes, after it read the capabilities and before a removal.
    internal static LanguageServerOptions WithClientConfiguration(this LanguageServerOptions options, string section) => options
        .WithServices(services => services.AddTransient<IPipelineBehavior<DidChangeConfigurationParams, Unit>, ConfigurationChangedBehavior>())
        .OnInitialize((server, request, _) =>
        {
            if (!Answers(request.Capabilities))
            {
                return Task.CompletedTask;
            }

            if (!server.Configuration.IsSupported && server.Configuration is ICapability<DidChangeConfigurationCapability> configuration)
            {
                configuration.SetCapability(new DidChangeConfigurationCapability(), request.Capabilities);
            }

            server.Configuration.AddConfigurationItems([new ConfigurationItem { Section = section }]);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Whether a client answers <c>workspace/configuration</c>: it says <c>workspace.configuration</c> is <see langword="true"/>. OmniSharp reads a
    /// <c>false</c> as a capability that is declared, with the value <see langword="false"/>.
    /// </summary>
    internal static bool Answers([NotNullWhen(true)] ClientCapabilities? capabilities) => capabilities?.Workspace?.Configuration is { IsSupported: true, Value: true };
}

// a client that answers workspace/configuration says its configuration changed: the server asks, whatever settings the notification carries - an empty object,
// or settings of its own, are no answer for the section the server asks for. What a client that is not asked says the settings are is taken as it says them.
// The server is resolved as the notification comes in, not injected: OmniSharp 0.19.9 gives ILanguageServer as a dependency only once the server has started
// (every OnStarted delegate and handler done), and a notification that comes in before that (a client pushes its settings once it sent initialized) would
// find no behavior to resolve, and be dropped.
internal sealed class ConfigurationChangedBehavior(IServiceProvider services) : IPipelineBehavior<DidChangeConfigurationParams, Unit>
{
    public Task<Unit> Handle(DidChangeConfigurationParams request, CancellationToken cancellationToken, RequestHandlerDelegate<Unit> next)
    {
        if (request.Settings is not { Type: not JTokenType.Null })
        {
            return next();
        }

        var server = services.GetRequiredService<ILanguageServer>();
        return ClientConfigurationOptions.Answers(server.ClientSettings.Capabilities) && server.Configuration is IDidChangeConfigurationHandler configuration
            ? configuration.Handle(new DidChangeConfigurationParams(), cancellationToken)
            : next();
    }
}
