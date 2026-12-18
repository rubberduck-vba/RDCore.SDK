using System.IO.Abstractions;
using System.Runtime.Loader;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using RDCore.SDK.Extensibility;
using RDCore.SDK.Extensibility.Libraries;
using RDCore.SDK.Platform;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Libraries;
using RDCore.SDK.Server.Configuration;

namespace RDCore.Tests.Extensibility;

/// <summary>
/// The libraries the platform's extensions provide (<see cref="ExtensionLibraries"/>): which are offered, their descriptions, and the factories of their
/// providers, loaded from the extension's folder.
/// </summary>
[TestClass]
public sealed class ExtensionLibrariesTests
{
    /// <summary>
    /// The factory a test extension's library names: a copy of this assembly, in the extension's folder, holds it.
    /// </summary>
    public sealed class LibraryFactory : IExtensionLibraryFactory
    {
        /// <inheritdoc/>
        public IExternalCallProvider Create(IRuntimeSession session, IExtensionRuntime runtime) => throw new NotSupportedException();
    }

    /// <summary>
    /// A factory whose constructor asks the host for its configuration, and that has something to dispose of.
    /// </summary>
    public sealed class ConfiguredLibraryFactory(Microsoft.Extensions.Configuration.IConfiguration configuration) : IExtensionLibraryFactory, IDisposable
    {
        /// <summary>
        /// The configuration the host gave.
        /// </summary>
        public Microsoft.Extensions.Configuration.IConfiguration Configuration { get; } = configuration;

        /// <summary>
        /// Whether it was disposed of.
        /// </summary>
        public bool IsDisposed { get; private set; }

        /// <inheritdoc/>
        public IExternalCallProvider Create(IRuntimeSession session, IExtensionRuntime runtime) => throw new NotSupportedException();

        /// <inheritdoc/>
        public void Dispose() => IsDisposed = true;
    }

    private const string ProviderAssembly = "Ext.Runtime.dll";

    private string _root = string.Empty;

    [TestInitialize]
    public void CreatePlatformRoot() => _root = Directory.CreateTempSubdirectory("rdcore-extlib-").FullName;

