using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.Source;
using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace RDCore.SDK.Model.AST.Expressions;

/// <summary>
/// A <em>prefix</em> <c>VBOperatorExpression</c> that accepts a single operand.
/// </summary>
/// <remarks>
/// Unless specified otherwise in a derived node type, <strong>MS-VBAL 5.6.9 Operator Expressions</strong> defines the static and run-time semantics of this node.
/// </remarks>
/// <param name="Token">The operator token associated with this <em>operator expression</em>.</param>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">Where the node is written: its document <c>Uri</c> and <c>Range</c>.</param>
/// <param name="Children">The child nodes of this expression: its single operand.</param>
public record class VBUnaryOperatorExpressionNode(string Token, SyntaxNodeId Identity, SourceLocation SourceLocation, ImmutableArray<SyntaxNode> Children)
    : VBOperatorExpression(Identity, SourceLocation, Children)
{
    /// <summary>
    /// Deserialization path: <c>Operand</c> is what the JSON carries (see <c>SyntaxNodeJson</c>). <c>Children</c> is redundant with it and is omitted on
    /// write, so it can't be relied on to arrive from the wire.
    /// </summary>
    /// <param name="Token">The operator token associated with this <em>operator expression</em>.</param>
    /// <param name="Identity">A unique identifier for this specific syntax node.</param>
    /// <param name="SourceLocation">Where the node is written: its document <c>Uri</c> and <c>Range</c>.</param>
    /// <param name="Operand">The operand, the node's single child.</param>
    [JsonConstructor]
    public VBUnaryOperatorExpressionNode(string Token, SyntaxNodeId Identity, SourceLocation SourceLocation, ExpressionNode Operand)
        : this(Token, Identity, SourceLocation, (ImmutableArray<SyntaxNode>)[Operand]) { }

    /// <summary>
    /// Where in the document the operator token is written: the <c>Not</c> of <c>Not a</c>, where <see cref="SyntaxNode.SourceLocation"/> is the whole
    /// operation.
    /// </summary>
    /// <remarks>
    /// A diagnostic about the operator is located here. A run-time error of the operation is located at the operation itself. <see langword="null"/> for
    /// parentheses, which are two tokens, for an operation the code does not write, and for a node created without one.
    /// </remarks>
    public SourceLocation? OperatorLocation { get; init; }

    /// <summary>
    /// The operand: <c>Children[0]</c>.
    /// </summary>
    public ExpressionNode Operand => (ExpressionNode)Children[0];
}
