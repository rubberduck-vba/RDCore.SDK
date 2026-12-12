using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Semantics;

namespace RDCore.Tests.Platform;

/// <summary>
/// The <c>Declare</c>s of trusted libraries whose calls are made in the external host all the same travel with the module's model, with the reason, from
/// the environment host to an analyzer, as the platform writes the semantics.
/// </summary>
[TestClass]
public sealed class TrustedDeclareFactWireTests
{
    private static readonly Uri Module = new UriBuilder("file://rdcore-test") { Fragment = "Module1" }.Uri;

    private static Uri Declare(string name) => new UriBuilder("file://rdcore-test") { Fragment = $"Module1.{name}" }.Uri;

    private static ModuleSemanticsDto RoundTrip(ModuleSemanticModel model)
        => PlatformJson.Deserialize<SemanticsPayload>(PlatformJson.Serialize(new SemanticsPayload([ModuleSemanticsDto.From(model)]))).Modules.Single();

    [TestMethod]
    public void TheTrustedDeclaresAModuleKeepsExternal_AreReadBackAsTheyWereWritten()
    {
        TrustedDeclareFact[] written =
        [
            new(Declare("Tick"), "kernel32", TrustedDeclareHostReason.OtherBitness),
            new(Declare("Copy"), "kernel32", TrustedDeclareHostReason.GivesAnAddress, "VarPtr"),
            new(Declare("Open"), "user32", TrustedDeclareHostReason.UntrustedLibraryDeclared, "gdi32"),
        ];

        var read = RoundTrip(new ModuleSemanticModel(Module, [], []) { TrustedDeclaresKeptExternal = [.. written] });

        Assert.IsNotNull(read.TrustedDeclaresKeptExternal);
        CollectionAssert.AreEqual(written, read.TrustedDeclaresKeptExternal.Value.ToArray());
        // Uri equality ignores the fragment, which is what names the Declare.
        CollectionAssert.AreEqual(written.Select(fact => fact.Declare.AbsoluteUri).ToArray(),
            read.TrustedDeclaresKeptExternal.Value.Select(fact => fact.Declare.AbsoluteUri).ToArray());
    }

    [TestMethod]
    public void AModuleWithNoTrustedDeclareKeptExternal_HasNone()
        => Assert.IsNull(RoundTrip(new ModuleSemanticModel(Module, [], [])).TrustedDeclaresKeptExternal);
}
