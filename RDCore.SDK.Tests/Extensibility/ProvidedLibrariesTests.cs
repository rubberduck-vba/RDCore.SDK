using System.Reflection;
using System.Reflection.Emit;
using RDCore.SDK.Extensibility;
using RDCore.SDK.Extensibility.Libraries;
using RDCore.SDK.Platform;
using RDCore.SDK.Runtime.Abstract.Execution;

namespace RDCore.Tests.Extensibility;

/// <summary>
/// What <c>rdc describe-ext</c> writes of an extension's assembly in its manifest: the libraries it provides
/// (<see cref="ProvidesLibraryAttribute{TFactory}"/>, <see cref="ExtensionInfo.Libraries"/>), and the services of the platform it uses
/// (<see cref="UsesPlatformServiceAttribute{TService}"/>, <see cref="ExtensionInfo.PlatformServices"/>).
/// </summary>
[TestClass]
public sealed class ProvidedLibrariesTests
{
    /// <summary>
    /// A factory of the tests' own, whose provider no test makes.
    /// </summary>
    public sealed class LibraryFactory : IExtensionLibraryFactory
    {
        /// <inheritdoc/>
        public IExternalCallProvider Create(IRuntimeSession session, IExtensionRuntime runtime) => throw new NotSupportedException();
    }

    // an assembly of its own for each test, which says what the test gives it.
    private static Assembly AssemblyWith(params CustomAttributeBuilder[] attributes)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName($"Extension{Guid.NewGuid():N}"), AssemblyBuilderAccess.Run);
        foreach (var attribute in attributes)
        {
            assembly.SetCustomAttribute(attribute);
        }

        return assembly;
    }

    private static CustomAttributeBuilder Provides(string name, string? description = null)
    {
        var type = typeof(ProvidesLibraryAttribute<LibraryFactory>);
        var constructor = type.GetConstructor([typeof(string)])!;
        var property = type.GetProperty(nameof(ProvidesLibraryAttribute<LibraryFactory>.Description))!;
        return description is null
            ? new CustomAttributeBuilder(constructor, [name])
            : new CustomAttributeBuilder(constructor, [name], [property], [description]);
    }

    private static CustomAttributeBuilder Uses<TService>() where TService : PlatformService
        => new(typeof(UsesPlatformServiceAttribute<TService>).GetConstructor(Type.EmptyTypes)!, []);

    [TestMethod]
    public void ALibraryAnAssemblyProvides_IsListedWithItsDescriptionItsFactoryAndTheSdkOfItsFactory()
    {
        var libraries = ProvidedLibraries.Reflect(AssemblyWith(Provides("RDTest"), Provides("Other", description: "Data/Other.json")));

        // the factory's assembly is this one, which references the SDK under test.
        var factory = typeof(LibraryFactory);
        var sdk = PlatformVersionJsonConverter.Of(typeof(ExtensionInfo).Assembly.GetName().Version!);
        CollectionAssert.AreEqual(
            new[]
            {
                new ExtensionLibrary("RDTest", "Symbols/RDTest.json", factory.Assembly.GetName().Name + ".dll", factory.FullName!) { SdkVersion = sdk },
                new ExtensionLibrary("Other", "Data/Other.json", factory.Assembly.GetName().Name + ".dll", factory.FullName!) { SdkVersion = sdk },
            },
            libraries.ToArray());
    }

    [TestMethod]
    public void AnAssemblyThatProvidesNoLibrary_ListsNone()
        => Assert.IsEmpty(ProvidedLibraries.Reflect(AssemblyWith(Uses<RunProcedures>())));

    [TestMethod]
    public void TwoLibrariesOfOneName_AreRefused_WhateverTheirCase()
        => Assert.ThrowsExactly<InvalidOperationException>(() => ProvidedLibraries.Reflect(AssemblyWith(Provides("RDTest"), Provides("rdtest"))));

    [TestMethod]
    public void TheServicesAnAssemblyUses_AreListedOnceEach_ByTheirNames()
        => CollectionAssert.AreEquivalent(
            new[] { PlatformService.NameOf<RunProcedures>(), PlatformService.NameOf<StaticSemantics>() },
            UsedPlatformServices.Reflect(AssemblyWith(Uses<RunProcedures>(), Uses<StaticSemantics>(), Uses<RunProcedures>())).ToArray());

    [TestMethod]
    public void AnAssemblyThatUsesNoService_ListsNone()
        => Assert.IsEmpty(UsedPlatformServices.Reflect(AssemblyWith(Provides("RDTest"))));
}
