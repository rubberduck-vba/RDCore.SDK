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
/// <remarks>
/// The node also says where its names are written (<see cref="NameRange"/>, <see cref="QualifierRanges"/>, <see cref="FixedLengthRange"/>). Each is
/// <see langword="null"/> when the place is not known, as in a tree of a parser that does not give it: refuse an edit of the name then, or ask about it. The
/// place cannot be worked out from the clause's own range and text: a half-typed clause can end after its type (<c>As Foo *</c>), and
/// <see cref="TypeName"/> leaves out the brackets of <c>[Long]</c>.
/// </remarks>
public record class AsTypeExpressionNode(
    SyntaxNodeId Identity, SourceLocation SourceLocation, string TypeName, string? QualifierName = default, bool AsAutoObject = false, bool IsArrayDef = false,
    string? FixedLength = default)
    : ExpressionNode(Identity, SourceLocation, [])
{
    // every declaration has a clause, and its tree stays in memory: the range of a name written on one line is packed in six bytes, which take the padding
    // after the two flags, and only a clause with more to say has an object for it. A name has one form only, so equal ranges are equal fields.
    private const int CharacterBits = 12;

    private readonly uint _nameStart; // the line, then the character in the low CharacterBits.
    private readonly ushort _nameLength; // 0 when the range is not packed: it is in _places, or not known.
    private readonly WrittenPlaces? _places;

    /// <summary>
    /// Where the <see cref="TypeName"/> is written, without its qualifier, and with its brackets when it is written in them: <c>Point</c> of
    /// <c>As Shapes.Point</c>, <c>[Some Class]</c> of <c>As [My Lib].[Some Class]</c>; <see langword="null"/> when it is not known.
    /// </summary>
    /// <remarks>
    /// The range can be longer than <see cref="TypeName"/>, which is <c>Long</c> for <c>As [Long]</c>.
    /// </remarks>
    public SourceRange? NameRange
    {
        get => _nameLength == 0 ? _places?.Name : Unpacked(_nameStart, _nameLength);
        init
        {
            (_nameStart, _nameLength) = Packed(value);
            _places = WrittenPlaces.Of(_nameLength == 0 ? value : null, _places?.Qualifier, _places?.FixedLength);
        }
    }

    /// <summary>
    /// Where each part of the <see cref="QualifierName"/> is written, in the order they are written, each with its brackets when it is written in them:
    /// <c>Proof</c> and <c>Shapes</c> of <c>As Proof.Shapes.Point</c>.
    /// </summary>
    /// <value>
    /// One range for each part, never an empty list; <see langword="null"/> when the type has no qualifier, or when the place of any part is not known.
    /// A <see cref="QualifierName"/> without ranges is one whose places are not known.
    /// </value>
    public IReadOnlyList<SourceRange>? QualifierRanges
    {
        get => _places?.Qualifier;
        init => _places = WrittenPlaces.Of(_places?.Name, value is { Count: > 0 } ? [.. value] : null, _places?.FixedLength);
    }

    /// <summary>
    /// Where the constant that <see cref="FixedLength"/> names is written, with its brackets when it is written in them: <c>Size</c> of
    /// <c>As String * Size</c>.
    /// </summary>
    /// <value>
    /// <see langword="null"/> when there is no length, when the length is a number, or when the place is not known. A <see cref="FixedLength"/> that is a
    /// name and has no range is one whose place is not known.
    /// </value>
    public SourceRange? FixedLengthRange
    {
        get => _places?.FixedLength;
        init => _places = WrittenPlaces.Of(_places?.Name, _places?.Qualifier, value);
    }

    // no length when the range does not pack: it is of several lines or of no character, or its line, character or length is past any that VBA has.
    private static (uint Start, ushort Length) Packed(SourceRange? range)
        => range is { Start: { Line: >= 0 and < 1 << (32 - CharacterBits), Character: >= 0 and < 1 << CharacterBits } start, End: var end }
            && end.Line == start.Line && end.Character > start.Character && end.Character - start.Character <= ushort.MaxValue
                ? (((uint)start.Line << CharacterBits) | (uint)start.Character, (ushort)(end.Character - start.Character))
                : default;

    private static SourceRange Unpacked(uint start, ushort length)
    {
        var line = (int)(start >> CharacterBits);
        var character = (int)(start & ((1 << CharacterBits) - 1));
        return new(line, character, line, character + length);
    }

    // what few clauses have: a qualifier, a named length, or a name whose range does not pack.
    private sealed record class WrittenPlaces(SourceRange? Name, IReadOnlyList<SourceRange>? Qualifier, SourceRange? FixedLength)
    {
        public static WrittenPlaces? Of(SourceRange? name, IReadOnlyList<SourceRange>? qualifier, SourceRange? fixedLength)
            => name is null && qualifier is null && fixedLength is null ? null : new(name, qualifier, fixedLength);

        // a list is equal to itself only: two clauses written the same have lists of the same ranges.
        public bool Equals(WrittenPlaces? other)
            => other is not null && Name == other.Name && FixedLength == other.FixedLength
                && (Qualifier ?? []).SequenceEqual(other.Qualifier ?? []);

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(Name);
            hash.Add(FixedLength);
            foreach (var part in Qualifier ?? [])
            {
                hash.Add(part);
            }

            return hash.ToHashCode();
        }
    }
}
