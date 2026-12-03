using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using RDCore.SDK.Client;
using RDCore.SDK.Client.Connection;
using RDCore.SDK.Platform;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;

namespace RDCore.Tests.Client;

/// <summary>
/// What an <see cref="RDCoreClientApp"/> that overrides nothing is: the standalone client of the language server, whose capabilities are the SDK's and
/// which has nothing of its own to release. <see cref="RDCoreClientApp.ConfigureClientCapabilities"/> is protected, and the app's only other way in is a
/// whole connection, so the app here only opens it.
/// </summary>
[TestClass]
public sealed class ClientAppDefaultsTests
{
    private sealed class BareApp()
        : RDCoreClientApp(Options.Create(new SdkAppOptions()), Substitute.For<IChildConnectionFactory>(), NullLogger<RDCoreClientApp>.Instance)
    {
        public ClientCapabilities Configure(ClientCapabilities capabilities) => ConfigureClientCapabilities(capabilities);

        protected override void ConfigureHandlers(IRDCoreLSPHandlerConfigurationBuilder builder)
        {
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
        }
    }

    [TestMethod]
    public void AnAppThatOverridesNothing_IsTheStandaloneClient()
        => Assert.AreEqual(CoreServerComponent.ClientApp, new BareApp().PlatformComponent);

    [TestMethod]
    public void TheCapabilities_AreSentAsTheSdkBuiltThem()
    {
        var built = new ClientCapabilities();

        Assert.AreSame(built, new BareApp().Configure(built));
    }

    [TestMethod]
    public void DisposingAnAppThatOverridesNothing_DoesNotThrow_EvenTwice()
    {
        var app = new BareApp();

        app.Dispose();
        app.Dispose();
    }
}
