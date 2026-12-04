using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;
using System.Collections.Immutable;
using System.Globalization;

namespace RDCore.SDK.Model.AST.Statements;

/// <summary>
/// Reads the operand of a statement that names a label: <c>GoTo</c>, <c>GoSub</c>, <c>On...GoTo</c>, <c>On...GoSub</c>, <c>Resume</c> and
/// <c>On Error GoTo</c> (<strong>MS-VBAL §5.4.1.1</strong>, <strong>§5.4.2.12</strong> to <strong>§5.4.2.16</strong>, <strong>§5.4.4.1</strong>,
/// <strong>§5.4.4.2</strong>).
/// </summary>
public static class LabelExpressions
{
    /// <summary>
    /// The operand in each label position of a statement, as written, whatever expression it is: the grammar takes any expression there. A
    /// <see cref="SimpleNameExpressionNode"/> is a label, and <see cref="LineNumberOf"/> reads a line number. The operands that name no label are
    /// returned too: the <c>0</c> of <c>On Error GoTo 0</c> and of <c>Resume 0</c>, and the <c>-1</c> of <c>On Error GoTo -1</c>
    /// (<see cref="OnErrorGoToStatementNode.Behavior"/>).
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <returns>
    /// The operands in the order they are written, an On...GoTo and an On...GoSub selector excluded. Empty for a statement that jumps to no label, a
    /// bare <c>Resume</c> included.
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

    /// <summary>
    /// The name a label operand gives to the label it names: a name's identifier, or a non-negative line number as its digits.
    /// </summary>
    /// <param name="label">The operand of a jump.</param>
    /// <returns>The label's name; <see langword="null"/> for any other expression, and for a negative number.</returns>
    public static string? LabelNameOf(ExpressionNode label) => label switch
    {
        SimpleNameExpressionNode name => name.IdentifierName,
        LiteralExpressionNode literal when IntegralValueOf(literal) is >= 0 and var number => number.ToString(CultureInfo.InvariantCulture),
        _ => null,
    };

    /// <summary>
    /// The number a label operand writes, when it writes one: an <c>Integer</c>, <c>Long</c> or <c>LongLong</c> literal, as a line number's
    /// <c>INTEGER</c> token is (<strong>MS-VBAL §5.4.1.1</strong>), or the negation of one, as <c>On Error GoTo -1</c> is written.
    /// </summary>
    /// <param name="label">The expression that follows the statement's keyword.</param>
    /// <returns>
    /// The number, negative for a negated literal; <see langword="null"/> for a name, for a literal of another type (<c>0#</c>, a string), and for any other
    /// expression. The line numbers a procedure defines are 0 to 2,147,483,647. <c>On Error GoTo</c> and <c>Resume</c> give <c>0</c> a meaning of their
    /// own (<strong>MS-VBAL §5.4.4.1</strong>, <strong>§5.4.4.2</strong>), and <c>On Error GoTo</c> gives <c>-1</c> one
    /// (<see cref="OnErrorGoToStatementNode.Behavior"/>).
    /// </returns>
    public static long? LineNumberOf(ExpressionNode label) => label switch
    {
        LiteralExpressionNode literal => IntegralValueOf(literal),
        VBUnaryOperatorExpressionNode { Token: Tokens.NegationOp, Operand: LiteralExpressionNode literal } => -IntegralValueOf(literal),
        _ => null,
    };

    private static long? IntegralValueOf(LiteralExpressionNode literal)
    {
        if (!literal.StaticValue.Handle.BindingCapabilities.HasFlag(BindingCapabilities.GetValue))
        {
            return null;
        }

        return literal.StaticValue switch
        {
            VBIntegerValue integer => integer.Value,
            VBLongValue @long => @long.Value,
            VBLongLongValue longLong => longLong.Value,
            _ => null,
        };
    }
}
