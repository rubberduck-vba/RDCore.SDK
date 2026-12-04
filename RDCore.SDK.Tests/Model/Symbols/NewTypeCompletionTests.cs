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
/// The classes <c>New</c> is offered (<strong>MS-VBAL §5.2.3.1.4</strong>): the instancing mode of a class matters "unless that type is defined in the same
/// project", so a class of the project of the code is offered whatever its <c>VB_Creatable</c> says - VBA writes none, and creates its own classes - and a
/// class of another project only when it is creatable.
/// </summary>
[TestClass]
public sealed class NewTypeCompletionTests
{
    private static readonly Uri OwnRoot = new("file://own-project");
    private static readonly Uri OtherRoot = new("file://other-project");
    private static readonly SourceRange R = SourceRange.Empty;

    private static VBClassModuleSymbol Class(Uri root, string name, bool creatable, bool ofAnotherSourceProject)
    {
        var symbol = (VBClassModuleSymbol)new VBClassModuleSymbol(root, root, name).With(SymbolProperties.Creatable, creatable);
        return ofAnotherSourceProject
            ? (VBClassModuleSymbol)symbol.With(SymbolProperties.Library, "OtherProject").With(SymbolProperties.OfSourceProject, true)
            : symbol;
    }

    // the code is a procedure of OwnProject's Program; the classes are the ones given, and the resolver binds each of them from there.
    private static (ScopeTree Tree, ISymbolResolver Resolver, Uri Origin, VBProjectSymbol Other) Workspace(params VBClassModuleSymbol[] classes)
    {
        var program = new VBStandardModuleSymbol(OwnRoot, OwnRoot, "Program");
        var main = new VBProcedureMemberSymbol(OwnRoot, program.Uri, "Main", ScopeKind.Module, SymbolKindExt.Procedure, VBVoidType.TypeInfo, R, R,
            AccessModifier.Public);
        var other = new VBStandardModuleSymbol(OtherRoot, OtherRoot, "Other");
        var tree = ScopeTreeBuilder.Build([program, main, other, .. classes], AccessModifierVisibility.Instance);
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveType(Arg.Any<string>(), Arg.Any<ScopeKind>(), Arg.Any<Uri>()).Returns(SymbolResolutionResult.Unbound);
        foreach (var symbol in classes)
        {
            resolver.ResolveType(symbol.Name, Arg.Any<ScopeKind>(), program.Uri).Returns(SymbolResolutionResult.Resolved(symbol));
        }

        return (tree, resolver, program.Uri, (VBProjectSymbol)new VBProjectSymbol(OtherRoot, "OtherProject").With(SymbolProperties.Library, "OtherProject"));
    }

    private static string[] AfterNew(params VBClassModuleSymbol[] classes)
    {
        var (tree, resolver, origin, _) = Workspace(classes);
        return [.. CompletionCandidates.Types(tree, resolver, origin, creatable: true).Select(candidate => candidate.Label)];
    }

    [TestMethod]
    public void AClassOfTheOwnProject_WithNoCreatableLine_IsOfferedAfterNew()
        => CollectionAssert.Contains(AfterNew(Class(OwnRoot, "Widget", creatable: false, ofAnotherSourceProject: false)), "Widget");

    [TestMethod]
    public void AClassOfAnotherProject_WithNoCreatableLine_IsNotOfferedAfterNew()
        => CollectionAssert.DoesNotContain(AfterNew(Class(OtherRoot, "Gadget", creatable: false, ofAnotherSourceProject: true)), "Gadget");

    [TestMethod]
    public void AClassOfAnotherProject_ThatIsCreatable_IsOfferedAfterNew()
        => CollectionAssert.Contains(AfterNew(Class(OtherRoot, "Gadget", creatable: true, ofAnotherSourceProject: true)), "Gadget");

    [TestMethod]
    public void TheClassesOfTheOwnProject_AreOfferedAfterNewAndItsQualifier()
    {
        var own = Class(OwnRoot, "Widget", creatable: false, ofAnotherSourceProject: false);
        var gadget = Class(OtherRoot, "Gadget", creatable: false, ofAnotherSourceProject: true);
        var (tree, _, origin, other) = Workspace(own, gadget);
        var ownProject = new VBProjectSymbol(OwnRoot, "OwnProject");

        CollectionAssert.Contains(CompletionCandidates.TypesOf(tree, ownProject, origin, creatable: true).Select(c => c.Label).ToArray(), "Widget");
        CollectionAssert.DoesNotContain(CompletionCandidates.TypesOf(tree, other, origin, creatable: true).Select(c => c.Label).ToArray(), "Gadget");
    }

    [TestMethod]
    public void AClass_IsDefinedInTheProjectOfItsRoot_AndNotInAnother_AndAClassOfALibraryIsInNone()
    {
        var own = Class(OwnRoot, "Widget", creatable: false, ofAnotherSourceProject: false);
        var library = (VBClassModuleSymbol)new VBClassModuleSymbol(OwnRoot, OwnRoot, "Range").With(SymbolProperties.Library, "Excel");

        Assert.IsTrue(SymbolProperties.IsDefinedInProject(own, OwnRoot));
        Assert.IsFalse(SymbolProperties.IsDefinedInProject(own, OtherRoot));
        Assert.IsFalse(SymbolProperties.IsDefinedInProject(library, OwnRoot), "a library's class is of no project of source, whatever root it is given");
    }
}
