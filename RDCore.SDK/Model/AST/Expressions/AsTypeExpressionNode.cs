using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.AST.Abstract;

namespace RDCore.SDK.Model.AST.Expressions;

/// <summary>
/// The <c>As &lt;Type&gt;</c> clause of a declaration, an <c>ExpressionNode</c> with static semantics that resolve the declared <c>VBType</c>.
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">The document location (<c>Uri</c>+<c>Range</c>) of the bound expression.</param>
/// <param name="TypeName">The <em>name value</em> of the <c>As &lt;Type&gt;</c> clause.</param>
/// <param name="QualifierName">The qualifying module or library name, if present.</param>
/// <param name="AsAutoObject"><c>true</c> if the expression includes a <c>New</c> token, declaring an <em>auto-object</em>.</param>
/// <param name="IsArrayDef"><c>true</c> if the expression is an array definition.</param>
/// <param name="FixedLength">
/// The length of a fixed-length <c>String * n</c> as written: a number, or the name of a constant (<strong>MS-VBAL §5.2.3.1.4</strong>, <c>&lt;string-length&gt;</c>);
/// <c>null</c> when there is none.
/// </param>
public record class AsTypeExpressionNode(
    SyntaxNodeId Identity, SourceLocation SourceLocation, string TypeName, string? QualifierName = default, bool AsAutoObject = false, bool IsArrayDef = false,
    string? FixedLength = default)
    : ExpressionNode(Identity, SourceLocation, []);
