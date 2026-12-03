using NSubstitute;
using RDCore.SDK.Model;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;
using RDCore.SDK.Workspace.Forms;

namespace RDCore.Tests.Model.Symbols;

/// <summary>
/// Characterization matrix for <see cref="VBProjectSymbol.ResolveQualifiedType"/> — MS-VBAL 5.6.4's type
/// binding context: <c>Project.Name</c> resolves <c>Project</c> before looking up <c>Name</c>.
/// Scoped to the enclosing project only — a qualifier that resolves to anything other than a
/// <see cref="VBProjectSymbol"/> stays unbound (no referenced-project namespace is modeled yet).
/// </summary>
[TestClass]
public sealed class VBProjectSymbolTests
{
    private static readonly Uri Root = new("file://rdcore-test");
    private static readonly SourceRange R = SourceRange.Empty;

    private static VBModuleFieldVariableMemberSymbol Field(string name)
        => new(Root, Root, name, ScopeKind.Module, VBLongType.TypeInfo, R, R, AccessModifier.Implicit);

    [TestMethod]
    public void NoQualifier_ResolvesTheNameDirectly()
    {
        var resolver = Substitute.For<ISymbolResolver>();
        var field = Field("Total");
        resolver.ResolveType("Total", ScopeKind.Global, Root).Returns(SymbolResolutionResult.Resolved(field));

        var result = VBProjectSymbol.ResolveQualifiedType(resolver, qualifier: null, "Total", Root);

        Assert.AreEqual(field, result.Symbol);
    }

    [TestMethod]
    public void QualifierResolvesToTheProject_LooksTheNameUpFromTheProjectsOwnScope()
        // not from the caller's scope: nothing declared in the enclosing module can hide the module or
        // type the project-qualified name refers to.
    {
        var project = new VBProjectSymbol(Root, "MyProject");
        var callerScope = new Uri("file://rdcore-test#Caller.Run");
        var field = Field("Total");
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveQualifier("MyProject", ScopeKind.Global, callerScope).Returns(SymbolResolutionResult.Resolved(project));
        resolver.ResolveProjectType(project, "Total", callerScope).Returns(SymbolResolutionResult.Resolved(field));

        var result = VBProjectSymbol.ResolveQualifiedType(resolver, "MyProject", "Total", callerScope);

        Assert.AreEqual(field, result.Symbol);
        resolver.DidNotReceive().ResolveType("Total", Arg.Any<ScopeKind>(), callerScope);
    }

    [TestMethod]
    public void AProjectsType_AsTheCodeAtAnAddressSeesIt_IsByDefaultAsTheEnclosingProjectSeesIt()
    {
        var project = new VBProjectSymbol(Root, "MyProject");
        var field = Field("Total");
        ISymbolResolver resolver = new TypesOf(Root, field);

        var result = resolver.ResolveProjectType(project, "Total", new Uri("file://rdcore-test#Caller.Run"));

        Assert.AreSame(field, result.Symbol);
        Assert.AreSame(resolver.ResolveProjectType(project, "Total").Symbol, result.Symbol);
    }

    // a resolver that keeps the defaults: one type, found from one address.
    private sealed class TypesOf(Uri from, Symbol type) : ISymbolResolver
    {
        public SymbolResolutionResult ResolveValue(string name, ScopeKind scope, Uri handle) => SymbolResolutionResult.Unbound;

        public SymbolResolutionResult ResolveType(string name, ScopeKind scope, Uri handle)
            => name == type.Name && handle == from ? SymbolResolutionResult.Resolved(type) : SymbolResolutionResult.Unbound;

        public SymbolResolutionResult ResolveQualifier(string name, ScopeKind scope, Uri handle) => SymbolResolutionResult.Unbound;

        public SymbolResolutionResult ResolveConditionalConstant(string name, ScopeKind scope, Uri handle) => SymbolResolutionResult.Unbound;

        public SymbolResolutionResult ResolveMember(Symbol owner, string name, Uri handle) => SymbolResolutionResult.Unbound;
    }

