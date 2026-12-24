using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.Source;
using System.Collections.Immutable;

namespace RDCore.SDK.Model.AST.Declarations;

/// <summary>
/// An AST node representing a member of a module.
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">Where the node is written: its document <c>Uri</c> and <c>Range</c>.</param>
/// <param name="Children">An immutable array containing all AST nodes of this module.</param>
/// <param name="Name">The declared identifier name of the member.</param>
/// <param name="MemberKind">Specifies the kind of member.</param>
/// <param name="AccessModifier">An access modifier, if one was supplied.</param>
/// <param name="IsStatic">
/// <c>true</c> when the procedure is declared with the <c>Static</c> keyword (<strong>MS-VBAL §5.3.1.2</strong>): every local variable of it then has module
/// extent, as if each were declared <c>Static</c>. Only a <c>Sub</c>, a <c>Function</c> or a property can be.
/// </param>
/// <param name="TypeHint">
/// The <em>type hint</em> the name is written with, if any (<c>Function Name$()</c>): the declared type of what a function or a property getter returns, written
/// in place of an <c>As</c> clause. Only a member that returns a value can have one.
/// </param>
/// <param name="NameRange">Where the name is written, with its type-declaration character; <see langword="null"/> when it is not known.</param>
public record class MemberDeclarationNode(SyntaxNodeId Identity, SourceLocation SourceLocation, ImmutableArray<SyntaxNode> Children, string Name, MemberKind MemberKind, AccessModifier AccessModifier = AccessModifier.Implicit, bool IsStatic = false, string? TypeHint = null, SourceRange? NameRange = null)
    : SyntaxNode(Identity, SourceLocation, Children)
{
    /// <summary>
    /// The other headers of a procedure whose header is written once in each branch of a <c>#If</c> block, around one body (<strong>MS-VBAL §3.4</strong>):
    /// <c>#If VBA7 Then</c> / <c>Private Function F(p As LongPtr) As LongPtr</c> / <c>#Else</c> / <c>Private Function F(p As Long) As Long</c> /
    /// <c>#End If</c>, then the body and one <c>End Function</c>. Empty for a procedure that has one header.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The parse is of every branch, whatever the constants evaluate to: this node is the procedure as its header in one branch declares it, the one whose
    /// kind its closing statement is of, and each alternative is a header of another branch, with its own access, kind, name, parameters and type, at its
    /// own location. Which one is compiled is decided where the constants are known: <see cref="ModuleNodeExtensions.WithLiveHeaders"/> then makes this
    /// node the procedure as its live header declares it, and the header the parser chose one of the alternatives.
    /// </para>
    /// <para>
    /// An alternative has no body: the statements written in its branch after its header are in <see cref="SyntaxNode.Children"/>, in source order, with the
    /// rest of the body, and are compiled when its branch is (<see cref="WithEachHeader"/>). Nor has it an <c>End</c> of its own: its <see cref="EndRange"/>
    /// is <see langword="null"/>, the statement that closes the procedure being this node's.
    /// </para>
    /// <para>
    /// <see cref="SyntaxNodeWalk.ChildNodes"/> does not walk the alternatives, which declare the same procedure; <see cref="SyntaxNodeWalk.WrittenChildNodes"/>
    /// walks each where it is written, for what reads the names written in the source.
    /// </para>
    /// </remarks>
    public ImmutableArray<MemberDeclarationNode> HeaderAlternatives { get; init; } = [];

    /// <summary>
    /// Where the parameter list of the header is written, from its <c>(</c> through its <c>)</c>; <see langword="null"/> when the header has none
    /// (<c>Sub Main</c>), or when it is not known.
    /// </summary>
    /// <remarks>
    /// Its end is the end of the <c>)</c>, which is where an <c>As</c> clause written after the list begins to be written: a fix that declares what a function
    /// returns writes it there.
    /// </remarks>
    public SourceRange? ParameterListRange { get; init; }

    /// <summary>
    /// Where the <see cref="TypeHint"/> is written, at the end of the name (the <c>$</c> of <c>Function Name$()</c>); <see langword="null"/> when the name
    /// is written without one, or when it is not known.
    /// </summary>
    public SourceRange? TypeHintRange { get; init; }

    /// <summary>
    /// Where the statement that closes the procedure is written: its <c>End Sub</c>, <c>End Function</c> or <c>End Property</c>; <see langword="null"/>
    /// for a member that is not a procedure, for a procedure written without one, for a <see cref="HeaderAlternatives">header alternative</see>, or when it
    /// is not known.
    /// </summary>
    /// <remarks>
    /// The range of the member runs through the <c>Attribute</c> lines written after this statement, which belong to the procedure: this is where its body
    /// ends.
    /// </remarks>
    public SourceRange? EndRange { get; init; }

    /// <summary>
    /// What the header declares, of <see cref="SyntaxNode.Children"/>: the parameters and the <c>As</c> clause, which come before the body.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<SyntaxNode> HeaderChildren => Children.TakeWhile(IsOfTheHeader);

    /// <summary>
    /// The procedure as each of its headers declares it: this node, then each <see cref="HeaderAlternatives">alternative</see> with this node's body.
    /// </summary>
    public IEnumerable<MemberDeclarationNode> WithEachHeader()
    {
        yield return this;
        if (HeaderAlternatives.IsDefaultOrEmpty)
        {
            yield break;
        }

        var body = Body();
        foreach (var alternative in HeaderAlternatives)
        {
            yield return WithHeaderOf(alternative, body);
        }
    }

    // the procedure with the header of one of its alternatives as its own; the header it had is one of the alternatives, its range through branchEnd.
    internal MemberDeclarationNode WithOwnHeader(MemberDeclarationNode alternative, SourcePosition branchEnd)
    {
        var former = this with
        {
            SourceLocation = SourceLocation with { Range = new SourceRange(SourceLocation.Range.Start, branchEnd) },
            Children = [.. HeaderChildren],
            HeaderAlternatives = [],
            EndRange = null,
        };

        return WithHeaderOf(alternative, Body()) with
        {
            SourceLocation = SourceLocation with { Range = new SourceRange(alternative.SourceLocation.Range.Start, SourceLocation.Range.End) },
            HeaderAlternatives =
            [
                .. HeaderAlternatives.Where(other => !ReferenceEquals(other, alternative)).Append(former).OrderBy(other => other.SourceLocation.Range.Start),
            ],
        };
    }

    private MemberDeclarationNode WithHeaderOf(MemberDeclarationNode alternative, ImmutableArray<SyntaxNode> body)
        => alternative with { Children = [.. alternative.HeaderChildren, .. body], HeaderAlternatives = [], EndRange = EndRange };

    private ImmutableArray<SyntaxNode> Body() => [.. Children.SkipWhile(IsOfTheHeader)];

    private static bool IsOfTheHeader(SyntaxNode child) => child is ParameterDeclarationNode or Expressions.AsTypeExpressionNode;
}
/// <summary>
/// 
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">Where the node is written: its document <c>Uri</c> and <c>Range</c>.</param>
/// <param name="Children">An immutable array containing all AST nodes of this module.</param>
/// <param name="Name">The declared identifier name of the member.</param>
/// <param name="Library">The external library.</param>
/// <param name="IsPtrSafe">An indicator that is <c>true</c> when the declaration includes a <c>PtrSafe</c> token.</param>
/// <param name="MemberKind">Specifies the kind of member.</param>
/// <param name="Alias">The declared alias of the external member, if provided.</param>
/// <param name="AccessModifier">An access modifier, if one was supplied.</param>
/// <param name="TypeHint">The <em>type hint</em> the name is written with, if any (<c>Declare Function Name$ Lib "lib"</c>).</param>
/// <param name="NameRange">Where the name is written, with its type-declaration character; <see langword="null"/> when it is not known.</param>
public record class ExternalMemberDeclarationNode(SyntaxNodeId Identity, SourceLocation SourceLocation, ImmutableArray<SyntaxNode> Children, string Name = "", string Library = "", bool IsPtrSafe = false, MemberKind MemberKind = MemberKind.ExternalProcedure, string? Alias = default, AccessModifier AccessModifier = AccessModifier.Implicit, string? TypeHint = null, SourceRange? NameRange = null)
    : MemberDeclarationNode(Identity, SourceLocation, Children, Name, MemberKind, AccessModifier, TypeHint: TypeHint, NameRange: NameRange);
