using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Semantics;

namespace RDCore.Tests.Model.Symbols;

/// <summary>
/// The one rule symbols are addressed by: a module under the root of its project, by its name as the fragment; a member under its parent, its name appended
/// after a dot. What the language server and the environment host build by hand has to be what a symbol is.
/// </summary>
[TestClass]
public sealed class SymbolUriTests
{
    private static readonly Uri Root = new(Path.Combine(Path.GetTempPath(), "rdcore-symboluri-ws"));

    // file:///c%3A/Work, as a client may write it (LSP 3.17 §URI): the escaped colon of the drive is the folder c:\Work, as Root takes it.
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void TheFolderOfAFileRoot_ThatEscapesTheColonOfItsDrive_IsTheFolderOfTheDrive()
        => Assert.AreEqual(@"c:\Work", SymbolUri.FolderOf(new Uri("file:///c%3A/Work")));

    [TestMethod]
    public void TheFolderOfAFileRoot_IsItsPath_WhateverItEscapes()
    {
        var folder = Path.Combine(Path.GetTempPath(), "rdcore symboluri", "Modèle");

        Assert.AreEqual(folder, SymbolUri.FolderOf(new Uri(new Uri(folder).AbsoluteUri)));
    }

    [TestMethod]
    public void TheFolderOfARoot_IsTheFolderItWasMadeOf()
    {
        var folder = Path.Combine(Path.GetTempPath(), "rdcore-symboluri-ws");

        Assert.AreEqual(folder, SymbolUri.FolderOf(SymbolUri.Root(folder)));
    }

    [TestMethod]
    [DataRow("untitled:Untitled-1", UriKind.Absolute, DisplayName = "a root that is no file")]
    [DataRow("Work/Ledger", UriKind.Relative, DisplayName = "a relative root")]
    public void TheFolderOfARootThatHasNone_IsItsTextAsWritten(string text, UriKind kind)
        => Assert.AreEqual(text, SymbolUri.FolderOf(new Uri(text, kind)));

    [TestMethod]
    public void NoRoot_HasNoFolder()
        => Assert.ThrowsExactly<ArgumentNullException>(() => SymbolUri.FolderOf(null!));

    [TestMethod]
    public void AModule_IsTheRootOfItsProject_ByItsName()
    {
        var module = SymbolUri.Module(Root, "GameBoard");

        Assert.AreEqual("GameBoard", module.Fragment.TrimStart('#'));
        Assert.AreEqual(Root.GetLeftPart(UriPartial.Path), module.GetLeftPart(UriPartial.Path));
    }

    [TestMethod]
    public void AModule_IsWhatItsSymbolSaysItIs()
        => Assert.AreEqual(new VBStandardModuleSymbol(Root, Root, "GameBoard").Uri, SymbolUri.Module(Root, "GameBoard"));

    // the fragment of an address is escaped: Modèle is Mod%C3%A8le there.
    [TestMethod]
    [DataRow("GameBoard", DisplayName = "an ASCII name")]
    [DataRow("Modèle", DisplayName = "a name with an accented letter")]
    [DataRow("Feuille 1", DisplayName = "a name with a space")]
    public void TheNameOfAModule_IsTheNameItIsAddressedBy(string name)
        => Assert.AreEqual(name, SymbolUri.ModuleNameOf(SymbolUri.Module(Root, name)));

    [TestMethod]
    public void ThePathOfAMember_AndTheNameOfItsModule_AreAsTheyAreWritten()
    {
        var member = SymbolUri.Member(SymbolUri.Member(SymbolUri.Module(Root, "Modèle"), "Durée"), "Prénom");

        Assert.AreEqual("Modèle.Durée.Prénom", SymbolUri.PathOf(member));
        Assert.AreEqual("Modèle", SymbolUri.ModuleNameOf(member));
    }

    // a member's address, built under an address that escapes its module's name, is the one built under the name.
    [TestMethod]
    public void AMember_IsTheSameAddress_WhetherItsParentWasBuiltFromAnEscapedNameOrNot()
        => Assert.AreEqual(
            SymbolUri.Member(SymbolUri.Module(Root, "Modèle"), "Durée"),
            new UriBuilder(Root) { Fragment = "Mod%C3%A8le.Dur%C3%A9e" }.Uri);

    [TestMethod]
    public void TheRootOfAProject_HasNoPath_AndNoModule()
    {
        Assert.AreEqual(string.Empty, SymbolUri.PathOf(Root));
        Assert.AreEqual(string.Empty, SymbolUri.ModuleNameOf(Root));
    }

