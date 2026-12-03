using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.Source;
using System.Collections.Immutable;

namespace RDCore.SDK.Model.AST.Declarations;

/// <summary>
/// An AST node representing a parameter (child of a member node).
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">The source location of this module; the <c>SourceRange</c> is invalid.</param>
/// <param name="Name">The declared identifier name of the member.</param>
/// <param name="ParameterKind">The kind (ByRef/ByVal) of parameter.</param>
/// <param name="IsOptional">An indicator that is <c>true</c> if the parameter is optional.</param>
/// <param name="IsParamArray">An indicator that is <c>true</c> if the parameter is a parameter array.</param>
/// <param name="Children">The nodes the declaration is made of, among them its <c>As</c> clause.</param>
/// <param name="IsArray">
/// An indicator that is <c>true</c> if the parameter is an array, which the parentheses after its name say:
/// <c>Items() As Long</c> (<strong>MS-VBAL §5.3.1.5</strong>). What the parameter is an array <em>of</em> is its <c>As</c> clause's.
/// </param>
/// <param name="TypeHint">The <em>type hint</em> the name is written with, if any (<c>Name$</c>), in place of an <c>As</c> clause.</param>
/// <param name="IsByRefIgnored">
/// <c>true</c> when <c>ByRef</c> is written on the value parameter of a <c>Property Let</c> or <c>Property Set</c> (<strong>MS-VBAL §5.3.1.7</strong>), where it has no effect:
/// the parameter is passed by value whatever is written, so its <see cref="ParameterKind"/> is <see cref="ParameterKind.ImplicitByVal"/>, and this is what
/// remembers that the keyword is there.
/// </param>
/// <param name="NameRange">Where the name is written, with its type-declaration character; <see langword="null"/> when it is not known.</param>
/// <remarks>
/// The keywords before the name are each at a range of their own (<see cref="OptionalRange"/>, <see cref="PassingRange"/>, <see cref="ParamArrayRange"/>),
/// which is where a fix that removes or writes one of them places its edit, without counting the blanks between them.
/// </remarks>
public record class ParameterDeclarationNode(
    SyntaxNodeId Identity, SourceLocation SourceLocation, string Name, ParameterKind ParameterKind = ParameterKind.ImplicitByRef, bool IsOptional = false,
    bool IsParamArray = false, ImmutableArray<SyntaxNode> Children = default, bool IsArray = false, string? TypeHint = null, bool IsByRefIgnored = false,
    SourceRange? NameRange = null)
    : SyntaxNode(Identity, SourceLocation, Children)
{
    /// <summary>
    /// Where the <c>Optional</c> keyword is written; <see langword="null"/> when it is not, or when it is not known.
    /// </summary>
    public SourceRange? OptionalRange { get; init; }

    /// <summary>
    /// Where the <c>ByVal</c> or <c>ByRef</c> keyword is written, whichever <see cref="ParameterKind"/> says is; <see langword="null"/> when neither is,
    /// or when it is not known.
    /// </summary>
    public SourceRange? PassingRange { get; init; }

    /// <summary>
    /// Where the <c>ParamArray</c> keyword is written; <see langword="null"/> when it is not, or when it is not known.
    /// </summary>
    public SourceRange? ParamArrayRange { get; init; }

    /// <summary>
    /// Where the <see cref="TypeHint"/> is written, at the end of the name (the <c>$</c> of <c>ByVal Name$</c>); <see langword="null"/> when the name is
    /// written without one, or when it is not known.
    /// </summary>
    public SourceRange? TypeHintRange { get; init; }
}
