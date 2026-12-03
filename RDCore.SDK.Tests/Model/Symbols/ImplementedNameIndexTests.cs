using NSubstitute;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;

namespace RDCore.Tests.Model.Symbols;

/// <summary>
/// <strong>MS-VBAL §5.2.4.2</strong>: which <c>Implements</c> directive names a class, and so where its location is reported.
/// </summary>
[TestClass]
public sealed class ImplementedNameIndexTests
{
    private static readonly Uri WorkspaceRoot = new("file:///c:/ws-implemented-names/");
    private static readonly Uri LibraryRoot = new("file:///c:/lib-implemented-names/");

    private static readonly string[] Written = ["IFoo", "Lib.IFoo"];

    [TestMethod]
    public void AClassOfTheWorkspaceAndOneOfALibraryWithOneName_EachAreNamedByTheirOwnDirective()
    {
        var workspaceClass = new VBClassModuleSymbol(WorkspaceRoot, WorkspaceRoot, "IFoo");
        var libraryClass = (VBClassModuleSymbol)new VBClassModuleSymbol(LibraryRoot, LibraryRoot, "IFoo").With(SymbolProperties.Library, "Lib");

        Assert.AreEqual(0, workspaceClass.IndexOfImplementedName(Written, resolver: null));
        Assert.AreEqual(1, libraryClass.IndexOfImplementedName(Written, resolver: null));
    }

    private static ISymbolResolver ResolverOfProjects()
    {
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveQualifier("MyProject", ScopeKind.Global, Arg.Any<Uri>())
            .Returns(SymbolResolutionResult.Resolved(new VBProjectSymbol(WorkspaceRoot, "MyProject")));
        resolver.ResolveQualifier("Lib", ScopeKind.Global, Arg.Any<Uri>())
            .Returns(SymbolResolutionResult.Resolved(new VBProjectSymbol(LibraryRoot, "Lib").With(SymbolProperties.Library, "Lib")));
        return resolver;
    }

    [TestMethod]
    public void AClassOfTheWorkspace_IsNamedByItsOwnProjectsName()
    {
        var workspaceClass = new VBClassModuleSymbol(WorkspaceRoot, WorkspaceRoot, "IFoo");

        Assert.AreEqual(0, workspaceClass.IndexOfImplementedName(["MyProject.IFoo"], ResolverOfProjects()));
    }

    [TestMethod]
    public void AClassOfTheWorkspace_IsNotNamedByTheNameOfALibrary()
    {
        var workspaceClass = new VBClassModuleSymbol(WorkspaceRoot, WorkspaceRoot, "IFoo");

        Assert.AreEqual(-1, workspaceClass.IndexOfImplementedName(["Lib.IFoo"], ResolverOfProjects()));
    }

    [TestMethod]
    public void AClassOfALibrary_IsNotNamedByTheNameOfTheEnclosingProject()
    {
        var libraryClass = (VBClassModuleSymbol)new VBClassModuleSymbol(LibraryRoot, LibraryRoot, "IFoo").With(SymbolProperties.Library, "Lib");

        Assert.AreEqual(-1, libraryClass.IndexOfImplementedName(["MyProject.IFoo"], ResolverOfProjects()));
    }

    [TestMethod]
    public void AClassNoDirectiveNames_IsNotFound()
    {
        var other = new VBClassModuleSymbol(WorkspaceRoot, WorkspaceRoot, "IBar");

        Assert.AreEqual(-1, other.IndexOfImplementedName(Written, resolver: null));
    }
}
