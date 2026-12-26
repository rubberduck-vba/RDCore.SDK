using NSubstitute;
using RDCore.SDK.Model;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;
using RDCore.SDK.Semantics;

namespace RDCore.Tests.Semantics;

/// <summary>
/// <see cref="NamespaceExpressions.NamespaceOf(ISymbolResolver, ExpressionNode, Uri)"/> and its one step
/// (<see cref="NamespaceExpressions.NamespaceOf(ISymbolResolver, MemberAccessExpressionNode, Symbol?, Uri)"/>): what a left-hand side names
/// when it names a project or a procedural module (MS-VBAL §5.6.12), asked of the whole expression or of one level at a time.
/// </summary>
[TestClass]
public sealed class NamespaceExpressionsTests
{
    private static readonly Uri Root = new("file://rdcore-test");
    private static readonly Uri LibraryRoot = new("file://rdcore-test-library");
    private static readonly Uri Scope = new("file:///c:/ws/Module1.bas");
    private static int _next;

    private static SyntaxNodeId Id() => new(Scope.ToString(), [Interlocked.Increment(ref _next)]);

    private static SourceLocation At() => new() { Uri = Scope, Range = new SourceRange(0, 0, 0, 1) };

    private static SimpleNameExpressionNode Name(string name) => new(Id(), At(), name);

    private static MemberAccessExpressionNode Access(ExpressionNode owner, string member) => new(Id(), At(), owner, Name(member));

    private static ExpressionNode Chain(string root, params string[] members)
        => members.Aggregate((ExpressionNode)Name(root), Access);

    private static readonly VBProjectSymbol Enclosing = new(Root, "Enclosing");
    private static readonly VBProjectSymbol Other = new(LibraryRoot, "OtherProject");
    private static readonly VBStandardModuleSymbol OtherModule = new(LibraryRoot, StaticSymbol.GlobalUri, "Module");
    private static readonly VBStandardModuleSymbol Strings = new(LibraryRoot, StaticSymbol.GlobalUri, "Strings");
    private static readonly VBClassModuleSymbol LibraryClass = new(LibraryRoot, LibraryRoot, "Collection");
    private static readonly VBClassModuleSymbol BaseClass = new(LibraryRoot, LibraryRoot, "UserControl");
    private static readonly VBPredeclaredInstanceSymbol DefaultInstance = new(new VBClassModuleSymbol(Root, Root, "Widget"));
    private static readonly SourceRange Range = new(0, 0, 0, 1);
    private static readonly VBLocalVariableSymbol Variable = new(Root, Scope, "counter", ScopeKind.Local, Range, Range);
    private static readonly VBLocalVariableSymbol Count = new(LibraryRoot, Scope, "Count", ScopeKind.Local, Range, Range);

    // the enclosing project, a referenced project of it with a module, a module that declares a member, and a class of a library; Counter is a local
    // variable. UserControl is a library's class that a value name binds to: the base class of the module. Widget is the default instance of a class.
    private static ISymbolResolver Resolver()
    {
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveValue("Enclosing", ScopeKind.Local, Scope).Returns(SymbolResolutionResult.Resolved(Enclosing));
        resolver.ResolveValue("Strings", ScopeKind.Local, Scope).Returns(SymbolResolutionResult.Resolved(Strings));
        resolver.ResolveValue("Counter", ScopeKind.Local, Scope).Returns(SymbolResolutionResult.Resolved(Variable));
        resolver.ResolveValue("UserControl", ScopeKind.Local, Scope).Returns(SymbolResolutionResult.Resolved(BaseClass));
        resolver.ResolveValue("Widget", ScopeKind.Local, Scope).Returns(SymbolResolutionResult.Resolved(DefaultInstance));
        resolver.ResolveMember(BaseClass, "Count", Scope).Returns(SymbolResolutionResult.Resolved(Count));
        resolver.ResolveMember(Enclosing, "OtherProject", Scope).Returns(SymbolResolutionResult.Resolved(Other));
        resolver.ResolveMember(Enclosing, "Strings", Scope).Returns(SymbolResolutionResult.Resolved(Strings));
        resolver.ResolveMember(Enclosing, "Collection", Scope).Returns(SymbolResolutionResult.Resolved(LibraryClass));
        resolver.ResolveMember(Other, "Module", Scope).Returns(SymbolResolutionResult.Resolved(OtherModule));
        resolver.ResolveMember(Strings, "Count", Scope).Returns(SymbolResolutionResult.Resolved(Count));
        return resolver;
    }

