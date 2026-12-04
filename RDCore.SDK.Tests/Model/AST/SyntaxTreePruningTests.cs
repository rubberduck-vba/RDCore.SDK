using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.AST.Statements;
using RDCore.SDK.Model.Source;

namespace RDCore.Tests.Model.AST;

/// <summary>
/// A node of a tree replaced: the node that holds it is rebuilt with the new one wherever it held the old one, and the tree it was in is left as it was.
/// </summary>
[TestClass]
public sealed class SyntaxTreePruningTests
{
    private static readonly SourceLocation Location = new(new Uri("file:///m.bas"), SourceRange.Empty);

    private static SyntaxNodeId Id() => new("m", []);

    private static SimpleNameExpressionNode Name(string name) => new(Id(), Location, name);

    [TestMethod]
    public void AReplacedArgument_IsWhatTheRebuiltCallHolds_ThroughEveryPropertyThatHeldIt()
    {
        var (callee, argument) = (Name("Send"), Name("x"));
        var call = new CallStatementNode(Id(), Location, callee, [argument], IsExplicitCall: false);
        var unbuilt = new UnbuiltExpressionTriviaNode(Id(), Location, "x(", []);

        var rebuilt = (CallStatementNode)SyntaxTreePruning.Replaced(call, new Dictionary<SyntaxNode, SyntaxNode> { [argument] = unbuilt });

        Assert.AreSame(unbuilt, rebuilt.Arguments.Single());
        Assert.IsTrue(rebuilt.Children.Any(child => ReferenceEquals(child, unbuilt)), "the spine");
        Assert.IsFalse(rebuilt.Children.Any(child => ReferenceEquals(child, argument)));
        Assert.AreSame(callee, rebuilt.Callee);
        Assert.AreSame(argument, call.Arguments.Single(), "the tree it was in");
    }

    [TestMethod]
    public void ATreeWithNothingToReplace_IsItself()
    {
        var call = new CallStatementNode(Id(), Location, Name("Send"), [], IsExplicitCall: false);

        Assert.AreSame(call, SyntaxTreePruning.Replaced(call, new Dictionary<SyntaxNode, SyntaxNode>()));
    }

    [TestMethod]
    public void ANodeReplacedDeepInTheTree_IsHeldByEveryNodeAboveIt()
    {
        var (items, argument) = (Name("items"), Name("x"));
        var access = new MemberAccessExpressionNode(Id(), Location, items, Name("Count"));
        var call = new CallStatementNode(Id(), Location, Name("Send"), [access, argument], IsExplicitCall: false);
        var unbuilt = new UnbuiltExpressionTriviaNode(Id(), Location, "items", []);

        var rebuilt = (CallStatementNode)SyntaxTreePruning.Replaced(call, new Dictionary<SyntaxNode, SyntaxNode> { [items] = unbuilt });

        Assert.AreSame(unbuilt, ((MemberAccessExpressionNode)rebuilt.Arguments[0]).Children[0]);
        Assert.AreSame(argument, rebuilt.Arguments[1], "what holds nothing replaced is not rebuilt");
        Assert.AreSame(items, access.Children[0], "the tree it was in");
    }

    [TestMethod]
    public void AnOmittedArgument_StaysOmitted_WhereAnotherIsReplaced()
    {
        var argument = Name("x");
        var statement = new GraphicsMethodStatementNode(Id(), Location, "Circle", Target: null, IsWithRelative: false, From: null, To: null,
            [argument, null, Name("y")], LineOption: null);
        var unbuilt = new UnbuiltExpressionTriviaNode(Id(), Location, "x(", []);

        var rebuilt = (GraphicsMethodStatementNode)SyntaxTreePruning.Replaced(statement, new Dictionary<SyntaxNode, SyntaxNode> { [argument] = unbuilt });

        Assert.AreSame(unbuilt, rebuilt.Arguments[0]);
        Assert.IsNull(rebuilt.Arguments[1]);
        Assert.AreSame(statement.Arguments[2], rebuilt.Arguments[2]);
    }

    [TestMethod]
    public void AnArgument_IsHeldWhereAnyExpressionMayBe()
    {
        var argument = Name("x");

        var call = new CallStatementNode(Id(), Location, Name("Send"), [argument], IsExplicitCall: false);

        Assert.IsTrue(SyntaxTreePruning.HoldsAnyExpressionWhere(call, argument));
    }

    [TestMethod]
    public void TheNameOfAMemberAccess_IsHeldWhereOnlyANameMayBe()
    {
        var member = Name("Count");

        Assert.IsFalse(SyntaxTreePruning.HoldsAnyExpressionWhere(new MemberAccessExpressionNode(Id(), Location, Name("items"), member), member));
    }
}