    [TestCleanup]
    public void DeletePlatformRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // the copied assembly stays loaded, and open on Windows, for the rest of the run.
        }
    }

    private static PlatformVersion Sdk => ExtensionManifestValidationService.SdkVersion;

    // an extension's folder under the platform's, with the description of each library it names, and a copy of this assembly as its provider's.
    private ExtensionInfo Extension(string title, params ExtensionLibrary[] libraries)
    {
        var folder = Path.Combine(_root, new ExtensionsOptions().Path, title);
        Directory.CreateDirectory(Path.Combine(folder, ProvidedLibraries.DescriptionsFolder));
        File.Copy(typeof(LibraryFactory).Assembly.Location, Path.Combine(folder, ProviderAssembly), overwrite: true);
        foreach (var library in libraries.Where(library => !library.Description.StartsWith("..", StringComparison.Ordinal)))
        {
            File.WriteAllText(
                Path.Combine(folder, library.Description),
                $$"""{ "formatVersion": {{LibraryJson.CurrentFormatVersion}}, "name": "{{library.Name}}" }""");
        }

        return new ExtensionInfo
        {
            Name = title + ".exe",
            Title = title,
            Version = new Version(1, 0, 0),
            Publisher = string.Empty,
            PublisherWebUrl = string.Empty,
            Description = string.Empty,
            FileHash = string.Empty,
            Capabilities = [],
            SdkVersion = Sdk,
            Libraries = libraries,
        };
    }

    private static ExtensionLibrary Library(string name, string? factory = null)
        => new(name, $"{ProvidedLibraries.DescriptionsFolder}/{name}.json", ProviderAssembly, factory ?? typeof(LibraryFactory).FullName!);

    private ExtensionLibraries Libraries(params ExtensionInfo[] extensions) => Libraries(null, extensions);

    private ExtensionLibraries Libraries(IServiceProvider? services, params ExtensionInfo[] extensions)
    {
        var provider = Substitute.For<IExtensionsProvider>();
        provider.Discover().Returns(extensions);
        var environment = Substitute.For<IPlatformEnvironment>();
        environment.Resolve(Arg.Any<string>()).Returns(call => Path.Combine(_root, call.Arg<string>()));
        return new ExtensionLibraries(
            provider, Options.Create(new SdkAppOptions()), environment, new FileSystem(), NullLogger<ExtensionLibraries>.Instance, services);
    }

    // through the extension's own load context: the factory's constructor asks for a type of the platform's, which the host's services give.
    [TestMethod]
    [TestCategory("Slow")]
    public void Slow_AFactoryInItsExtensionsLoadContext_IsGivenTheHostsServices_AndDisposedOfWithTheLibraries()
    {
        var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        using var services = new ServiceCollection()
            .AddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(configuration).BuildServiceProvider();
        var libraries = Libraries(services, Extension("Ext", Library("RDTest", typeof(ConfiguredLibraryFactory).FullName)));

        var factory = Assert.ContainsSingle(libraries.Factories).Factory;
        Assert.AreNotSame(AssemblyLoadContext.Default, AssemblyLoadContext.GetLoadContext(factory.GetType().Assembly), "the premise: the extension's copy");
        Assert.AreSame(configuration, factory.GetType().GetProperty(nameof(ConfiguredLibraryFactory.Configuration))!.GetValue(factory));
        libraries.Dispose();

        Assert.IsTrue((bool)factory.GetType().GetProperty(nameof(ConfiguredLibraryFactory.IsDisposed))!.GetValue(factory)!);
    }

    [TestMethod]
    public void ALibraryOfAnExtension_IsDescribed_AsItsDescriptionFileSays()
    {
        var libraries = Libraries(Extension("Ext", Library("RDTest")));

        Assert.IsTrue(libraries.TryGet("rdtest", out var description));
        Assert.AreEqual("RDTest", description.Name);
        CollectionAssert.AreEqual(new[] { "RDTest" }, libraries.Names.ToArray());
    }

    [TestMethod]
    public void ALibraryBuiltAgainstAnIncompatibleSdk_IsNotOffered_NorItsProvider()
    {
        var newer = PlatformVersion.Parse($"{Sdk.Core.Major + 1}.0.0");
        Assert.IsFalse(newer.IsCompatibleWith(Sdk));
        var libraries = Libraries(Extension("Ext", Library("RDTest") with { SdkVersion = newer }));

        Assert.IsFalse(libraries.TryGet("RDTest", out _));
        Assert.IsEmpty(libraries.Factories);
    }

    [TestMethod]
    public void ALibraryThatSaysNoSdk_IsJudgedByItsExtensionsSdk()
    {
        var newer = PlatformVersion.Parse($"{Sdk.Core.Major + 1}.0.0");
        var libraries = Libraries(Extension("Ext", Library("RDTest")) with { SdkVersion = newer });

        Assert.IsFalse(libraries.TryGet("RDTest", out _));
    }

    [TestMethod]
    public void ALibraryWhoseDescriptionIsOutsideItsExtensionsFolder_IsNotOffered()
    {
        var outside = Library("RDTest") with { Description = "../Other/Symbols/RDTest.json" };
        Extension("Other", Library("RDTest"));

        Assert.IsFalse(Libraries(Extension("Ext", outside)).TryGet("RDTest", out _));
    }

    [TestMethod]
    public void TwoExtensionsThatProvideALibraryOfOneName_OfferTheFirstExtensionsOnly()
    {
        var libraries = Libraries(Extension("First", Library("RDTest")), Extension("Second", Library("rdtest")));

        Assert.AreEqual("First", Assert.ContainsSingle(libraries.Factories).Extension);
        Assert.ContainsSingle(libraries.Names);
    }

    [TestMethod]
    public void AProvidersFactory_IsMadeInALoadContextOfItsExtension_WithThePlatformsSdk()
    {
        var loaded = Assert.ContainsSingle(Libraries(Extension("Ext", Library("RDTest"))).Factories);

        // the factory's type is the copy's, and the interface it implements is this process's RDCore.SDK.
        var context = AssemblyLoadContext.GetLoadContext(loaded.Factory.GetType().Assembly);
        Assert.AreNotSame(AssemblyLoadContext.Default, context);
        Assert.AreSame(typeof(IExtensionLibraryFactory).Assembly, loaded.Factory.GetType().GetInterface(nameof(IExtensionLibraryFactory))!.Assembly);
        Assert.AreEqual("RDTest", loaded.Library.Name);
    }

    [TestMethod]
    public void ALibraryWhoseFactoryCannotBeMade_IsStillDescribed_WithNoProvider()
    {
        var libraries = Libraries(Extension("Ext", Library("RDTest", factory: "Ext.Runtime.NoSuchFactory")));

        Assert.IsEmpty(libraries.Factories);
        Assert.IsTrue(libraries.TryGet("RDTest", out _));
    }
}
