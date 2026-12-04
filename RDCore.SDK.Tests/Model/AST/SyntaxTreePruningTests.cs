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

        var rebuilt = (CallStatementNode)SyntaxTreePruning.Replaced(call, new Dictionary<SyntaxNode, SyntaxNode> { [argument] = unbuilt },
            new Dictionary<SyntaxNode, int>(ReferenceEqualityComparer.Instance) { [call] = 0 });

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

        Assert.AreSame(call, SyntaxTreePruning.Replaced(call, new Dictionary<SyntaxNode, SyntaxNode>(), new Dictionary<SyntaxNode, int>()));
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
