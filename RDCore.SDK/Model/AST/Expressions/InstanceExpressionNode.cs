using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.Source;

namespace RDCore.SDK.Model.AST.Expressions;

/// <summary>
/// <strong>MS-VBAL 5.6.11</strong> <c>instance-expression</c>: the <c>Me</c> keyword, a self-reference
/// to the current object instance. Its own grammar alternative, distinct from
/// <see cref="SimpleNameExpressionNode"/>, because <c>Me</c> is a reserved keyword and never resolves
/// like a named symbol lookup.
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">Where the node is written: its document <c>Uri</c> and <c>Range</c>.</param>
public sealed record class InstanceExpressionNode(SyntaxNodeId Identity, SourceLocation SourceLocation)
    : ExpressionNode(Identity, SourceLocation, []);
