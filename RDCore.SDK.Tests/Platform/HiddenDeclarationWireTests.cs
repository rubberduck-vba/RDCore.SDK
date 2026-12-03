using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Semantics;

namespace RDCore.Tests.Platform;

/// <summary>
/// What a declaration hides travels with the module's model, from the environment host to an analyzer: its name and what it is, which tells it apart from
/// the declaration that hides it when the two have the same name (<strong>MS-VBAL §5.6.10</strong>).
/// </summary>
[TestClass]
public sealed class HiddenDeclarationWireTests
{
    private static readonly Uri Module = new UriBuilder("file://rdcore-test") { Fragment = "StandardGameController" }.Uri;
    private static readonly Uri Property = new UriBuilder("file://rdcore-test") { Fragment = "StandardGameController.PlayerFactory" }.Uri;
    private static readonly Uri Class = new UriBuilder("file://rdcore-test") { Fragment = "PlayerFactory" }.Uri;

    private static HiddenDeclaration? RoundTrip(HiddenDeclaration? hides)
    {
        var declaration = new DeclarationFact(new SemanticId(Property), "PlayerFactory", DeclarationKind.Property, AccessModifier.Public, false,
            new SourceLocation(Module, SourceRange.Empty), null) { Hides = hides };
        var model = new ModuleSemanticModel(Module, [], []) { Declarations = [declaration] };
        return PlatformJson.Deserialize<SemanticsPayload>(PlatformJson.Serialize(new SemanticsPayload([ModuleSemanticsDto.From(model)]))).Modules.Single()
            .Declarations.Single().Hides;
    }

    [TestMethod]
    public void EveryKindOfWhatADeclarationHides_IsReadBackAsItWasWritten()
    {
        foreach (var kind in Enum.GetValues<DescribedSymbolKind>())
        {
            var read = RoundTrip(new HiddenDeclaration(Class, "PlayerFactory", kind));

            Assert.IsNotNull(read, kind.ToString());
            Assert.AreEqual(kind, read.Kind, kind.ToString());
            Assert.AreEqual("PlayerFactory", read.QualifiedName, kind.ToString());
            // Uri equality ignores the fragment, which is what names the symbol.
            Assert.AreEqual(Class.AbsoluteUri, read.Symbol.AbsoluteUri, kind.ToString());
        }
    }

    [TestMethod]
    public void ADeclarationThatHidesNothing_IsReadBackHidingNothing()
        => Assert.IsNull(RoundTrip(null));
}
