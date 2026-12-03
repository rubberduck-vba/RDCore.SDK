using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.Source;
using System.Text.Json.Serialization;

namespace RDCore.SDK.Model.AST.Directives;

/// <summary>
/// Represents an <c>Implements</c> directive.
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">Where the node is written: its document <c>Uri</c> and <c>Range</c>.</param>
/// <param name="NameExpression">The name of the implemented interface, as it is written; <see langword="null"/> when the directive names none.</param>
public record class ImplementsDirectiveNode(SyntaxNodeId Identity, SourceLocation SourceLocation, SyntaxNode? NameExpression = null)
    : DirectiveNode(Identity, SourceLocation, NameExpression is null ? [] : [NameExpression])
{
    /// <summary>
    /// The name expression resolving the implemented interface, or <c>null</c> for a half-typed
    /// <c>Implements</c> with no name yet.
    /// </summary>
    [JsonIgnore]
    public SyntaxNode? NameExpression => Children.Length == 1 ? Children[0] : null;
}
