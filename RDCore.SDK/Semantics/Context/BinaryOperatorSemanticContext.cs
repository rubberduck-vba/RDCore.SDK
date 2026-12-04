using RDCore.SDK.Semantics.Context.Abstract;

namespace RDCore.SDK.Semantics.Context;

/// <summary>
/// The semantic context of a binary operator expression.
/// </summary>
/// <typeparam name="TFlags">The specific type of semantic flags in this context.</typeparam>
public record class BinaryOperatorSemanticContext<TFlags> : SemanticContext<TFlags> where TFlags : struct, Enum
{
}
