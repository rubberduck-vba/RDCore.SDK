using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.AST.Statements;
using RDCore.SDK.Model.Source;

namespace RDCore.Tests.Model.AST;

/// <summary>
/// The labels a statement jumps to: every label operand of a jump, and never what a jump evaluates or anything of another statement.
/// </summary>
[TestClass]
public sealed class StatementNodeExtensionsTests
{
    private static readonly SourceLocation Location = new(new Uri("file:///m.bas"), SourceRange.Empty);

    private static SyntaxNodeId Id() => new("m", []);

    private static SimpleNameExpressionNode Name(string name) => new(Id(), Location, name);

    [TestMethod]
    public void TheLabelOfAJumpToOneLabel_IsItsTarget()
    {
        var label = Name("Done");

        foreach (StatementNode jump in new StatementNode[]
        {
            new GoToStatementNode(Id(), Location, label),
            new GoSubStatementNode(Id(), Location, label),
            new OnErrorGoToStatementNode(Id(), Location, label),
            new ResumeStatementNode(Id(), Location, label),
        })
        {
            Assert.AreSame(label, jump.JumpTargets().Single(), jump.GetType().Name);
        }
    }

    [TestMethod]
    public void TheLabelsOfAnOnJump_AreItsTargets_InOrder_WithoutItsSelector()
    {
        var (selector, first, second) = (Name("index"), Name("One"), Name("Two"));

        foreach (StatementNode jump in new StatementNode[]
        {
            new OnGoToStatementNode(Id(), Location, selector, [first, second]),
            new OnGoSubStatementNode(Id(), Location, selector, [first, second]),
        })
        {
            var targets = jump.JumpTargets();
            Assert.HasCount(2, targets, jump.GetType().Name);
            Assert.AreSame(first, targets[0]);
            Assert.AreSame(second, targets[1]);
        }
    }

    [TestMethod]
    public void ABareResume_JumpsToNoLabel()
        => Assert.IsEmpty(new ResumeStatementNode(Id(), Location, null).JumpTargets());

    [TestMethod]
    public void AStatementThatIsNotAJump_JumpsToNoLabel()
        => Assert.IsEmpty(new CallStatementNode(Id(), Location, Name("Done"), [], IsExplicitCall: false).JumpTargets());
}
