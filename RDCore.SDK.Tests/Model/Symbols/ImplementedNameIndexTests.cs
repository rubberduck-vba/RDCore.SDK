using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;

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

        Assert.AreEqual(0, workspaceClass.IndexOfImplementedName(Written));
        Assert.AreEqual(1, libraryClass.IndexOfImplementedName(Written));
    }

    [TestMethod]
    public void AClassNoDirectiveNames_IsNotFound()
    {
        var other = new VBClassModuleSymbol(WorkspaceRoot, WorkspaceRoot, "IBar");

        Assert.AreEqual(-1, other.IndexOfImplementedName(Written));
    }
}
