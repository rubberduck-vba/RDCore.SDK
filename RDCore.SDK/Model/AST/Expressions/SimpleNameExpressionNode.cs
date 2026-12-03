using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.AST.Abstract;

namespace RDCore.SDK.Model.AST.Expressions;

/// <summary>
/// <strong>MS-VBAL 5.6.10 Simple Name Expression</strong><br/>
/// A <see cref="ExpressionNode"/> that statically resolves an expression consisting of a single identifier without any <em>qualifiers</em> or <em>arguments</em>.
/// </summary>
/// <remarks>
/// It is also the name of a member, after the dot of a member access.
/// <para>
/// 👉 The <em>type-declaration character</em> a name is written with is part of what was written, and of what it means: <c>Environ$</c> is not <c>Environ</c>. They are
/// two members of the library with two signatures (a <c>String</c> and a <c>Variant</c>), and a name that lost its <c>$</c> on the way to being resolved would be
/// given the type of the one it is not. See <see cref="Runtime.Abstract.Execution.SymbolResolverNameExtensions"/>.
/// </para>
/// </remarks>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">The document location (<c>Uri</c>+<c>Range</c>) of the bound expression.</param>
/// <param name="IdentifierName">The parsed <em>identifier name</em>, without its type-declaration character.</param>
/// <param name="TypeHint">The type-declaration character the name is written with (<c>%</c>, <c>&amp;</c>, <c>^</c>, <c>!</c>, <c>#</c>, <c>@</c> or <c>$</c>), or <see langword="null"/> when it is written with none.</param>
/// <param name="IsBracketed">
/// <see langword="true"/> when the name is written in square brackets, a <em>foreign name</em> (<strong>MS-VBAL §3.3.5.3</strong>): <c>[A1]</c>, <c>[My Field]</c>,
/// the member of <c>x.[My Field]</c>. <see cref="IdentifierName"/> is the name without the brackets, which are how it is written and not part of it.
/// </param>
public sealed record class SimpleNameExpressionNode(
    SyntaxNodeId Identity, SourceLocation SourceLocation, string IdentifierName, string? TypeHint = null, bool IsBracketed = false)
    : ExpressionNode(Identity, SourceLocation, [])
{
    /// <summary>
    /// The name as it was written: the identifier name followed by its type-declaration character, if it has one. The brackets of a foreign name
    /// (<see cref="IsBracketed"/>) are not part of it.
    /// </summary>
    public string WrittenName => IdentifierName + TypeHint;

    /// <summary>
    /// The number of arguments of the index expression whose l-expression this name is (<strong>MS-VBAL §5.6.13</strong>): <c>2</c> for <c>Left</c> in
    /// <c>Left(s, 2)</c>. <see langword="null"/> for a name that is the l-expression of no index expression.
    /// </summary>
    /// <remarks>
    /// Set where the index expression is made, by the parser. <strong>MS-VBAL §5.6.10</strong> binds the name <c>Left</c> by it:
    /// <c>Left(s, 2)</c> passes over a <c>Left</c> that takes no argument
    /// (<see cref="Runtime.Abstract.Execution.SymbolResolverNameExtensions.ResolveValue"/>).
    /// </remarks>
    public int? IndexArgumentCount { get; init; }
}
