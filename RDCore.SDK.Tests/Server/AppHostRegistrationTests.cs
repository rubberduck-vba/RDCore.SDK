using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using RDCore.SDK;
using RDCore.SDK.Client;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Services;
using RDCore.SDK.Server.Services.States;

namespace RDCore.Tests.Server;

[TestClass]
[TestCategory("Slow")]
public class AppHostRegistrationTests
{
    private static IServiceProvider BuildExternalServices()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        services.AddSingleton<IConfiguration>(configuration);
        new TestAppHost().Configure(services, configuration);
        return services.BuildServiceProvider();
    }

    [TestMethod]
    public void ServerStateProvider_IsRegisteredAsASingleton()
    {
        var provider = BuildExternalServices();

        var first = provider.GetRequiredService<IServerStateProvider>();
        var second = provider.GetRequiredService<IServerStateProvider>();

        // the server app, the LSP lifecycle handlers and the health check coordinate through this
        // instance's state and token sources; separate instances break graceful shutdown.
        Assert.AreSame(first, second);
    }

    // the timeout is the one the component is configured with, under the key its command line writes (--shutdown-timeout), and a server that is not told to
    // exit after a shutdown exits when it runs out, cleanly.
    [TestMethod]
    public void AServerThatIsNotToldToExit_AfterAShutdown_ExitsWhenTheConfiguredTimeoutRunsOut()
    {
        const int seconds = 7;
        Assert.AreNotEqual(seconds, new RDCore.SDK.Server.Configuration.SdkServerOptions().ShutdownTimeoutSeconds, "the timeout configured is not the default");
        AssertExitsAfterAShutdownIn(seconds, RDCore.SDK.Server.Configuration.SdkCommandLine
            .Parse(["--shutdown-timeout", seconds.ToString(System.Globalization.CultureInfo.InvariantCulture)]).ToConfigurationOverrides());
    }

    // a component that sets no timeout waits for an Exit as long as the setting's default says.
    [TestMethod]
    public void AServerThatSetsNoShutdownTimeout_WaitsForAnExit_AsLongAsTheDefault()
    {
        var seconds = new RDCore.SDK.Server.Configuration.SdkServerOptions().ShutdownTimeoutSeconds;
        Assert.IsGreaterThan(1, seconds, "the default is over the floor of a second, which would otherwise be what is waited");

        AssertExitsAfterAShutdownIn(seconds, []);
    }

    private static void AssertExitsAfterAShutdownIn(int seconds, IEnumerable<KeyValuePair<string, string?>> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var clock = new ManualClock();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<TimeProvider>(clock);
        new TestAppHost().Configure(services, configuration);
        var sut = services.BuildServiceProvider().GetRequiredService<IServerStateProvider>();
        sut.OnInitialize();
        sut.OnInitialized(OmniSharp.Extensions.LanguageServer.Protocol.Models.InitializeTrace.Off);

        sut.OnShutdown();
        clock.Advance(TimeSpan.FromSeconds(seconds) - TimeSpan.FromMilliseconds(1));
        Assert.IsFalse(sut.ProcessTokenSource.IsCancellationRequested, "the server waits for an Exit for as long as it is configured to");

        clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.IsTrue(sut.ProcessTokenSource.IsCancellationRequested);
        Assert.AreEqual(0, sut.State.ExitCode, "a server that exits after a shutdown exits cleanly");
    }

    [TestMethod]
    public void ServerProcess_StaysTransient()
    {
        var provider = BuildExternalServices();

        Assert.AreNotSame(
            provider.GetRequiredService<IRDCoreServerProcess>(),
            provider.GetRequiredService<IRDCoreServerProcess>());
    }

    // only Windows has the event log: elsewhere the generic host adds no provider of it, and there is nothing to remove.
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void AComponent_DoesNotLogToTheWindowsEventLog()
    {
        // the services as the generic host makes them, which on Windows log warnings and errors to the Application event log.
        var services = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder().Services;
        var configuration = new ConfigurationBuilder().Build();

        new TestAppHost().Configure(services, configuration);

        Assert.IsFalse(services.Any(descriptor => descriptor.ServiceType == typeof(ILoggerProvider)
            && descriptor.ImplementationType == typeof(Microsoft.Extensions.Logging.EventLog.EventLogLoggerProvider)));
    }

    // a component's file log has a rule of its own for every category, which is chosen over one that names only the category.
    [TestMethod]
    [DataRow(false, DisplayName = "a component without a file log")]
    [DataRow(true, DisplayName = "a component with its file log")]
    public void AComponent_DoesNotLogTheWarningOfAMessageHeldUntilTheClientIsInitialized(bool fileLog)
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        services.AddSingleton<IConfiguration>(configuration);

        // a provider that writes whatever it is given: what is not written is what the component's logging filters out.
        var writesEverything = Substitute.For<ILogger>();
        writesEverything.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        var everything = Substitute.For<ILoggerProvider>();
        everything.CreateLogger(Arg.Any<string>()).Returns(writesEverything);
        services.AddLogging(builder => builder.AddProvider(everything));
        new TestAppHost(fileLog ? $"rdcore-tests-held-warning-{Guid.NewGuid():N}.log" : null).Configure(services, configuration);

        using var provider = services.BuildServiceProvider();
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger(RDCore.SDK.Server.Logging.DeferredOutputLogging.Category);

        Assert.IsFalse(logger.IsEnabled(LogLevel.Warning), "OmniSharp warns of each message it holds, and sends it later");
        Assert.IsTrue(logger.IsEnabled(LogLevel.Error));
    }

    // the platform's Symbols folder, then the libraries of its extensions, so that a core library is never shadowed.
    private static void AssertIsSymbolsThenExtensions(RDCore.SDK.Runtime.Libraries.ILibrarySource? source)
    {
        var sources = Assert.IsInstanceOfType<RDCore.SDK.Runtime.Libraries.CompositeLibrarySource>(source).Sources;
        Assert.HasCount(2, sources);
        Assert.IsInstanceOfType<RDCore.SDK.Runtime.Libraries.DirectoryLibrarySource>(sources[0]);
        Assert.IsInstanceOfType<RDCore.SDK.Extensibility.Libraries.ExtensionLibraries>(sources[1]);
    }

    [TestMethod]
    public void TheLibrarySource_ReadsThePlatformsSymbolsFolder_ThenItsExtensionsLibraries()
        => AssertIsSymbolsThenExtensions(BuildExternalServices().GetRequiredService<RDCore.SDK.Runtime.Libraries.ILibrarySource>());

    // the host's container makes the extensions' libraries, gives them its services for the factories, and disposes of them, and of their factories, with
    // itself.
    [TestMethod]
    public void TheExtensionsLibraries_MakeFactoriesWithTheHostsServices_AndAreDisposedOfWithTheHost()
    {
        var provider = (ServiceProvider)BuildExternalServices();
        var libraries = provider.GetRequiredService<RDCore.SDK.Extensibility.Libraries.ExtensionLibraries>();

        var made = Assert.IsInstanceOfType<HostFactory>(libraries.MakeFactory(typeof(HostFactory)));
        Assert.AreSame(provider.GetRequiredService<IConfiguration>(), made.Configuration);
        provider.Dispose();

        Assert.IsTrue(made.IsDisposed);
    }

    public sealed class HostFactory(IConfiguration configuration) : RDCore.SDK.Extensibility.Libraries.IExtensionLibraryFactory, IDisposable
    {
        public IConfiguration Configuration { get; } = configuration;

        public bool IsDisposed { get; private set; }

        public RDCore.SDK.Runtime.Abstract.Execution.IExternalCallProvider Create(
            RDCore.SDK.Runtime.Abstract.Execution.IRuntimeSession session, RDCore.SDK.Extensibility.Libraries.IExtensionRuntime runtime)
            => throw new NotSupportedException();

        public void Dispose() => IsDisposed = true;
    }

    [TestMethod]
    public void AnApplicationsLibrarySource_IsGivenTheSymbolsFolders_AndIsTheOneEveryServiceGets()
    {
        RDCore.SDK.Runtime.Libraries.ILibrarySource? given = null;
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        services.AddSingleton<IConfiguration>(configuration);
        new TestAppHost(libraries: symbols => new RDCore.SDK.Runtime.Libraries.CompositeLibrarySource(given = symbols)).Configure(services, configuration);
        using var provider = services.BuildServiceProvider();

        var source = provider.GetRequiredService<RDCore.SDK.Runtime.Libraries.ILibrarySource>();

        AssertIsSymbolsThenExtensions(given);
        CollectionAssert.AreEqual(new[] { given }, ((RDCore.SDK.Runtime.Libraries.CompositeLibrarySource)source).Sources.ToArray());
        Assert.AreSame(source, provider.GetRequiredService<RDCore.SDK.Runtime.Libraries.ILibrarySource>());
    }

    // the shipped default: every call made and none audited, which is what a platform that states no policy runs with.
    [TestMethod]
    public void AComponentThatStatesNoPolicy_AllowsEveryCall_AndAuditsNone()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        services.AddSingleton<IConfiguration>(configuration);
        new TestAppHost().Configure(services, configuration);
        using var provider = services.BuildServiceProvider();

        var policy = provider.GetRequiredService<RDCore.SDK.Runtime.RuntimeEnvironmentProfile>().ExecutionPolicy;

        Assert.IsTrue(policy.IsPassThrough);
        Assert.AreEqual(RDCore.SDK.Runtime.ExecutionPolicy.Default, policy);
        Assert.IsNotNull(provider.GetService<RDCore.SDK.Server.Auditing.IAuditLog>(), "the component has an audit log for a policy that audits");
    }

    // a rule of the policy the settings give that is ignored reaches the log once, as a warning that names it: the one place an administrator learns it.
    [TestMethod]
    public void ARuleThePolicyIgnores_IsLoggedOnce_AsAWarningNamingIt()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Configuration:Environment:ExecutionPolicy:LibraryImports:Mode"] = "Block",
            ["Configuration:Environment:ExecutionPolicy:LibraryImports:Rules:kernel32:Mode"] = "Allow",
        }).Build();
        services.AddSingleton<IConfiguration>(configuration);
        var logged = Substitute.For<ILogger>();
        logged.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        var everything = Substitute.For<ILoggerProvider>();
        everything.CreateLogger(Arg.Any<string>()).Returns(logged);
        services.AddLogging(builder => builder.AddProvider(everything));
        new TestAppHost().Configure(services, configuration);
        using var provider = services.BuildServiceProvider();

        _ = provider.GetRequiredService<RDCore.SDK.Runtime.RuntimeEnvironmentProfile>();
        _ = provider.GetRequiredService<RDCore.SDK.Runtime.RuntimeEnvironmentProfile>();

        var warnings = logged.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log) && call.GetArguments()[0] is LogLevel.Warning)
            .Select(call => call.GetArguments()[2]?.ToString() ?? string.Empty)
            .Where(text => text.Contains("execution policy:", StringComparison.Ordinal))
            .ToList();
        Assert.HasCount(1, warnings);
        StringAssert.Contains(warnings[0], "'kernel32' of LibraryImports");
        StringAssert.Contains(warnings[0], "less strict");
    }

    // exposes AppHost's protected external-service registration for assertions.
    private sealed class TestAppHost(string? logFileName = null,
        Func<RDCore.SDK.Runtime.Libraries.ILibrarySource, RDCore.SDK.Runtime.Libraries.ILibrarySource>? libraries = null) : AppHost<TestAppHost.FakeApp>
    {
        protected override string? LogFileName => logFileName;

        protected override RDCore.SDK.Runtime.Libraries.ILibrarySource LibrarySource(IServiceProvider provider, RDCore.SDK.Runtime.Libraries.ILibrarySource symbols)
            => libraries is null ? base.LibrarySource(provider, symbols) : libraries(symbols);

        public void Configure(IServiceCollection services, IConfiguration configuration)
            => ConfigureExternalServices(services, configuration);

        protected override void Configure(IConfigurationBuilder configuration, IServiceCollection services, string[] args) { }

        internal sealed class FakeApp : IRDCoreApp
        {
            public CoreServerComponent PlatformComponent => CoreServerComponent.LanguageServer;
            public Task RunAsync(IServiceProvider provider, string[] args) => Task.CompletedTask;
            public void LogIfEnabled(LogLevel logLevel, string message) { }
            public void Dispose() { }
        }
    }
}