    // every symbol is addressed under an absolute root: a relative URI is a mistake of what made it, said as one, not an empty name.
    [TestMethod]
    public void ARelativeUri_AddressesNoSymbol_AndIsRefusedSaying()
    {
        var relative = new Uri("Module1#Modèle", UriKind.Relative);

        StringAssert.Contains(Assert.Throws<ArgumentException>(() => SymbolUri.ModuleNameOf(relative)).Message, "Module1#Modèle");
        Assert.Throws<ArgumentException>(() => SymbolUri.PathOf(relative));
    }

    [TestMethod]
    public void TheRootAsAPath_AndAsAUri_AddressTheSameModule()
        => Assert.AreEqual(SymbolUri.Module(Root, "GameBoard"), SymbolUri.Module(Root.LocalPath, "GameBoard"));

    [TestMethod]
    public void AMember_IsUnderItsParent_AfterADot()
    {
        var module = SymbolUri.Module(Root, "GameBoard");

        var member = SymbolUri.Member(module, "Reset");

        Assert.AreEqual("GameBoard.Reset", member.Fragment.TrimStart('#'));
        Assert.AreEqual("GameBoard.Reset.Count", SymbolUri.Member(member, "Count").Fragment.TrimStart('#'));
    }

    [TestMethod]
    public void TheSameModuleOfTwoProjects_IsTwoAddresses()
        => Assert.AreNotEqual(
            SymbolUri.Module(new Uri(Path.Combine(Path.GetTempPath(), "rdcore-symboluri-a")), "Module1"),
            SymbolUri.Module(new Uri(Path.Combine(Path.GetTempPath(), "rdcore-symboluri-b")), "Module1"));

    // LSP 3.17 §URI: a client may escape what need not be (file:///c%3A/...), and the folder is the same.
    [TestMethod]
    public void TheRootAsAUriThatEscapesItsPath_IsTheRootItsPathIs()
    {
        var root = new Uri(Path.Combine(Path.GetTempPath(), "rdcore-symboluri-(ws)"));
        var escaped = root.AbsoluteUri.Replace("(ws)", "%28ws%29", StringComparison.Ordinal);
        Assert.AreNotEqual(root.AbsoluteUri, new Uri(escaped).AbsoluteUri, "a Uri keeps what it is written with");

        Assert.AreEqual(SymbolUri.Module(root.LocalPath, "GameBoard").AbsoluteUri, SymbolUri.Module(escaped, "GameBoard").AbsoluteUri);
    }

    // a root travels between the components as the text it is written with: the text of a path (/tmp/...) is read back as a relative URI.
    [TestMethod]
    [DataRow(false, DisplayName = "given as a path")]
    [DataRow(true, DisplayName = "given as a file URI")]
    public void ARoot_IsWrittenAsTheFileUriItIs(bool asUri)
    {
        var root = SymbolUri.Root(asUri ? Root.AbsoluteUri : Root.LocalPath);

        Assert.AreEqual(Root.AbsoluteUri, root.OriginalString);
    }

    [TestMethod]
    public void ARootOfAnotherScheme_IsTheRootAsItIs()
        => Assert.AreEqual("untitled:Untitled-1#Module1", SymbolUri.Module("untitled:Untitled-1", "Module1").AbsoluteUri);

    [TestMethod]
    [DataRow("src", DisplayName = "a relative path")]
    [DataRow("../Work", DisplayName = "a path that climbs")]
    public void ARootThatIsNeitherAnAbsolutePathNorAnAbsoluteUri_IsRefusedSaying(string root)
        => StringAssert.Contains(Assert.Throws<ArgumentException>(() => SymbolUri.Module(root, "Module1")).Message, root);

    [TestMethod]
    public void AFileOfTheWorkspace_IsAddressedUnderTheWorkspace_WhereverItIs()
    {
        var elsewhere = new Uri(Path.Combine(Path.GetTempPath(), "rdcore-elsewhere", "Program1.rdc"));

        Assert.AreEqual(Root, SymbolUri.RootOf(elsewhere, Root.LocalPath));
    }

    [TestMethod]
    public void ADocumentThatIsNoFile_IsAProjectOfItsOwn()
        => Assert.AreEqual("untitled:Untitled-1", SymbolUri.RootOf(new Uri("untitled:Untitled-1"), Root.LocalPath).AbsoluteUri);

    [TestMethod]
    public void ADocumentOfAServerWithNoWorkspace_IsAProjectOfItsOwn()
    {
        var document = new Uri(Path.Combine(Path.GetTempPath(), "rdcore-alone", "Module1.bas"));

        Assert.AreEqual(document, SymbolUri.RootOf(document, workspaceRoot: string.Empty));
    }

