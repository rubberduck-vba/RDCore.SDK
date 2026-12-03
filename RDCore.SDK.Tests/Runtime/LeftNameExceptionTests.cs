using NSubstitute;
using RDCore.SDK.Model;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;

namespace RDCore.Tests.Runtime;

/// <summary>
/// <strong>MS-VBAL §5.6.10</strong>: a match of the name <c>Left</c> that takes no argument, of a declared type other than a specific class, <c>Object</c> or
/// <c>Variant</c>, is discarded when the name is called with 2 arguments, and the name is bound by the tiers below it
/// (<see cref="SymbolResolverNameExtensions.ResolveValue"/>).
/// </summary>
[TestClass]
public sealed class LeftNameExceptionTests
{
    private static readonly Uri Root = new("file://rdcore-test");
    private static readonly Uri Form = new("file://rdcore-test#AboutForm");
    private static readonly Uri From = new("file://rdcore-test#AboutForm.ShownVersion");
    private static readonly SourceRange R = SourceRange.Empty;

    // the library's Left and Left$, the functions the tiers below a form's members find.
    private static readonly Symbol LibraryLeft = new VBFunctionMemberSymbol(Root, Root, "Left", ScopeKind.Module, SymbolKindExt.Function,
        VBVariantType.TypeInfo, R, R, AccessModifier.Public).With(SymbolProperties.ExternalTarget, "Strings.Left");
    private static readonly Symbol LibraryLeftString = new VBFunctionMemberSymbol(Root, Root, "Left$", ScopeKind.Module, SymbolKindExt.Function,
        VBStringType.TypeInfo, R, R, AccessModifier.Public).With(SymbolProperties.ExternalTarget, "Strings.Left$");

    // the Left of a form: a property whose Property Get takes no argument.
    private static VBPropertyGetMemberSymbol FormLeft(VBType declared)
        => new VBPropertyGetMemberSymbol(Root, Form, ScopeKind.Module, "Left", R, R, AccessModifier.Public) with { ResolvedType = declared };

    private static SimpleNameExpressionNode Left(int? arguments, string? typeHint = null)
        => new(new SyntaxNodeId(Root.ToString(), [1]), new SourceLocation(Root, R), "Left", typeHint) { IndexArgumentCount = arguments };

    private static ISymbolResolver ResolverWith(Symbol match)
    {
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveValue("Left", ScopeKind.Local, From).Returns(SymbolResolutionResult.Resolved(match));
        resolver.ResolveValue("Left$", ScopeKind.Local, From).Returns(SymbolResolutionResult.Resolved(LibraryLeftString));
        resolver.ResolveValueWithout(match, From).Returns(SymbolResolutionResult.Resolved(LibraryLeft));
        return resolver;
    }

    [TestMethod]
    public void LeftCalledWithTwoArguments_DiscardsAFormsLeft_ForTheLeftOfTheTiersBelow()
    {
        var resolver = ResolverWith(FormLeft(VBSingleType.TypeInfo));

        Assert.AreSame(LibraryLeft, resolver.ResolveValue(Left(2), ScopeKind.Local, From).Symbol);
    }

    // a member of a class has the instance it is called on as its implicit Me parameter, which no argument is given for.
    [TestMethod]
    public void AFormsLeftWithItsImplicitMe_CalledWithTwoArguments_IsDiscarded()
    {
        var me = new VBParameterSymbol(Root, Form, Tokens.Me, R, R, ParameterKind.ImplicitByRef, VBObjectType.TypeInfo);
        var resolver = ResolverWith(FormLeft(VBSingleType.TypeInfo) with { Parameters = [me] });

        Assert.AreSame(LibraryLeft, resolver.ResolveValue(Left(2), ScopeKind.Local, From).Symbol);
    }

    [TestMethod]
    public void LeftWrittenWithItsTypeCharacter_CalledWithTwoArguments_IsTheLibrarysLeftOfThatCharacter()
    {
        var resolver = ResolverWith(FormLeft(VBSingleType.TypeInfo));

        Assert.AreSame(LibraryLeftString, resolver.ResolveValue(Left(2, "$"), ScopeKind.Local, From).Symbol);
    }

    [TestMethod]
    [DataRow(null, DisplayName = "no argument list")]
    [DataRow(1, DisplayName = "one argument")]
    [DataRow(3, DisplayName = "three arguments")]
    public void LeftCalledWithOtherThanTwoArguments_IsTheFormsLeft(int? arguments)
    {
        var formLeft = FormLeft(VBSingleType.TypeInfo);
        var resolver = ResolverWith(formLeft);

        Assert.AreSame(formLeft, resolver.ResolveValue(Left(arguments), ScopeKind.Local, From).Symbol);
    }

    [TestMethod]
    public void ALeftOfTypeVariant_CalledWithTwoArguments_IsKept()
    {
        var formLeft = FormLeft(VBVariantType.TypeInfo);
        var resolver = ResolverWith(formLeft);

        Assert.AreSame(formLeft, resolver.ResolveValue(Left(2), ScopeKind.Local, From).Symbol);
    }

    [TestMethod]
    public void ALeftThatTakesArguments_CalledWithTwo_IsKept()
    {
        var parameter = new VBParameterSymbol(Root, Form, "Index", R, R, ParameterKind.ExplicitByVal, VBLongType.TypeInfo);
        var formLeft = FormLeft(VBSingleType.TypeInfo) with { Parameters = [parameter] };
        var resolver = ResolverWith(formLeft);

        Assert.AreSame(formLeft, resolver.ResolveValue(Left(2), ScopeKind.Local, From).Symbol);
    }
}
