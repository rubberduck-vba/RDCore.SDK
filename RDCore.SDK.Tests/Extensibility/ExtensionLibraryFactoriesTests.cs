using System.IO.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using RDCore.SDK.Extensibility;
using RDCore.SDK.Extensibility.Libraries;
using RDCore.SDK.Platform;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Server.Configuration;

namespace RDCore.Tests.Extensibility;

/// <summary>
/// How <see cref="ExtensionLibraries"/> makes the factories of the libraries' providers: with the host's services where it has some, with a parameterless
/// constructor where it has none; and how it disposes of what it made, the last made first, when it is disposed of itself.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class ExtensionLibraryFactoriesTests
{
    // what each factory below did, in order: shared by the factories one test makes, reset per test, and so the tests of the class run one at a time.
    private static readonly List<string> Said = [];

    [TestInitialize]
    public void Forget() => Said.Clear();

    public sealed class Parameterless : IExtensionLibraryFactory
    {
        public IExternalCallProvider Create(IRuntimeSession session, IExtensionRuntime runtime) => throw new NotSupportedException();
    }

    public sealed class Configured(IConfiguration configuration, ILoggerFactory loggers) : IExtensionLibraryFactory
    {
        public IConfiguration Configuration { get; } = configuration;

        public ILoggerFactory Loggers { get; } = loggers;

        public IExternalCallProvider Create(IRuntimeSession session, IExtensionRuntime runtime) => throw new NotSupportedException();
    }

    public class Disposable(string name) : IExtensionLibraryFactory, IDisposable
    {
        public string Name { get; } = name;

        public IExternalCallProvider Create(IRuntimeSession session, IExtensionRuntime runtime) => throw new NotSupportedException();

        public void Dispose() => Said.Add($"{Name}.Dispose");
    }

    public sealed class First() : Disposable("First");

    public sealed class Second() : Disposable("Second");

    public sealed class Throwing() : Disposable("Throwing"), IDisposable
    {
        void IDisposable.Dispose()
        {
            Said.Add("Throwing.Dispose");
            throw new InvalidOperationException("the pool would not close");
        }
    }

    public sealed class AsyncOnly : IExtensionLibraryFactory, IAsyncDisposable
    {
        public IExternalCallProvider Create(IRuntimeSession session, IExtensionRuntime runtime) => throw new NotSupportedException();

        public ValueTask DisposeAsync()
        {
            Said.Add("AsyncOnly.DisposeAsync");
            return ValueTask.CompletedTask;
        }
    }

    public sealed class Both : IExtensionLibraryFactory, IDisposable, IAsyncDisposable
    {
        public IExternalCallProvider Create(IRuntimeSession session, IExtensionRuntime runtime) => throw new NotSupportedException();

        public void Dispose() => Said.Add("Both.Dispose");

        public ValueTask DisposeAsync()
        {
            Said.Add("Both.DisposeAsync");
            return ValueTask.CompletedTask;
        }
    }

    public sealed class NotAFactory : IDisposable
    {
        public void Dispose() => Said.Add("NotAFactory.Dispose");
    }

    // libraries that discover nothing and read nothing: what is tested is the factories made, not the extensions found.
    private static ExtensionLibraries Libraries(IServiceProvider? services, ILogger<ExtensionLibraries>? logger = null)
        => new(Substitute.For<IExtensionsProvider>(), Options.Create(new SdkAppOptions()), Substitute.For<IPlatformEnvironment>(),
            Substitute.For<IFileSystem>(), logger ?? NullLogger<ExtensionLibraries>.Instance, services);

    private static ServiceProvider Services()
        => new ServiceCollection().AddSingleton<IConfiguration>(new ConfigurationBuilder().Build()).AddLogging().BuildServiceProvider();

    [TestMethod]
    public void AFactory_IsGivenTheHostsServices_ItsConstructorAsksFor()
    {
        using var services = Services();
        using var libraries = Libraries(services);

        var made = Assert.IsInstanceOfType<Configured>(libraries.MakeFactory(typeof(Configured)));

        Assert.AreSame(services.GetRequiredService<IConfiguration>(), made.Configuration);
        Assert.AreSame(services.GetRequiredService<ILoggerFactory>(), made.Loggers);
    }

    [TestMethod]
    public void WithNoServices_AFactoryWithAParameterlessConstructor_IsMade()
    {
        using var libraries = Libraries(services: null);

        Assert.IsInstanceOfType<Parameterless>(libraries.MakeFactory(typeof(Parameterless)));
    }

    [TestMethod]
    public void WithNoServices_AFactoryThatAsksForServices_CannotBeMade()
    {
        using var libraries = Libraries(services: null);

        Assert.ThrowsExactly<MissingMethodException>(() => libraries.MakeFactory(typeof(Configured)));
    }

    [TestMethod]
    public void AFactoryWhoseServiceTheHostHasNot_CannotBeMade()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        using var libraries = Libraries(services);

        Assert.ThrowsExactly<InvalidOperationException>(() => libraries.MakeFactory(typeof(Configured)));
    }

    [TestMethod]
    public void ATypeThatIsNoFactory_IsRefused_AndStillDisposedOf()
    {
        var libraries = Libraries(services: null);

        Assert.ThrowsExactly<InvalidOperationException>(() => libraries.MakeFactory(typeof(NotAFactory)));
        libraries.Dispose();

        CollectionAssert.AreEqual(new[] { "NotAFactory.Dispose" }, Said);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "Dispose")]
    [DataRow(true, DisplayName = "DisposeAsync")]
    public async Task TheFactoriesMade_AreDisposedOf_TheLastMadeFirst_Once(bool async)
    {
        var libraries = Libraries(services: null);
        libraries.MakeFactory(typeof(First));
        libraries.MakeFactory(typeof(Parameterless));
        libraries.MakeFactory(typeof(Second));

        for (var call = 0; call < 2; call++)
        {
            if (async)
            {
                await libraries.DisposeAsync();
            }
            else
            {
                libraries.Dispose();
            }
        }

        CollectionAssert.AreEqual(new[] { "Second.Dispose", "First.Dispose" }, Said);
    }

    [TestMethod]
    public async Task DisposingAsynchronously_PrefersAFactorysAsynchronousDispose()
    {
        var libraries = Libraries(services: null);
        libraries.MakeFactory(typeof(Both));
        libraries.MakeFactory(typeof(First));

        await libraries.DisposeAsync();

        CollectionAssert.AreEqual(new[] { "First.Dispose", "Both.DisposeAsync" }, Said);
    }

    [TestMethod]
    public void DisposingSynchronously_PrefersAFactorysSynchronousDispose_AndStillDisposesOfOneThatHasOnlyTheOther()
    {
        var libraries = Libraries(services: null);
        libraries.MakeFactory(typeof(AsyncOnly));
        libraries.MakeFactory(typeof(Both));

        libraries.Dispose();

        CollectionAssert.AreEqual(new[] { "Both.Dispose", "AsyncOnly.DisposeAsync" }, Said);
    }

    [TestMethod]
    public void AFactoryThatThrowsAsItIsDisposedOf_IsLogged_AndTheOthersAreStillDisposedOf()
    {
        var logger = Substitute.For<ILogger<ExtensionLibraries>>();
        logger.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        var libraries = Libraries(services: null, logger);
        libraries.MakeFactory(typeof(First));
        libraries.MakeFactory(typeof(Throwing));
        libraries.MakeFactory(typeof(Second));

        libraries.Dispose();

        CollectionAssert.AreEqual(new[] { "Second.Dispose", "Throwing.Dispose", "First.Dispose" }, Said);
        logger.Received(1).Log(LogLevel.Warning, Arg.Any<EventId>(), Arg.Any<object>(), Arg.Is<Exception?>(thrown => thrown is InvalidOperationException),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [TestMethod]
    public void TheFactories_AreNotThereOnceDisposedOf()
    {
        var libraries = Libraries(services: null);
        libraries.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => libraries.Factories);
    }

    [TestMethod]
    public void AFactoryTheHostsServicesGive_IsMadeAnew_AndTheServiceIsNotDisposedOf()
    {
        // the container owns what it gives: only the factory made for the library is this object's to dispose of.
        var registered = new First();
        using var services = new ServiceCollection().AddSingleton(registered).BuildServiceProvider();
        var libraries = Libraries(services);

        var made = libraries.MakeFactory(typeof(First));
        libraries.Dispose();

        Assert.AreNotSame(registered, made);
        CollectionAssert.AreEqual(new[] { "First.Dispose" }, Said);
    }
}