    [TestMethod]
    public void TheRootOfASymbol_IsItsAddressWithoutTheFragment()
    {
        var module = SymbolUri.Module(Root, "GameBoard");

        Assert.AreEqual(Root.AbsoluteUri, SymbolUri.ProjectRootOf(module).AbsoluteUri);
        Assert.AreEqual(Root.AbsoluteUri, SymbolUri.ProjectRootOf(SymbolUri.Member(module, "Reset")).AbsoluteUri);
        Assert.AreSame(Root, SymbolUri.ProjectRootOf(Root));
    }

    [TestMethod]
    public void TwoModulesOfAProject_AreUnderTheSameRoot_AndTheSameModuleOfTwoProjectsIsNot()
    {
        var other = new Uri(Path.Combine(Path.GetTempPath(), "rdcore-symboluri-other"));

        Assert.IsTrue(SymbolUri.SameRoot(SymbolUri.Module(Root, "GameBoard"), SymbolUri.Module(Root, "Ship")));
        Assert.IsTrue(SymbolUri.SameRoot(SymbolUri.Module(Root, "GameBoard"), Root));
        Assert.IsFalse(SymbolUri.SameRoot(SymbolUri.Module(Root, "GameBoard"), SymbolUri.Module(other, "GameBoard")));
    }

    // a client may write the drive or a folder of one root in another case: the same folder on Windows, another folder elsewhere.
    [TestMethod]
    [DataRow("file:///C:/Work/App", "file:///c:/Work/App", DisplayName = "the drive")]
    [DataRow("file:///C:/Work/App", "file:///C:/work/app", DisplayName = "the folders")]
    public void ARootWrittenInAnotherCase_IsTheSameRoot_WhereThePlatformSaysItIs(string written, string otherwise)
    {
        var (left, right) = (SymbolUri.Module(new Uri(written), "GameBoard"), SymbolUri.Module(new Uri(otherwise), "Ship"));
        Assert.AreNotEqual(new Uri(written).AbsoluteUri, new Uri(otherwise).AbsoluteUri, "a Uri keeps the case it is written with");

        Assert.AreEqual(OperatingSystem.IsWindows(), SymbolUri.SameRoot(left, right));
        Assert.AreEqual(OperatingSystem.IsWindows(), SymbolUri.RootComparer.Equals(left, right));
    }

    [TestMethod]
    public void ARootOfAnotherScheme_IsTheSameRoot_AsItIsWritten()
    {
        Assert.IsTrue(SymbolUri.SameRoot(new Uri("untitled:Untitled-1#Module1"), new Uri("untitled:Untitled-1#Module2")));
        Assert.IsFalse(SymbolUri.SameRoot(new Uri("untitled:Untitled-1#Module1"), new Uri("untitled:untitled-1#Module1")));
    }

    [TestMethod]
    public void TheRootComparer_KeysTheModulesOfAProjectTogether()
    {
        var other = new Uri(Path.Combine(Path.GetTempPath(), "rdcore-symboluri-other"));
        var drive = new Uri("file:///C:/Work/App");

        var roots = new HashSet<Uri>(SymbolUri.RootComparer)
        {
            SymbolUri.Module(Root, "GameBoard"), SymbolUri.Module(Root, "Ship"), Root, SymbolUri.Module(other, "GameBoard"),
            SymbolUri.Module(drive, "GameBoard"), SymbolUri.Module(new Uri("file:///c:/Work/App"), "GameBoard"),
        };

        Assert.HasCount(OperatingSystem.IsWindows() ? 3 : 4, roots);
        Assert.IsTrue(roots.Contains(SymbolUri.Member(SymbolUri.Module(other, "Ship"), "Sink")));
    }

    [TestMethod]
    public void TheRootOfARelativeUri_IsRefusedSaying()
    {
        var relative = new Uri("Module1#Modèle", UriKind.Relative);

        StringAssert.Contains(Assert.Throws<ArgumentException>(() => SymbolUri.ProjectRootOf(relative)).Message, "Module1#Modèle");
        Assert.Throws<ArgumentException>(() => SymbolUri.SameRoot(relative, Root));
    }

