using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using System.Collections.Immutable;

namespace RDCore.SDK.Model.AST.Statements;

/// <summary>
/// An executable statement node that represents a procedure or function call (MS-VBAL §5.4.2.1 Call
/// Statement): either the explicit <c>Call &lt;lExpression&gt;</c> form or an implicit bare-call
/// statement.
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">The document location (<c>Uri</c>+<c>Range</c>) of the bound expression.</param>
/// <param name="Callee">
/// The call target. A parenthesized call (<c>Call Foo(1, 2)</c>, or bare <c>Foo(1, 2)</c>) carries its
/// argument list as part of this expression's own tree (an <c>IndexExpressionNode</c>): for that
/// shape, <see cref="Arguments"/> is empty.
/// </param>
/// <param name="Arguments">
/// The statement's own argument list: only ever non-empty for the bare, unparenthesized form
/// (<c>Foo 1, 2</c>), which MS-VBAL grants no parenthesized <c>lExpression</c> equivalent; <c>Call</c>
/// always requires the parenthesized shape instead.
/// </param>
/// <param name="IsExplicitCall">Whether the statement used the <c>Call</c> keyword.</param>
public record class CallStatementNode(SyntaxNodeId Identity, SourceLocation SourceLocation, ExpressionNode Callee, ImmutableArray<ExpressionNode> Arguments, bool IsExplicitCall)
    : StatementNode(Identity, SourceLocation, [Callee, .. Arguments])
{
    /// <summary>
    /// What the statement calls and the arguments it gives, whether or not they are written in parentheses. They can differ from the node's own
    /// <see cref="Callee"/> and <see cref="Arguments"/>: for <c>Call Foo(1, 2)</c>, those are <c>Foo(1, 2)</c> and none, and this gives <c>Foo</c> and the two
    /// arguments, as it does for <c>Foo 1, 2</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// With <c>Call</c>, the argument list of the statement is that of the index expression it names (<strong>MS-VBAL §5.4.2.1</strong>). <c>Foo(1, 2)</c>
    /// without <c>Call</c> is a syntax error, and is read the same way.
    /// </para>
    /// <para>
    /// <c>Call Foo()</c> gives one <see cref="MissingArgumentNode"/>, which <see cref="IndexExpressionNode.IsEmptyArgumentList"/> tells from an argument.
    /// </para>
    /// </remarks>
    /// <returns>The expression that is called, and its arguments in source order.</returns>
    public (ExpressionNode Callee, ImmutableArray<ExpressionNode> Arguments) GetCall()
        => Arguments.IsDefaultOrEmpty && Callee is IndexExpressionNode index ? (index.Callee, index.Arguments) : (Callee, Arguments);
}
