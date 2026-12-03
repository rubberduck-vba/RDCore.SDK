using NSubstitute;
using RDCore.SDK.Model;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;

namespace RDCore.Tests.Model.Symbols;

/// <summary>
/// <see cref="CurrentTypes.Of(ISymbolResolver?, VBClassType)"/>: a class of the workspace, the enclosing project's or a referenced source project's, is the
/// class as the composition has it when it is asked, found again by its library and its name; a class of a library project is the one the declaration holds.
/// </summary>
[TestClass]
public sealed class CurrentTypesTests
{
    private static readonly Uri Root = new("file://rdcore-test");
    private static readonly Uri LibraryRoot = new("file://rdcore-test-library");

    // a class of a project referenced by the name "Lib": as a declaration bound it, before the class was composed, and as the composition has it.
    private static (VBClassModuleSymbol Declared, VBClassModuleSymbol Composed) ClassOfLib(bool ofSourceProject)
    {
        var declared = (VBClassModuleSymbol)new VBClassModuleSymbol(LibraryRoot, LibraryRoot, "Bag")
            .With(SymbolProperties.Library, "Lib")
            .With(SymbolProperties.OfSourceProject, ofSourceProject);
        return (declared, declared with { });
    }

    private static ISymbolResolver ResolverOf(VBClassModuleSymbol composed)
    {
        var project = (VBProjectSymbol)new VBProjectSymbol(Root, "Lib").With(SymbolProperties.Library, "Lib");
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveQualifier("Lib", ScopeKind.Global, StaticSymbol.GlobalUri).Returns(SymbolResolutionResult.Resolved(project));
        resolver.ResolveProjectType(project, "Bag", StaticSymbol.GlobalUri).Returns(SymbolResolutionResult.Resolved(composed));
        return resolver;
    }

    [TestMethod]
    public void AClassOfAReferencedSourceProject_IsTheClassTheCompositionHasNow()
    {
        var (declared, composed) = ClassOfLib(ofSourceProject: true);

        var current = CurrentTypes.Of(ResolverOf(composed), VBClassType.Of(declared));

        Assert.AreSame(composed, current.Symbol);
    }

    [TestMethod]
    public void AClassOfALibraryProject_IsTheClassTheDeclarationHolds()
    {
        var (declared, composed) = ClassOfLib(ofSourceProject: false);
        var resolver = ResolverOf(composed);

        var current = CurrentTypes.Of(resolver, VBClassType.Of(declared));

        Assert.AreSame(declared, current.Symbol);
        resolver.DidNotReceiveWithAnyArgs().ResolveQualifier(default!, default, default!);
    }
}