    private static IEnumerable<object[]> AddressesAndTheirAccessors()
    {
        var module = SymbolUri.Module(Root, "Box");
        var range = new SourceRange(1, 0, 1, 1);
        var let = new VBPropertyLetMemberSymbol(Root, module, "Item", ScopeKind.Instance, SymbolKindExt.Property, VBVoidType.TypeInfo, range, range,
            AccessModifier.Public);
        var set = new VBPropertySetMemberSymbol(Root, module, "Item", ScopeKind.Instance, SymbolKindExt.Property, VBVoidType.TypeInfo, range, range,
            AccessModifier.Public);
        var get = new VBPropertyGetMemberSymbol(Root, module, ScopeKind.Instance, "Item", range, range, AccessModifier.Public);
        var enumeration = new VBEnumMemberSymbol(Root, module, "Let", ScopeKind.Module, SymbolKindExt.Enum, VBUnknownType.TypeInfo, range, range,
            AccessModifier.Public);

        yield return ["a Property Let", let.Uri, PropertyAccessors.Let];
        yield return ["a Property Set", set.Uri, PropertyAccessors.Set];
        yield return ["a Property Let of a foreign name with brackets", SymbolUri.Member(module, "a[b]c]Let"), PropertyAccessors.Let];
        yield return ["a Property Get, its bare name", get.Uri, PropertyAccessors.None];
        yield return ["a member named Let", SymbolUri.Member(module, "Let"), PropertyAccessors.None];
        yield return ["a member named Set", SymbolUri.Member(module, "Set"), PropertyAccessors.None];
        yield return ["a foreign name with brackets", SymbolUri.Member(module, "x[y]Let"), PropertyAccessors.None];
        yield return ["an Enum named Let", enumeration.Uri, PropertyAccessors.None];
        yield return ["a parameter of a Property Let", SymbolUri.Member(let.Uri, "value"), PropertyAccessors.None];
        yield return ["a parameter of a Property Set", SymbolUri.Member(set.Uri, "value"), PropertyAccessors.None];
        yield return ["a suffix in another letter case", SymbolUri.Member(module, "Item]let"), PropertyAccessors.None];
        yield return ["the default instance of a class", SymbolUri.DefaultInstance(module), PropertyAccessors.None];
        yield return ["a module", module, PropertyAccessors.None];
        yield return ["the root of a project", Root, PropertyAccessors.None];
    }

    [TestMethod]
    [DynamicData(nameof(AddressesAndTheirAccessors))]
    public void TheAccessorOfAnAddress_IsALetOrASet_OrNoneThatItTells(string what, Uri address, PropertyAccessors accessor)
        => Assert.AreEqual(accessor, SymbolUri.AccessorOf(address), what);

    // MS-VBAL §3.3.5.3: a foreign name may have brackets of its own, and a dot in them separates no names.
    [TestMethod]
    public void ANameWithADotInItsOwnBrackets_IsReadWhole()
    {
        var module = SymbolUri.Module(Root, "Module1");
        var member = SymbolUri.Member(module, "a[.]b");
        var child = SymbolUri.Member(member, "value");

        Assert.AreEqual("a[.]b", SymbolUri.NameOf(member));
        Assert.AreEqual("value", SymbolUri.NameOf(child));
        Assert.AreEqual("Module1.a[.]b.value", SymbolUri.QualifiedNameOf(child));
        Assert.AreEqual(PropertyAccessors.Let, SymbolUri.AccessorOf(SymbolUri.Member(module, "a[.]b]Let")));
    }

    [TestMethod]
    [DataRow("Item]Let", "Module1.Item.value", DisplayName = "a Property Let")]
    [DataRow("a[.]b]Let", "Module1.a[.]b.value", DisplayName = "a Property Let named with a dot in brackets")]
    public void AMemberUnderASuffix_IsReadAfterTheDot(string accessor, string qualifiedName)
    {
        var value = SymbolUri.Member(SymbolUri.Member(SymbolUri.Module(Root, "Module1"), accessor), "value");

        Assert.AreEqual("value", SymbolUri.NameOf(value));
        Assert.AreEqual(qualifiedName, SymbolUri.QualifiedNameOf(value));
    }

    [TestMethod]
    public void TheDefaultInstanceOfAReferencedProjectsClass_IsAMemberOfItsModule_NamedAfterTheClass()
    {
        var classModule = SymbolUri.Module(Root, "Board");

        var instance = SymbolUri.DefaultInstance(classModule);

        Assert.AreEqual("Board.Board]Instance", SymbolUri.PathOf(instance));
        Assert.AreEqual("Board", SymbolUri.NameOf(instance));
        Assert.AreEqual("Board", SymbolUri.ModuleNameOf(instance));
        Assert.AreNotEqual(SymbolUri.Member(classModule, "Board").AbsoluteUri, instance.AbsoluteUri);
    }
}
