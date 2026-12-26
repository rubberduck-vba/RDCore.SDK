using NSubstitute;
using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.Completion;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Libraries;
using RDCore.SDK.Runtime.Shared;
using RDCore.SDK.Workspace.Forms;

namespace RDCore.Tests.Model.Symbols;

/// <summary>
/// In the code of a class module built on a library's class (a Visual Basic 6.0 UserControl's, on <c>VB.UserControl</c>), the base class's members are names,
/// after the module's own; its events are not, and a class module with no base class has none of them. The class's own name qualifies its members there
/// (<c>UserControl.BackColor</c>), where the resolver binds it.
/// </summary>
[TestClass]
public sealed class BaseClassNamesTests
{
    private static readonly Uri Root = new("file://rdcore-test");
    private static readonly SourceRange R = SourceRange.Empty;

    private static VBModuleFieldVariableMemberSymbol Field(Uri moduleUri, string name, AccessModifier access)
        => new(Root, moduleUri, name, ScopeKind.Module, VBLongType.TypeInfo, R, R, access);

    // VB.UserControl has BackColor, the event Resize, and ScrollTop, a member RD-VBA adds. It is read from a description, as every library's class is: the
    // members are on the class's symbol, and are no symbols of their own in the tree.
    private static readonly LibraryDescription Library = new()
    {
        Name = "VB",
        Classes =
        [
            new ClassDescription
            {
                Name = "UserControl",
                Members =
                [
                    new MemberDescription { Name = "BackColor", Kind = MemberKind.PropertyGet, Type = "Long" },
                    new MemberDescription { Name = "ScrollTop", Kind = MemberKind.PropertyGet, Type = "Single", IsAddition = true },
                ],
                Events = [new EventDescription { Name = "Resize" }],
            },
        ],
    };