    [TestMethod]
    public void TheLookupIsPositional_TheQualifierIsANamespace_TheLastPartAType()
        // a Type of the caller's module named like the project is what the bare name means (ResolveType), but it is
        // no namespace - neither a Type nor an Enum can contain a type - so it is not what the qualifier means.
    {
        var project = new VBProjectSymbol(Root, "MyProject");
        var callerScope = new Uri("file://rdcore-test#Caller.Run");
        var field = Field("Total");
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveType("MyProject", ScopeKind.Global, callerScope).Returns(SymbolResolutionResult.Resolved(Field("MyProject")));
        resolver.ResolveQualifier("MyProject", ScopeKind.Global, callerScope).Returns(SymbolResolutionResult.Resolved(project));
        resolver.ResolveProjectType(project, "Total", callerScope).Returns(SymbolResolutionResult.Resolved(field));

        var result = VBProjectSymbol.ResolveQualifiedType(resolver, "MyProject", "Total", callerScope);

        Assert.AreEqual(field, result.Symbol);
        resolver.DidNotReceive().ResolveType("MyProject", Arg.Any<ScopeKind>(), Arg.Any<Uri>());
        resolver.DidNotReceive().ResolveQualifier("Total", Arg.Any<ScopeKind>(), Arg.Any<Uri>());
    }

    [TestMethod]
    public void QualifierResolvesToSomethingOtherThanAProject_StaysUnbound()
        // e.g. "Total.Foo" where Total is a field, not a project - never falls through to resolving
        // "Foo" as if it were a bare, unqualified name.
    {
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveQualifier("Total", ScopeKind.Global, Root).Returns(SymbolResolutionResult.Resolved(Field("Total")));
        resolver.ResolveType("Foo", ScopeKind.Global, Root).Returns(SymbolResolutionResult.Resolved(Field("Foo")));

        var result = VBProjectSymbol.ResolveQualifiedType(resolver, "Total", "Foo", Root);

        Assert.IsTrue(result.IsUnbound);
    }

    [TestMethod]
    public void QualifierDoesNotResolveAtAll_StaysUnbound()
    {
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveQualifier("Unknown", ScopeKind.Global, Root).Returns(SymbolResolutionResult.Unbound);

        var result = VBProjectSymbol.ResolveQualifiedType(resolver, "Unknown", "ClassName", Root);

        Assert.IsTrue(result.IsUnbound);
    }

    [TestMethod]
    [DataRow(true, DisplayName = "Excel: oracle module-qualified-type M03 - a Public Type is a type of its module")]
    [DataRow(false, DisplayName = "Excel: oracle module-qualified-type M01 - an Enum is no type of its module")]
    public void AModulesType_IsFoundByItsModule_WhenItIsAUserDefinedTypeAndNotWhenItIsAnEnum(bool userDefinedType)
    {
        var module = new VBStandardModuleSymbol(Root, Root, "Module2");
        Symbol type = userDefinedType
            ? new VBUserDefinedTypeMemberSymbol(Root, module.Uri, "T", ScopeKind.Module, R, R, AccessModifier.Public)
            : new VBEnumMemberSymbol(Root, module.Uri, "T", ScopeKind.Module, SymbolKindExt.Enum, VBUnknownType.TypeInfo, R, R, AccessModifier.Public);
        var caller = new Uri("file://rdcore-test#Caller.Run");
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveQualifier("Module2", ScopeKind.Global, caller).Returns(SymbolResolutionResult.Resolved(module));
        resolver.ResolveType("T", ScopeKind.Global, module.Uri).Returns(SymbolResolutionResult.Resolved(type));
        var visibility = Substitute.For<IProjectVisibility>();
        visibility.IsVisibleFrom(type, module, Root).Returns(true);

        var result = VBProjectSymbol.ResolveQualifiedType(resolver, "Module2", "T", caller, visibility, Root);

        Assert.AreEqual(userDefinedType, result.IsResolved);
        Assert.AreEqual(userDefinedType ? type : null, result.Symbol);
    }