    // the answer for the whole expression, and the answer when each level is asked of with its owner's answer, which must agree.
    private static (Symbol? Whole, Symbol? ByLevel) Ask(ExpressionNode expression)
    {
        var resolver = Resolver();
        return (resolver.NamespaceOf(expression, Scope), ByLevel(Resolver(), expression));
    }

    private static Symbol? ByLevel(ISymbolResolver resolver, ExpressionNode expression) => expression switch
    {
        MemberAccessExpressionNode { Owner: { } owner } access => resolver.NamespaceOf(access, ByLevel(resolver, owner), Scope),
        _ => resolver.NamespaceOf(expression, Scope),
    };

    [TestMethod]
    public void AProjectName_IsTheProject_InBothForms()
    {
        var (whole, byLevel) = Ask(Chain("Enclosing"));

        Assert.AreSame(Enclosing, whole);
        Assert.AreSame(Enclosing, byLevel);
    }

    [TestMethod]
    public void AModuleOfTheProject_IsTheModule_InBothForms()
    {
        var (whole, byLevel) = Ask(Chain("Enclosing", "Strings"));

        Assert.AreSame(Strings, whole);
        Assert.AreSame(Strings, byLevel);
    }

    [TestMethod]
    public void AModuleName_IsTheModule_InBothForms()
    {
        var (whole, byLevel) = Ask(Chain("Strings"));

        Assert.AreSame(Strings, whole);
        Assert.AreSame(Strings, byLevel);
    }

    [TestMethod]
    public void AModuleOfAProjectTheEnclosingProjectReferences_IsTheModule_InBothForms()
    {
        var (whole, byLevel) = Ask(Chain("Enclosing", "OtherProject", "Module"));

        Assert.AreSame(OtherModule, whole);
        Assert.AreSame(OtherModule, byLevel);
    }

    [TestMethod]
    public void AMemberOfAModule_IsNoNamespace_InBothForms()
    {
        var (whole, byLevel) = Ask(Chain("Strings", "Count"));

        Assert.IsNull(whole);
        Assert.IsNull(byLevel);
    }

    [TestMethod]
    public void AMemberOfAVariable_IsNoNamespace_InBothForms()
    {
        var (whole, byLevel) = Ask(Chain("Counter", "Count"));

        Assert.IsNull(whole);
        Assert.IsNull(byLevel);
    }

    [TestMethod]
    public void AClassOfALibrary_IsNoNamespace_InBothForms()
    {
        var (whole, byLevel) = Ask(Chain("Enclosing", "Collection"));

        Assert.IsNull(whole);
        Assert.IsNull(byLevel);
    }

    [TestMethod]
    public void TheBaseClassAValueNameBindsTo_IsTheClass_InBothForms()
    {
        var (whole, byLevel) = Ask(Chain("UserControl"));

        Assert.AreSame(BaseClass, whole);
        Assert.AreSame(BaseClass, byLevel);
    }

    [TestMethod]
    public void AMemberOfTheBaseClass_IsNoNamespace_InBothForms()
    {
        var (whole, byLevel) = Ask(Chain("UserControl", "Count"));

        Assert.IsNull(whole);
        Assert.IsNull(byLevel);
    }

    [TestMethod]
    public void TheDefaultInstanceOfAClass_IsNoNamespace_InBothForms()
    {
        var (whole, byLevel) = Ask(Chain("Widget"));

        Assert.IsNull(whole);
        Assert.IsNull(byLevel);
    }

    [TestMethod]
    public void TheStep_OfAnOwnerThatNamesNoNamespace_ResolvesNothing()
    {
        var resolver = Resolver();

        var named = resolver.NamespaceOf(Access(Chain("Counter"), "Count"), null, Scope);

        Assert.IsNull(named);
        resolver.DidNotReceiveWithAnyArgs().ResolveMember(default!, default!, default!);
    }

    [TestMethod]
    public void TheStep_ResolvesTheOneMemberItIsGiven_AndNotTheOwnersBelowIt()
    {
        var resolver = Resolver();
        var access = (MemberAccessExpressionNode)Chain("Enclosing", "OtherProject", "Module", "Module", "Module", "Module");

        var named = resolver.NamespaceOf(access, Other, Scope);

        Assert.AreSame(OtherModule, named);
        resolver.Received(1).ResolveMember(Arg.Any<Symbol>(), Arg.Any<string>(), Arg.Any<Uri>());
        resolver.DidNotReceiveWithAnyArgs().ResolveValue(default(string)!, default, default!);
    }
}
