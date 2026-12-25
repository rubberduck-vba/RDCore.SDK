using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.Source;
using System.Collections.Immutable;

namespace RDCore.SDK.Model.AST.Expressions;

/// <summary>
/// <strong>MS-VBAL 5.6.13</strong> <c>index-expression</c> (<c>callee(arguments)</c>): represents
/// both a procedure/function call and array/collection indexing; which one it is is a semantic
/// question the resolver answers from the callee's declared kind, not something this node encodes.
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">Where the node is written: its document <c>Uri</c> and <c>Range</c>.</param>
/// <param name="Callee">The expression being called or indexed.</param>
/// <param name="Arguments">
/// The argument list, in source order. Each element is a bare expression for a positional argument,
/// or a <see cref="NamedArgumentNode"/>, <see cref="MissingArgumentNode"/>, or
/// <see cref="AddressOfExpressionNode"/> for the other <strong>MS-VBAL 5.6.13.1</strong> argument
/// forms.
/// </param>
public sealed record class IndexExpressionNode(
    SyntaxNodeId Identity, SourceLocation SourceLocation, ExpressionNode Callee, ImmutableArray<ExpressionNode> Arguments)
    : ExpressionNode(Identity, SourceLocation, [Callee, .. Arguments])
{
    /// <summary>
    /// Whether <paramref name="arguments"/> is an empty argument list (<strong>MS-VBAL 5.6.13.1</strong>): no argument at all, or the parentheses of <c>F()</c>,
    /// which the parser reads as one <see cref="MissingArgumentNode"/>.
    /// </summary>
    /// <param name="arguments">The arguments of an index expression, or of a call statement.</param>
    /// <returns><see langword="true"/> when nothing is passed: <c>F</c>, <c>F()</c>; <see langword="false"/> for <c>F(1)</c> or <c>F(, 2)</c>.</returns>
    public static bool IsEmptyArgumentList(ImmutableArray<ExpressionNode> arguments) => arguments.IsDefaultOrEmpty || arguments is [MissingArgumentNode];

    /// <summary>
    /// The expression an argument list gives a parameter: the argument with its name, or else the one at its position (<strong>MS-VBAL §5.3.1.11</strong>,
    /// <strong>§5.6.13.1</strong>).
    /// </summary>
    /// <param name="arguments">The arguments of an index expression, or of a call statement.</param>
    /// <param name="position">The position of the parameter, from 0. With a negative one, only an argument with its name is found.</param>
    /// <param name="name">The name of the parameter, in any case.</param>
    /// <returns>
    /// The expression; <see langword="null"/> when the list has no argument for the parameter, or leaves it out (<c>F(, 2)</c>). For an argument written
    /// <c>ByVal x</c>, it is <c>x</c>: the keyword is only in <paramref name="arguments"/>.
    /// </returns>
    /// <remarks>
    /// The list is not checked against the parameters of the procedure. For a parameter array, the expression is that of its first element only.
    /// </remarks>
    public static ExpressionNode? ArgumentFor(ImmutableArray<ExpressionNode> arguments, int position, string name)
    {
        if (arguments.IsDefaultOrEmpty)
        {
            return null;
        }

        var argument = arguments.OfType<NamedArgumentNode>().FirstOrDefault(named => string.Equals(named.Name, name, StringComparison.OrdinalIgnoreCase))?.Value
            ?? (position >= 0 && position < arguments.Length && arguments[position] is not (NamedArgumentNode or MissingArgumentNode)
                ? arguments[position]
                : null);
        return argument is ByValArgumentExpressionNode byVal ? byVal.Operand : argument;
    }
}

/// <summary>
/// <strong>MS-VBAL 5.6.13.1</strong> a named argument (<c>name:=value</c>) in an
/// <see cref="IndexExpressionNode"/>'s argument list.
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">Where the node is written: its document <c>Uri</c> and <c>Range</c>.</param>
/// <param name="Name">The parameter name.</param>
/// <param name="Value">The argument's value.</param>
public sealed record class NamedArgumentNode(SyntaxNodeId Identity, SourceLocation SourceLocation, string Name, ExpressionNode Value)
    : ExpressionNode(Identity, SourceLocation, [Value]);

/// <summary>
/// <strong>MS-VBAL 5.6.13.1</strong> a skipped positional argument (e.g. the middle position in
/// <c>Foo(1, , 3)</c>) in an <see cref="IndexExpressionNode"/>'s argument list: a placeholder that
/// preserves the position for binding against the callee's parameter list, not a value-producing
/// expression.
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">Where the node is written: its document <c>Uri</c> and <c>Range</c>.</param>
public sealed record class MissingArgumentNode(SyntaxNodeId Identity, SourceLocation SourceLocation)
    : ExpressionNode(Identity, SourceLocation, []);

/// <summary>
/// <strong>MS-VBAL 5.6.16.8</strong> an <c>AddressOf</c> expression: legal only as an
/// <see cref="IndexExpressionNode"/> argument, yielding a procedure pointer rather than evaluating a
/// call.
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">Where the node is written: its document <c>Uri</c> and <c>Range</c>.</param>
/// <param name="Target">The procedure or function being referenced.</param>
public sealed record class AddressOfExpressionNode(SyntaxNodeId Identity, SourceLocation SourceLocation, ExpressionNode Target)
    : ExpressionNode(Identity, SourceLocation, [Target]);

/// <summary>
/// <strong>MS-VBAL 5.6.13.1</strong> an argument written with the <c>ByVal</c> keyword
/// (<c>argument-expression = ["byval"] expression</c>), which flags that one argument as being passed by value whatever
/// the mechanism its parameter declares.
/// </summary>
/// <remarks>
/// The keyword is valid only in the argument list of an invocation of an external procedure: anywhere else the
/// argument list is invalid. That is something only the callee can say, so the node keeps the keyword in the tree, for
/// whatever is able to say it. An argument written this way is a value bound to nothing, which is what there being
/// nothing to alias means: it is never aliased to a <c>ByRef</c> parameter.
/// </remarks>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">Where the node is written: its document <c>Uri</c> and <c>Range</c>.</param>
/// <param name="Operand">The argument's expression.</param>
public sealed record class ByValArgumentExpressionNode(SyntaxNodeId Identity, SourceLocation SourceLocation, ExpressionNode Operand)
    : ExpressionNode(Identity, SourceLocation, [Operand]);
