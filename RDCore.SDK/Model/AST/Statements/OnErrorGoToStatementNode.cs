using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;
using System.Text.Json.Serialization;

namespace RDCore.SDK.Model.AST.Statements;

/// <summary>
/// Represents a statement that defines a locally-scoped error handler label
/// (<strong>MS-VBAL §5.4.4.1</strong>).
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">The document location (<c>Uri</c>+<c>Range</c>) of the bound expression.</param>
/// <param name="LabelExpression">
/// Whatever expression followed <c>GoTo</c>: a label, or the number <c>0</c> or <c>-1</c>, which names no label. <see cref="Behavior"/> says which.
/// </param>
/// <param name="IsLocal">
/// <c>true</c> when the statement is written <c>On Local Error</c>, the archaic form of <c>On Error</c> (<strong>MS-VBAL §5.4.4.1</strong>): every error is local to the
/// procedure it is handled in, so the keyword says nothing, and the two statements are the same.
/// </param>
public record class OnErrorGoToStatementNode(SyntaxNodeId Identity, SourceLocation SourceLocation, ExpressionNode LabelExpression, bool IsLocal = false)
    : StatementNode(Identity, SourceLocation, [LabelExpression])
{
    /// <summary>
    /// What the statement sets the procedure's error handling to: <see cref="OnErrorGoToBehavior.Disable"/> when <see cref="LabelExpression"/> is the
    /// number 0, <see cref="OnErrorGoToBehavior.ClearError"/> when it is -1, otherwise <see cref="OnErrorGoToBehavior.GoToLabel"/>.
    /// </summary>
    /// <remarks>
    /// A number is an <c>Integer</c>, <c>Long</c> or <c>LongLong</c> literal, or the negation of one: a line number is an <c>INTEGER</c> token
    /// (<strong>MS-VBAL §5.4.1.1</strong>), and <c>-1</c> is written with a minus. A <c>Double</c> literal such as <c>0#</c> is a label the procedure has
    /// to define. A computed view over <see cref="LabelExpression"/>, ignored on the wire.
    /// </remarks>
    [JsonIgnore]
    public OnErrorGoToBehavior Behavior => NumberOf(LabelExpression) switch
    {
        0 => OnErrorGoToBehavior.Disable,
        -1 => OnErrorGoToBehavior.ClearError,
        _ => OnErrorGoToBehavior.GoToLabel,
    };

    private static long? NumberOf(ExpressionNode label) => label switch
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

/// <summary>
/// What an <c>On Error GoTo</c> statement sets the procedure's error handling to (<strong>MS-VBAL §5.4.4.1</strong>).
/// </summary>
public enum OnErrorGoToBehavior
{
    /// <summary>
    /// An error goes to the label the statement names, which the procedure defines.
    /// </summary>
    GoToLabel,

    /// <summary>
    /// <c>On Error GoTo 0</c>: error handling is disabled, and an error goes to the caller.
    /// </summary>
    Disable,

    /// <summary>
    /// <c>On Error GoTo -1</c>: the error being handled ends, and the handling is kept. MS-VBAL does not document this form; MS-VBA compiles it.
    /// </summary>
    ClearError,
}
