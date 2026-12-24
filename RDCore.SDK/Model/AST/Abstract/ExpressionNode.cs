using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Operators;
using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace RDCore.SDK.Model.AST.Abstract;

/// <summary>
/// A <see cref="SyntaxNode"/> that can be statically evaluated to a <c>VBType</c>, and with runtime semantics to a <c>VBTypedValue</c>.
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">The document location (<c>Uri</c>+<c>Range</c>) of the bound expression.</param>
/// <param name="Inputs">The operands of the expression: its child syntax nodes.</param>
[JsonConverter(typeof(SyntaxNodeSubtypeJsonConverter<ExpressionNode>))]
public abstract record class ExpressionNode(SyntaxNodeId Identity, SourceLocation SourceLocation, ImmutableArray<SyntaxNode> Inputs)
    : SyntaxNode(Identity, SourceLocation, [.. Inputs.Cast<SyntaxNode>()])
{
    /// <summary>
    /// The expression without the parentheses around it, however many pairs there are (<strong>MS-VBAL §5.6.6</strong>): <c>x</c> for <c>((x))</c>.
    /// </summary>
    /// <remarks>
    /// Parentheses inside the expression stay: <c>(a) + (b)</c> is itself, and so is <c>-(x)</c>. To VBA, <c>(x)</c> is not the same expression as <c>x</c>:
    /// parentheses make a value of what they enclose, and read an object's default member (<see cref="ExpressionEquivalence"/>).
    /// </remarks>
    /// <returns>The enclosed node of the tree, at its own location; this node when it is not in parentheses.</returns>
    public ExpressionNode WithoutParentheses()
    {
        var expression = this;
        while (expression is VBUnaryOperatorExpressionNode { Token: OperatorSymbolNames.UnaryArithmeticPrecedenceOp or OperatorSymbolNames.UnaryLetCoerceOp } parentheses)
        {
            expression = parentheses.Operand;
        }

        return expression;
    }
}
