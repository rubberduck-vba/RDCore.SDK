using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.AST.Statements;
using RDCore.SDK.Model.Source;
using System.Collections.Immutable;

namespace RDCore.Tests.Model.AST;

/// <summary>
/// What a call statement calls and with which arguments (<strong>MS-VBAL §5.4.2.1</strong>), and the argument a parameter is given
/// (<strong>MS-VBAL §5.3.1.11</strong>).
/// </summary>
[TestClass]
public sealed class CallArgumentsTests
{
    private static readonly SourceLocation Location = new(TestUri.TestModuleUri(), SourceRange.Empty);
    private static readonly SimpleNameExpressionNode Foo = Name("Foo");
    private static readonly SimpleNameExpressionNode One = Name("one");
    private static readonly SimpleNameExpressionNode Two = Name("two");

    private static SyntaxNodeId Id() => new(TestUri.TestModuleUri().AbsolutePath, []);

    private static SimpleNameExpressionNode Name(string name) => new(Id(), Location, name);

    private static NamedArgumentNode Named(string name, ExpressionNode value) => new(Id(), Location, name, value);

    private static ByValArgumentExpressionNode ByVal(ExpressionNode operand) => new(Id(), Location, operand);

    private static ExpressionNode? ArgumentFor(int position, string name, params ExpressionNode[] arguments)
        => IndexExpressionNode.ArgumentFor([.. arguments], position, name);

    [TestMethod]
    public void ACallGivesItsCalleeAndItsArguments_WithAndWithoutTheCallKeyword()
    {
        var bare = new CallStatementNode(Id(), Location, Foo, [One, Two], IsExplicitCall: false).GetCall();
        var withCall = new CallStatementNode(Id(), Location, new IndexExpressionNode(Id(), Location, Foo, [One, Two]), [], IsExplicitCall: true).GetCall();

        foreach (var (callee, arguments) in new[] { bare, withCall })
        {
            Assert.AreSame(Foo, callee);
            CollectionAssert.AreEqual(new[] { One, Two }, arguments);
        }
    }

    [TestMethod]
    public void ACallWithNoArgumentList_GivesNoArgument()
    {
        var (callee, arguments) = new CallStatementNode(Id(), Location, Foo, [], IsExplicitCall: true).GetCall();

        Assert.AreSame(Foo, callee);
        Assert.IsEmpty(arguments);
    }

    // Call items(1).Add(2): the argument list of the statement is the last one, and the first belongs to what is called.
    [TestMethod]
    public void TheArgumentsOfAnExplicitCall_AreItsOutermostList()
    {
        var add = new MemberAccessExpressionNode(Id(), Location, new IndexExpressionNode(Id(), Location, Name("items"), [One]), Name("Add"));

        var (callee, arguments) = new CallStatementNode(Id(), Location, new IndexExpressionNode(Id(), Location, add, [Two]), [], IsExplicitCall: true).GetCall();

        Assert.AreSame(add, callee);
        CollectionAssert.AreEqual(new[] { Two }, arguments);
    }

    [TestMethod]
    public void AParameterIsGivenTheArgumentAtItsPosition_OrTheOneWithItsName()
    {
        Assert.AreSame(Two, ArgumentFor(1, "Second", One, Two));
        Assert.AreSame(Two, ArgumentFor(1, "Second", Named("second", Two), Named("first", One)));
        Assert.AreSame(One, ArgumentFor(0, "First", Named("second", Two), Named("first", One)));
        Assert.AreSame(One, ArgumentFor(-1, "First", Named("first", One)));
    }

    [TestMethod]
    public void AParameterIsGivenNothing_WhenItsArgumentIsLeftOutOrNotThere()
    {
        Assert.IsNull(ArgumentFor(0, "First", new MissingArgumentNode(Id(), Location), Two), "F , 2");
        Assert.IsNull(ArgumentFor(1, "Second", One), "F 1");
        Assert.IsNull(ArgumentFor(0, "First", Named("second", Two)), "F second:=2");
        Assert.IsNull(ArgumentFor(-1, "First", One), "a parameter with no position");
        Assert.IsNull(IndexExpressionNode.ArgumentFor(default(ImmutableArray<ExpressionNode>), 0, "First"), "no list");
    }

    [TestMethod]
    public void AnArgumentWrittenByVal_IsGivenAsItsOperand()
    {
        Assert.AreSame(One, ArgumentFor(0, "First", ByVal(One)));
        Assert.AreSame(One, ArgumentFor(0, "First", Named("first", ByVal(One))));
    }
}