    private static ScopeTree Workspace(out VBClassModuleSymbol userControl1, out VBClassModuleSymbol class1, params Symbol[] others)
    {
        userControl1 = new VBClassModuleSymbol(Root, Root, "UserControl1") { BaseClass = new FormControlClass("VB", "UserControl") };
        class1 = new VBClassModuleSymbol(Root, Root, "Class1");
        var caption = Field(userControl1.Uri, "Caption", AccessModifier.Private);
        var library = new LibrarySymbolReader(Root, is64Bit: true).Read([Library]);
        return ScopeTreeBuilder.Build([.. library, userControl1, caption, class1, .. others], AccessModifierVisibility.Instance);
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

    // Form1 has Left and ScrollTop, a member RD-VBA adds, as its own; the module Shared has a public variable of the name.
    [TestMethod]
    [DataRow("Left", false, DisplayName = "the form's own member")]
    [DataRow("ScrollTop", true, DisplayName = "a member RD-VBA adds")]
    public void ANameTheFormAndTheProjectHave_IsOfferedOnce_AsTheOneItBindsTo(string name, bool isTheProjects)
    {
        var form = new VBClassModuleSymbol(Root, Root, "Form1");
        var shared = new VBStandardModuleSymbol(Root, Root, "Shared");
        var projects = Field(shared.Uri, name, AccessModifier.Public);
        var tree = ScopeTreeBuilder.Build(
        [
            form, Field(form.Uri, "Left", AccessModifier.Public),
            Field(form.Uri, "ScrollTop", AccessModifier.Public).With(SymbolProperties.LibraryAddition, true),
            Field(form.Uri, "ScrollLeft", AccessModifier.Public).With(SymbolProperties.LibraryAddition, true),
            shared, projects,
        ], AccessModifierVisibility.Instance);

        var names = CompletionCandidates.Names(tree, Substitute.For<ISymbolResolver>(), form.Uri);

        var offered = Assert.ContainsSingle(names.Where(candidate => candidate.Label == name));
        Assert.AreEqual((isTheProjects ? shared.Uri : form.Uri).AbsoluteUri, offered.Symbol!.ParentUri.AbsoluteUri);
        Assert.IsTrue(names.Any(candidate => candidate.Label == "ScrollLeft"), "an addition whose name nothing else has");
    }

    [TestMethod]
    public void ANameRDVBAAddsToTheBaseClass_IsOfferedAsTheProjects_WhenTheProjectHasIt()
    {
        var shared = new VBStandardModuleSymbol(Root, Root, "Shared");
        var projects = Field(shared.Uri, "ScrollTop", AccessModifier.Public);
        var tree = Workspace(out var userControl1, out _, shared, projects);

        var names = CompletionCandidates.Names(tree, Substitute.For<ISymbolResolver>(), userControl1.Uri);

        Assert.AreSame(projects, Assert.ContainsSingle(names.Where(candidate => candidate.Label == "ScrollTop")).Symbol);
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

    private static VBClassModuleSymbol UserControlOf(ScopeTree tree)
        => tree.Global.DeclaredAs("UserControl").OfType<VBClassModuleSymbol>().Single();

    // a resolver that binds the name to the symbol, from anywhere.
    private static ISymbolResolver Binding(string name, Symbol symbol)
    {
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveValue(name, Arg.Any<ScopeKind>(), Arg.Any<Uri>()).Returns(SymbolResolutionResult.Resolved(symbol));
        return resolver;
    }

    [TestMethod]
    public void TheNameOfTheBaseClass_IsOffered_WhereTheResolverBindsItToTheClass()
    {
        var tree = Workspace(out var userControl1, out _);
        var userControl = UserControlOf(tree);

        var names = CompletionCandidates.Names(tree, Binding("UserControl", userControl), userControl1.Uri);

        Assert.AreSame(userControl, Assert.ContainsSingle(names.Where(candidate => candidate.Label == "UserControl")).Symbol);
    }

    [TestMethod]
    public void TheNameOfTheBaseClass_IsNotOffered_WhereTheResolverBindsNothing()
    {
        var tree = Workspace(out var userControl1, out _);

        CollectionAssert.DoesNotContain(Labels(tree, userControl1.Uri), "UserControl");
    }

    // the project's Shared has a public variable named UserControl, which the resolver binds: it is offered as that variable, once.
    [TestMethod]
    public void TheNameOfTheBaseClass_IsOfferedAsWhatTheResolverBindsItTo()
    {
        var shared = new VBStandardModuleSymbol(Root, Root, "Shared");
        var variable = Field(shared.Uri, "UserControl", AccessModifier.Public);
        var tree = Workspace(out var userControl1, out _, shared, variable);

        var names = CompletionCandidates.Names(tree, Binding("UserControl", variable), userControl1.Uri);

        Assert.AreSame(variable, Assert.ContainsSingle(names.Where(candidate => candidate.Label == "UserControl")).Symbol);
    }

    [TestMethod]
    public void TheNameOfABaseClass_IsNotOffered_InAClassModuleWithNone()
    {
        var tree = Workspace(out _, out var class1);

        var names = CompletionCandidates.Names(tree, Binding("UserControl", UserControlOf(tree)), class1.Uri);

        Assert.IsFalse(names.Any(candidate => candidate.Label == "UserControl"));
    }

    [TestMethod]
    public void TheBaseClass_QualifiesItsMembers_ButNotItsEvents()
    {
        var tree = Workspace(out var userControl1, out _);
        var userControl = UserControlOf(tree);

        var qualifier = CompletionCandidates.NamespaceOf(Binding("UserControl", userControl), userControl1.Uri, "UserControl", typeContext: false);

        Assert.AreSame(userControl, qualifier);
        var labels = CompletionCandidates.MembersOf(tree, userControl, userControl1.Uri).Select(candidate => candidate.Label).ToArray();
        CollectionAssert.Contains(labels, "BackColor");
        CollectionAssert.DoesNotContain(labels, "Resize");
    }

    // VB.UserControl: a class is a namespace after a dot in a type name (VB.UserControl.SomeEnum), and in no member access.
    [TestMethod]
    [DataRow(true, DisplayName = "in a type name")]
    [DataRow(false, DisplayName = "in a member access")]
    public void AClassNamedAfterADot_IsANamespaceInATypeNameOnly(bool typeContext)
    {
        var tree = Workspace(out var userControl1, out _);
        var userControl = UserControlOf(tree);
        var library = new VBProjectSymbol(Root, "VB");
        var resolver = Binding("VB", library);
        resolver.ResolveQualifier("VB", Arg.Any<ScopeKind>(), Arg.Any<Uri>()).Returns(SymbolResolutionResult.Resolved(library));
        resolver.ResolveMember(library, "UserControl", Arg.Any<Uri>()).Returns(SymbolResolutionResult.Resolved(userControl));

        var found = CompletionCandidates.NamespaceOf(resolver, userControl1.Uri, "VB.UserControl", typeContext);

        Assert.AreSame(typeContext ? userControl : null, found);
    }

    [TestMethod]
    public void TheDefaultInstanceOfAClass_IsNoNamespace()
    {
        var tree = Workspace(out var userControl1, out var class1);
        var resolver = Binding("Class1", new VBPredeclaredInstanceSymbol(class1));

        Assert.IsNull(CompletionCandidates.NamespaceOf(resolver, userControl1.Uri, "Class1", typeContext: false));
    }
}
