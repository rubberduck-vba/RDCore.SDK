using RDCore.SDK.Model.Source;
using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace RDCore.SDK.Model.AST.Abstract;


/// <summary>
/// A <see cref="SyntaxNode"/> representing a <em>module directive</em>, which is module metadata that is neither typed, nor executable.
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">The document location (<c>Uri</c>+<c>Range</c>) of the bound expression.</param>
/// <param name="Children">The child nodes of the directive.</param>
public abstract record class DirectiveNode(SyntaxNodeId Identity, SourceLocation SourceLocation, ImmutableArray<SyntaxNode> Children) 
    : SyntaxNode(Identity, SourceLocation, Children)
{
    /// <summary>
    /// Whether the module directive is written in a branch of an <c>#If</c> block that is not live, and so is not part of the module
    /// (<strong>MS-VBAL §3.4</strong>).
    /// </summary>
    /// <remarks>
    /// The parser never sets it: whoever chooses a module's parse does, once it knows the dead branches
    /// (<see cref="Declarations.ModuleNodeExtensions.WithExcludedDirectives"/>). Only a directive that is a direct child of its module is ever marked.
    /// The readers of <c>Option</c> and <c>Def&lt;Type&gt;</c> directives and of the interfaces that <c>Implements</c> directives name skip a marked
    /// one, but for <see cref="Declarations.ModuleNodeExtensions.GetExcludedImplementedInterfaceNames"/> and
    /// <see cref="Declarations.ModuleNodeExtensions.GetExcludedImplementedInterfaceLocations"/>, which read only the marked ones; the readers of
    /// <c>Attribute</c> directives do not skip it.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsExcluded { get; init; }
}

/// <summary>
/// A <em>syntax node</em> representing a <em>line label directive</em>, which is procedure metadata that defines a named symbol for various jump targets.
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">The document location (<c>Uri</c>+<c>Range</c>) of the bound expression.</param>
/// <param name="Name">
/// The label name, without the square brackets of a bracketed name (<see cref="IsBracketed"/>): <c>Try Again</c> for <c>[Try Again]:</c>, the name a
/// <c>GoTo [Try Again]</c> names (<see cref="Expressions.SimpleNameExpressionNode.IdentifierName"/>).
/// </param>
public record class LineLabelNode(SyntaxNodeId Identity, SourceLocation SourceLocation, string Name)
    : DirectiveNode(Identity, SourceLocation, [])
{
    /// <summary>
    /// Whether the name is written in square brackets (<c>[Try Again]:</c>), as <see cref="Expressions.SimpleNameExpressionNode.IsBracketed"/> says of a name
    /// in an expression.
    /// </summary>
    public bool IsBracketed { get; init; }

    /// <summary>
    /// Where the label's name is written, without the colon that ends the label and with the square brackets of a bracketed name (<c>[Try Again]:</c>):
    /// what a rename of the label replaces. <see langword="null"/> for a line number (<see cref="LineNumberNode"/>), which is a number and not a name, and
    /// when it is not known.
    /// </summary>
    public SourceRange? NameRange { get; init; }
}
/// <summary>
/// A <em>line label directive</em> that represents a line number, which is procedure metadata that defines a named symbol for various jump targets.
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">The document location (<c>Uri</c>+<c>Range</c>) of the bound expression.</param>
/// <param name="Number">The label name.</param>
/// <remarks>
/// The string representation of the number is the label name.
/// </remarks>
public record class LineNumberNode(SyntaxNodeId Identity, SourceLocation SourceLocation, int Number)
    : LineLabelNode(Identity, SourceLocation, Number.ToString());