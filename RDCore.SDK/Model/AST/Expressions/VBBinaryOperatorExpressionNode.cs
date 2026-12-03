using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.AST.Abstract;
using System.Collections.Immutable;
using System.Text;
using System.Text.Json.Serialization;
namespace RDCore.SDK.Model.AST.Expressions;

/// <summary>
/// An <em>infix</em> <c>VBOperatorExpression</c> (bound) that accepts a <em>left</em> and a <em>right</em> operand on either of its sides.
/// </summary>
/// <remarks>
/// Unless specified otherwise in a derived node type, <strong>MS-VBAL 5.6.9 Operator Expressions</strong> defines the static and run-time semantics of this node.
/// </remarks>
public record class VBBinaryOperatorExpressionNode : VBOperatorExpression
{
    /// <param name="token">The operator token (e.g. <c>+</c>, <c>And</c>).</param>
    /// <param name="identity">A unique identifier for this specific syntax node.</param>
    /// <param name="sourceLocation">Where the node is written: its document <c>Uri</c> and <c>Range</c>.</param>
    /// <param name="children">The left and right operands, in that order.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="children"/> is not exactly two <see cref="ExpressionNode"/> operands: the
    /// grammar guarantees a binary operator has two, so this signals a parse-listener desync.
    /// </exception>
    public VBBinaryOperatorExpressionNode(string token, SyntaxNodeId identity, SourceLocation sourceLocation, ImmutableArray<SyntaxNode> children)
        : base(identity, sourceLocation, children)
    {
        if (children is not [ExpressionNode, ExpressionNode])
        {
            throw new ArgumentException(
                $"a binary operator expression requires two operand children; got {children.Length}.", nameof(children));
        }
        Token = token;
    }

    /// <summary>
    /// Deserialization path: <c>Left</c>/<c>Right</c> are what the JSON carries (see <c>SyntaxNodeJson</c>). <c>Children</c> is redundant with them and
    /// is omitted on write, so it can't be relied on to arrive from the wire. Each parameter binds to the property of its name.
    /// </summary>
    /// <param name="token">The operator token (e.g. <c>+</c>, <c>And</c>).</param>
    /// <param name="identity">A unique identifier for this specific syntax node.</param>
    /// <param name="sourceLocation">Where the node is written: its document <c>Uri</c> and <c>Range</c>.</param>
    /// <param name="left">The left-hand side operand.</param>
    /// <param name="right">The right-hand side operand.</param>
    [JsonConstructor]
    public VBBinaryOperatorExpressionNode(string token, SyntaxNodeId identity, SourceLocation sourceLocation, ExpressionNode left, ExpressionNode right)
        : this(token, identity, sourceLocation, [left, right]) { }

    public string Token { get; }

    /// <summary>
    /// Where in the document the operator token is written: the <c>+</c> of <c>a + b</c>, where <see cref="SyntaxNode.SourceLocation"/> is the whole operation.
    /// </summary>
    /// <remarks>
    /// A diagnostic about the operator is located here, so that each operator of a chain (<c>a + b + c</c>, whose two operations begin at the same
    /// position) has a location of its own. A run-time error of the operation is located at the operation itself. <see langword="null"/> for an operation
    /// the code does not write (one a statement makes of its own operands) and for a node created without one.
    /// </remarks>
    public SourceLocation? OperatorLocation { get; init; }

    /// <summary>
    /// The left-hand side operand: <c>Children[0]</c>.
    /// </summary>
    public ExpressionNode Left => (ExpressionNode)Children[0];

    /// <summary>
    /// The right-hand side operand: <c>Children[1]</c>.
    /// </summary>
    public ExpressionNode Right => (ExpressionNode)Children[1];

    // Left and Right are views onto Children, which the base printer already emits; printing all
    // three recurses exponentially on a nested operator tree. Add only the operator token.
    protected override bool PrintMembers(StringBuilder builder)
    {
        base.PrintMembers(builder);
        builder.Append(", Token = ").Append(Token);
        return true;
    }
}
