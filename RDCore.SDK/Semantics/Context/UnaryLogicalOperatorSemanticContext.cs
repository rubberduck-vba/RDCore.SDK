using RDCore.SDK.Semantics.Context.Abstract;
using RDCore.SDK.Semantics.Flags;

namespace RDCore.SDK.Semantics.Context;

/// <summary>
/// The semantic context of a unary logical operator expression.
/// </summary>
public sealed record class UnaryLogicalOperatorSemanticContext : SemanticContext<LogicalOperatorSemanticFlags>
{
}