    [TestMethod]
    [DataRow(true, DisplayName = "Excel: oracle module-qualified-type M21 - a Public Type is a type of its module, by its project")]
    [DataRow(false, DisplayName = "Excel: oracle module-qualified-type M11 - an Enum is no type of its module, by its project")]
    public void AModulesType_IsFoundByItsProjectAndItsModule_WhenItIsAUserDefinedTypeAndNotWhenItIsAnEnum(bool userDefinedType)
    {
        var project = new VBProjectSymbol(Root, "MyProject");
        var module = new VBStandardModuleSymbol(Root, Root, "Module2");
        Symbol type = userDefinedType
            ? new VBUserDefinedTypeMemberSymbol(Root, module.Uri, "T", ScopeKind.Module, R, R, AccessModifier.Public)
            : new VBEnumMemberSymbol(Root, module.Uri, "T", ScopeKind.Module, SymbolKindExt.Enum, VBUnknownType.TypeInfo, R, R, AccessModifier.Public);
        var caller = new Uri("file://rdcore-test#Caller.Run");
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveQualifier("MyProject", ScopeKind.Global, caller).Returns(SymbolResolutionResult.Resolved(project));
        resolver.ResolveQualifier("Module2", ScopeKind.Global, caller).Returns(SymbolResolutionResult.Resolved(module));
        resolver.ResolveType("T", ScopeKind.Global, module.Uri).Returns(SymbolResolutionResult.Resolved(type));
        var visibility = Substitute.For<IProjectVisibility>();
        visibility.IsVisibleFrom(type, module, Root).Returns(true);

        var result = VBProjectSymbol.ResolveQualifiedType(resolver, "MyProject.Module2", "T", caller, visibility, Root);

        Assert.AreEqual(userDefinedType, result.IsResolved);
        Assert.AreEqual(userDefinedType ? type : null, result.Symbol);
    }

    [TestMethod]
    public void AModuleThatTheQualifyingProjectDoesNotHave_StaysUnbound()
    {
        var project = new VBProjectSymbol(Root, "MyProject");
        var module = (VBStandardModuleSymbol)new VBStandardModuleSymbol(Root, Root, "Module2").With(SymbolProperties.Library, "Other");
        var type = new VBUserDefinedTypeMemberSymbol(Root, module.Uri, "T", ScopeKind.Module, R, R, AccessModifier.Public);
        var caller = new Uri("file://rdcore-test#Caller.Run");
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveQualifier("MyProject", ScopeKind.Global, caller).Returns(SymbolResolutionResult.Resolved(project));
        resolver.ResolveQualifier("Module2", ScopeKind.Global, caller).Returns(SymbolResolutionResult.Resolved(module));
        resolver.ResolveType("T", ScopeKind.Global, module.Uri).Returns(SymbolResolutionResult.Resolved(type));

        var result = VBProjectSymbol.ResolveQualifiedType(resolver, "MyProject.Module2", "T", caller);

        Assert.IsTrue(result.IsUnbound);
    }

    [TestMethod]
    public void TheBaseClassOfAModule_IsTheClassOfItsLibrary_ByTheLibrarysName()
    {
        var library = new VBProjectSymbol(Root, "VB");
        var userControl = new VBClassModuleSymbol(Root, library.Uri, "UserControl");
        var module = new VBClassModuleSymbol(Root, Root, "UserControl1") { BaseClass = new FormControlClass("VB", "UserControl") };
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveQualifier("VB", ScopeKind.Global, StaticSymbol.GlobalUri).Returns(SymbolResolutionResult.Resolved(library));
        resolver.ResolveProjectType(library, "UserControl", StaticSymbol.GlobalUri).Returns(SymbolResolutionResult.Resolved(userControl));

        Assert.AreSame(userControl, VBProjectSymbol.ResolveBaseClass(resolver, module));
    }

    [TestMethod]
    public void AModuleWithNoBaseClass_HasNone_AndNothingIsLookedUp()
    {
        var resolver = Substitute.For<ISymbolResolver>();

        Assert.IsNull(VBProjectSymbol.ResolveBaseClass(resolver, new VBClassModuleSymbol(Root, Root, "Class1")));
        Assert.IsNull(VBProjectSymbol.ResolveBaseClass(resolver, new VBClassModuleSymbol(Root, Root, "Class2") { BaseClass = new FormControlClass(null, "UserControl") }));
        Assert.IsEmpty(resolver.ReceivedCalls());
    }

    [TestMethod]
    public void TheBaseClassOfALibraryTheProjectDoesNotReference_IsNone()
    {
        var module = new VBClassModuleSymbol(Root, Root, "UserControl1") { BaseClass = new FormControlClass("VB", "UserControl") };
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveQualifier("VB", ScopeKind.Global, StaticSymbol.GlobalUri).Returns(SymbolResolutionResult.Unbound);

        Assert.IsNull(VBProjectSymbol.ResolveBaseClass(resolver, module));
    }
}
