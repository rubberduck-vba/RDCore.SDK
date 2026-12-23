using NSubstitute;
using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.Completion;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Workspace.Forms;

namespace RDCore.Tests.Model.Symbols;

/// <summary>
/// In the code of a class module built on a library's class (a Visual Basic 6.0 UserControl's, on <c>VB.UserControl</c>), the base class's members are names,
/// after the module's own; its events are not, and a class module with no base class has none of them.
/// </summary>
[TestClass]
public sealed class BaseClassNamesTests
{
    private static readonly Uri Root = new("file://rdcore-test");
    private static readonly SourceRange R = SourceRange.Empty;

    private static VBModuleFieldVariableMemberSymbol Field(Uri moduleUri, string name, AccessModifier access)
        => new(Root, moduleUri, name, ScopeKind.Module, VBLongType.TypeInfo, R, R, access);

    private static ScopeTree Workspace(out VBClassModuleSymbol userControl1, out VBClassModuleSymbol class1)
    {
        var declared = new VBClassModuleSymbol(Root, Root, "UserControl");
        var backColor = Field(declared.Uri, "BackColor", AccessModifier.Public);
        var resize = new VBEventMemberSymbol(Root, declared.Uri, "Resize", ScopeKind.Module, R, R, AccessModifier.Public);
        var library = (VBClassModuleSymbol)(declared with { DefaultInterfaceMembers = [backColor, resize] }).With(SymbolProperties.Library, "VB");

        userControl1 = new VBClassModuleSymbol(Root, Root, "UserControl1") { BaseClass = new FormControlClass("VB", "UserControl") };
        class1 = new VBClassModuleSymbol(Root, Root, "Class1");
        var caption = Field(userControl1.Uri, "Caption", AccessModifier.Private);
        return ScopeTreeBuilder.Build([library, backColor, resize, userControl1, caption, class1], AccessModifierVisibility.Instance);
    }

    private static string[] Labels(ScopeTree tree, Uri origin)
        => [.. CompletionCandidates.Names(tree, Substitute.For<ISymbolResolver>(), origin).Select(candidate => candidate.Label)];

    [TestMethod]
    public void TheMembersOfTheBaseClass_AreNamesOfTheModule_AfterItsOwn()
    {
        var tree = Workspace(out var userControl1, out _);

        var labels = Labels(tree, userControl1.Uri);

        CollectionAssert.Contains(labels, "BackColor");
        Assert.IsLessThan(Array.IndexOf(labels, "BackColor"), Array.IndexOf(labels, "Caption"));
    }

    // Form1 has Left and ScrollTop, a member RD-VBA adds, as its own; the module Shared has a public variable of each name.
    [TestMethod]
    [DataRow("Left", false, DisplayName = "the form's own member")]
    [DataRow("ScrollTop", true, DisplayName = "a member RD-VBA adds")]
    public void ANameTheFormAndTheProjectHave_IsOfferedOnce_AsTheOneItBindsTo(string name, bool isTheProjects)
    {
        var form = new VBClassModuleSymbol(Root, Root, "Form1");
        var shared = new VBStandardModuleSymbol(Root, Root, "Shared");
        var tree = ScopeTreeBuilder.Build(
        [
            form, Field(form.Uri, "Left", AccessModifier.Public),
            Field(form.Uri, "ScrollTop", AccessModifier.Public).With(SymbolProperties.LibraryAddition, true),
            Field(form.Uri, "ScrollLeft", AccessModifier.Public).With(SymbolProperties.LibraryAddition, true),
            shared, Field(shared.Uri, "Left", AccessModifier.Public), Field(shared.Uri, "ScrollTop", AccessModifier.Public),
        ], AccessModifierVisibility.Instance);

        var names = CompletionCandidates.Names(tree, Substitute.For<ISymbolResolver>(), form.Uri);

        var offered = Assert.ContainsSingle(names.Where(candidate => candidate.Label == name));
        Assert.AreEqual(isTheProjects ? shared.Uri : form.Uri, offered.Symbol!.ParentUri);
        Assert.IsTrue(names.Any(candidate => candidate.Label == "ScrollLeft"), "an addition whose name nothing else has");
    }

    [TestMethod]
    public void AnEventOfTheBaseClass_IsNoName()
    {
        var tree = Workspace(out var userControl1, out _);

        CollectionAssert.DoesNotContain(Labels(tree, userControl1.Uri), "Resize");
    }

    [TestMethod]
    public void AClassModuleWithNoBaseClass_HasNoneOfItsMembers()
    {
        var tree = Workspace(out _, out var class1);

        CollectionAssert.DoesNotContain(Labels(tree, class1.Uri), "BackColor");
    }
}
