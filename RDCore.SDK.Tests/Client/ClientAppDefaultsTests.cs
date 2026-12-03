using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using RDCore.SDK.Client;
using RDCore.SDK.Client.Connection;
using RDCore.SDK.Platform;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;

namespace RDCore.Tests.Client;

/// <summary>
/// What an <see cref="RDCoreClientApp"/> that overrides nothing is: the standalone client of the language server, that has nothing of its own to release.
/// The base is abstract, so the app here only gives it the members it requires.
/// </summary>
[TestClass]
public sealed class ClientAppDefaultsTests
{
    private sealed class BareApp()
        : RDCoreClientApp(Options.Create(new SdkAppOptions()), Substitute.For<IChildConnectionFactory>(), NullLogger<RDCoreClientApp>.Instance)
    {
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
    public void DisposingAnAppThatOverridesNothing_DoesNotThrow_EvenTwice()
    {
        var app = new BareApp();

        app.Dispose();
        app.Dispose();
    }
}
