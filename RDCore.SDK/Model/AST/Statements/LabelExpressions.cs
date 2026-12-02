using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;

namespace RDCore.SDK.Model.AST.Statements;

/// <summary>
/// Reads the operand of a statement that names a label: <c>GoTo</c>, <c>GoSub</c>, <c>Resume</c> and <c>On Error GoTo</c>
/// (<strong>MS-VBAL §5.4.1.1</strong>).
/// </summary>
public static class LabelExpressions
{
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
