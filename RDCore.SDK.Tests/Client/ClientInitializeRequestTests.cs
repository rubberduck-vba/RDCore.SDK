using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using RDCore.SDK.Client;
using RDCore.SDK.Client.Connection;
using RDCore.SDK.Platform;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;

namespace RDCore.Tests.Client;

/// <summary>
/// The language a client names in the <c>initialize</c> request it sends its child, made when the request is: a component that starts another names the
/// language its own workspace is written in, however it was settled; the platform's client app names the one the user gave, and none otherwise.
/// </summary>
[TestClass]
public sealed class ClientInitializeRequestTests
{
    private sealed class App(CoreServerComponent component, SdkAppOptions options)
        : RDCoreClientApp(Options.Create(options), Substitute.For<IChildConnectionFactory>(), NullLogger<RDCoreClientApp>.Instance)
    {
        public override CoreServerComponent PlatformComponent => component;

        public InitializeParams Request() => CreateInitializationParams();

        protected override void ConfigureHandlers(IRDCoreLSPHandlerConfigurationBuilder builder)
        {
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
        }
    }

    // the workspace's language settled after the client started, as a language server's is by its own initialize, and given by no setting.
    [TestMethod]
    [DataRow(CoreServerComponent.EnvironmentHost, "vb6", DisplayName = "a component that starts another: its workspace's language")]
    [DataRow(CoreServerComponent.ClientApp, null, DisplayName = "the platform's client app: none, as the user gave none")]
    public void TheRequest_NamesTheLanguage_AsTheClientIs(CoreServerComponent component, string? language)
    {
        var options = new SdkAppOptions();
        using var app = new App(component, options);
        options.Workspace.Language = "vb6";

        Assert.AreEqual(language, ((RDCoreInitializationOptions)app.Request().InitializationOptions!).Language);
    }
}
