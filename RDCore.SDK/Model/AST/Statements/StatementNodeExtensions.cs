using RDCore.SDK.Model.AST.Abstract;
using System.Collections.Immutable;

namespace RDCore.SDK.Model.AST.Statements;

/// <summary>
/// What a statement names besides the values it reads.
/// </summary>
public static class StatementNodeExtensions
{
    /// <summary>
    /// The labels a statement jumps to: the operands that name a line label or a line number, which are not expressions to evaluate
    /// (<strong>MS-VBAL §5.4.2.12</strong> GoTo, <strong>§5.4.2.13</strong> On...GoTo, <strong>§5.4.2.14</strong> GoSub, <strong>§5.4.2.16</strong>
    /// On...GoSub, <strong>§5.4.4.1</strong> On Error, <strong>§5.4.4.2</strong> Resume).
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <returns>
    /// The label operands, in the order they are written; the <c>0</c> of <c>On Error GoTo 0</c> and of <c>Resume 0</c> included. Empty for a statement
    /// that jumps to no label, a bare <c>Resume</c> included.
    /// </returns>
    public static ImmutableArray<ExpressionNode> JumpTargets(this StatementNode statement) => statement switch
    {
        GoToStatementNode goTo => [goTo.LabelExpression],
        GoSubStatementNode goSub => [goSub.LabelExpression],
        OnGoToStatementNode onGoTo => onGoTo.Labels,
        OnGoSubStatementNode onGoSub => onGoSub.Labels,
        OnErrorGoToStatementNode onError => [onError.LabelExpression],
        ResumeStatementNode { LabelExpression: { } label } => [label],
        _ => [],
    };
}
