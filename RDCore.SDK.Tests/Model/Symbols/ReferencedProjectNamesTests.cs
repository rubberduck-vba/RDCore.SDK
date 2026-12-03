using NSubstitute;
using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.Completion;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;

namespace RDCore.Tests.Model.Symbols;

/// <summary>
/// A project that another references gives it its public names (<strong>MS-VBAL §4.1</strong>, <strong>§5.6.10</strong>), which the scope tree keeps in that
/// project's own scope, beside the referencing project's and not above it. Completion offers each one that the resolver binds from where the name is written,
/// and none it does not: which of them a project sees is the resolver's to say.
/// </summary>
[TestClass]
public sealed class ReferencedProjectNamesTests
{
    private static readonly Uri ConsoleRoot = new("file://naval-console");
    private static readonly Uri LibraryRoot = new("file://naval-lib");
    private static readonly SourceRange R = SourceRange.Empty;

    private static VBProcedureMemberSymbol Sub(Uri root, Uri module, string name)
        => new(root, module, name, ScopeKind.Module, SymbolKindExt.Procedure, VBVoidType.TypeInfo, R, R, AccessModifier.Public);

    // NavalConsole's Program, which references NavalLib; NavalLib's Fleet, with PlaceShip, Sink and a Heading Enum, which are all public.
    private sealed record Workspace(ScopeTree Tree, Uri Origin, Symbol PlaceShip, Symbol Sink, Symbol Heading);

    private static Workspace Naval()
    {
        var program = new VBStandardModuleSymbol(ConsoleRoot, ConsoleRoot, "Program");
        var main = Sub(ConsoleRoot, program.Uri, "Main");
        var fleet = new VBStandardModuleSymbol(LibraryRoot, LibraryRoot, "Fleet");
        var placeShip = Sub(LibraryRoot, fleet.Uri, "PlaceShip");
        var sink = Sub(LibraryRoot, fleet.Uri, "Sink");
        var heading = new VBEnumMemberSymbol(LibraryRoot, fleet.Uri, "Heading", ScopeKind.Module, SymbolKindExt.Enum, VBUnknownType.TypeInfo, R, R,
            AccessModifier.Public);
        var tree = ScopeTreeBuilder.Build([program, main, fleet, placeShip, sink, heading], AccessModifierVisibility.Instance);
        foreach (var name in new[] { "PlaceShip", "Sink", "Heading" })
        {
            Assert.IsFalse(tree.ScopeFor(program.Uri).SelfAndAncestors().Any(scope => scope.DeclaredAs(name).Any()),
                $"the premise: {name} is in NavalLib's scope, which is no scope of NavalConsole's code; the test needs rewriting when it is");
        }

        return new Workspace(tree, program.Uri, placeShip, sink, heading);
    }

    // the resolver binds the names given to their symbols from the origin, and no other name.
    private static ISymbolResolver Binding(Uri origin, params Symbol[] seen)
    {
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveValue(Arg.Any<string>(), Arg.Any<ScopeKind>(), Arg.Any<Uri>()).Returns(SymbolResolutionResult.Unbound);
        resolver.ResolveType(Arg.Any<string>(), Arg.Any<ScopeKind>(), Arg.Any<Uri>()).Returns(SymbolResolutionResult.Unbound);
        foreach (var symbol in seen)
        {
            resolver.ResolveValue(symbol.Name, Arg.Any<ScopeKind>(), origin).Returns(SymbolResolutionResult.Resolved(symbol));
            resolver.ResolveType(symbol.Name, Arg.Any<ScopeKind>(), origin).Returns(SymbolResolutionResult.Resolved(symbol));
        }

        return resolver;
    }

    [TestMethod]
    public void ANameOfAReferencedProject_IsOffered_WhereTheResolverBindsIt_AndNoneItDoesNot()
    {
        var naval = Naval();

        var labels = CompletionCandidates.Names(naval.Tree, Binding(naval.Origin, naval.PlaceShip), naval.Origin)
            .Select(candidate => candidate.Label).ToArray();

        CollectionAssert.Contains(labels, "PlaceShip");
        CollectionAssert.DoesNotContain(labels, "Sink", "the resolver does not bind it from NavalConsole");
    }

    [TestMethod]
    public void ANameOfAReferencedProject_IsOfferedAsTheDeclarationTheResolverBindsItTo()
    {
        var naval = Naval();

        var offered = CompletionCandidates.Names(naval.Tree, Binding(naval.Origin, naval.PlaceShip), naval.Origin)
            .Single(candidate => candidate.Label == "PlaceShip");

        Assert.AreSame(naval.PlaceShip, offered.Symbol);
    }

    [TestMethod]
    public void ATypeOfAReferencedProject_IsOffered_WhereTheResolverBindsIt()
    {
        var naval = Naval();

        var labels = CompletionCandidates.Types(naval.Tree, Binding(naval.Origin, naval.Heading), naval.Origin, creatable: false)
            .Select(candidate => candidate.Label).ToArray();

        CollectionAssert.Contains(labels, "Heading");
        CollectionAssert.DoesNotContain(labels, "PlaceShip", "a procedure is no type");
    }
}
