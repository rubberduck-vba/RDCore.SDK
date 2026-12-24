using RDCore.SDK.Formatting;
using RDCore.SDK.Model.Source;

namespace RDCore.SDK.Model.Symbols.Completion;

// what a position of a line is in: the text of a string literal, a comment, a name in brackets (MS-VBAL §3.3.5.3 <foreign-name>), or none of them.
internal enum LinePlace
{
    Code,
    StringLiteral,
    Comment,
    BracketedName,
}

/// <summary>
/// The characters of a line, or of the physical lines of a logical line, and what each is in: what a <c>"</c>, a <c>'</c>, a <c>[</c> and a <c>(</c> start and
/// end, which is known of code that does not parse.
/// </summary>
/// <remarks>
/// A string literal and a name in brackets end with their physical line; a comment goes on in the lines it is continued on. Between the two quotes of a
/// doubled one is code (<see cref="IsInDoubledQuote"/>): the first closes the literal, and the second opens it again.
/// </remarks>
internal sealed class LineScan
{
    private const char LineEnd = '\n';

    private readonly LinePlace[] _places;
    private readonly int[] _starts;

    // the lines joined by one character each, the `_` of a continuation read as the blank it stands for: an offset is one of the text as it is written.
    private LineScan(string text, int first, int[] starts)
    {
        (Text, First, _starts) = (text, first, starts);
        _places = new LinePlace[text.Length + 1];
        for (var index = 0; index < text.Length; index++)
        {
            _places[index + 1] = After(text, index, _places[index]);
            if (_places[index] == LinePlace.Code && _places[index + 1] != LinePlace.Code)
            {
                EndStart = index;
            }
        }
    }

    /// <summary>
    /// A line, or what is written of it before a caret.
    /// </summary>
    /// <param name="line">The text of the line.</param>
    /// <returns>The scan, of a line that continues none.</returns>
    public static LineScan Of(string line) => new(line, 0, [0]);

    /// <summary>
    /// The logical line that line <paramref name="line"/> of a module is of (<strong>MS-VBAL §3.2.2</strong>).
    /// </summary>
    /// <param name="lines">The lines of the module.</param>
    /// <param name="line">The index of one of the physical lines.</param>
    /// <returns>The scan of all its physical lines.</returns>
    public static LineScan Around(string[] lines, int line)
    {
        var (first, last) = ModuleIndenter.StatementAround(lines, line);
        var starts = new int[last - first + 1];
        var text = new System.Text.StringBuilder();
        for (var index = first; index <= last; index++)
        {
            starts[index - first] = text.Length;
            text.Append(lines[index]);
            if (index < last)
            {
                text[lines[index].LastIndexOf('_') + starts[index - first]] = ' ';
                text.Append(LineEnd);
            }
        }

        return new LineScan(text.ToString(), first, starts);
    }

    /// <summary>
    /// The text: a <c>\n</c> between two physical lines, and a blank for the <c>_</c> that continues one.
    /// </summary>
    public string Text { get; }

    /// <summary>
    /// The first physical line.
    /// </summary>
    public int First { get; }

    /// <summary>
    /// The last physical line.
    /// </summary>
    public int Last => First + _starts.Length - 1;

    /// <summary>
    /// What the end of the text is in.
    /// </summary>
    public LinePlace End => _places[^1];

    /// <summary>
    /// The offset of the character that starts what the end of the text is in; of no meaning when that is code.
    /// </summary>
    public int EndStart { get; }

    /// <summary>
    /// What a caret at an offset is in.
    /// </summary>
    /// <param name="offset">The offset in <see cref="Text"/>.</param>
    /// <returns>What the text before the caret leaves it in.</returns>
    public LinePlace PlaceAt(int offset) => _places[offset];

    /// <summary>
    /// The offset of a position of the module.
    /// </summary>
    /// <param name="line">The index of the physical line in the module.</param>
    /// <param name="character">The character on it.</param>
    /// <returns>The offset in <see cref="Text"/>.</returns>
    public int OffsetOf(int line, int character) => _starts[line - First] + character;

    /// <summary>
    /// The position in the module of an offset.
    /// </summary>
    /// <param name="offset">The offset in <see cref="Text"/>.</param>
    /// <returns>The position.</returns>
    public SourcePosition PositionOf(int offset)
    {
        var line = Array.FindLastIndex(_starts, start => start <= offset);
        return new SourcePosition(First + line, offset - _starts[line]);
    }

    /// <summary>
    /// The quote that closes the string literal a caret is in, a doubled one skipped; <see langword="null"/> when nothing does on its physical line.
    /// </summary>
    /// <param name="offset">The offset of the caret, in the literal.</param>
    /// <returns>The offset of the quote.</returns>
    public int? ClosingQuoteFrom(int offset)
    {
        for (var index = offset; index < Text.Length && Text[index] != LineEnd; index++)
        {
            if (Text[index] != '"')
            {
                continue;
            }

            if (!IsQuote(index + 1))
            {
                return index;
            }

            index++;
        }

        return null;
    }

    /// <summary>
    /// Whether the character at an offset is the quote that closes a string literal.
    /// </summary>
    /// <param name="offset">The offset in <see cref="Text"/>.</param>
    /// <returns><see langword="false"/> for the quote that opens one, and for either of a doubled one.</returns>
    public bool IsClosingQuote(int offset) => IsQuote(offset) && _places[offset] == LinePlace.StringLiteral && !IsQuote(offset + 1);

    /// <summary>
    /// The offset of the quote that opens the string literal that the quote at an offset closes.
    /// </summary>
    /// <param name="closing">The offset of the quote that closes the literal.</param>
    /// <returns>The offset of the quote.</returns>
    public int OpeningQuoteOf(int closing)
    {
        var opening = closing - 1;
        while (_places[opening] != LinePlace.Code || IsSecondOfDoubled(opening))
        {
            opening--;
        }

        return opening;
    }

    /// <summary>
    /// Whether a caret at an offset is between the two quotes of a doubled one, which are one character of the text of a string literal.
    /// </summary>
    /// <param name="offset">The offset of the caret.</param>
    /// <returns><see langword="false"/> anywhere else, the end of the literal included.</returns>
    public bool IsInDoubledQuote(int offset) => IsQuote(offset) && IsSecondOfDoubled(offset);

    /// <summary>
    /// The offset of the closer of the <c>(</c>, the <c>[</c> or the <c>"</c> at an offset.
    /// </summary>
    /// <param name="opener">The offset of the character.</param>
    /// <returns>
    /// <see langword="null"/> when the character opens nothing (it is in a string literal, a comment or a name), when it has no closer, and when the closer it
    /// would have may be another opener's: a <c>(</c> around it has none, the line ends in a string literal, or a <c>[</c> is between the brackets.
    /// </returns>
    public int? CloserOf(int opener)
    {
        if (_places[opener] != LinePlace.Code)
        {
            return null;
        }

        return Text[opener] switch
        {
            '(' => ClosingParenthesisOf(opener),
            '[' => ClosingBracketOf(opener),
            '"' when _places[opener + 1] == LinePlace.StringLiteral && !IsSecondOfDoubled(opener) && _places[LineEndFrom(opener)] != LinePlace.StringLiteral
                => ClosingQuoteFrom(opener + 1),
            _ => null,
        };
    }

    private int? ClosingParenthesisOf(int opener)
    {
        var open = new Stack<int>();
        int? closer = null;
        for (var index = 0; index < Text.Length; index++)
        {
            if (_places[index] != LinePlace.Code)
            {
                continue;
            }

            if (Text[index] == '(')
            {
                open.Push(index);
            }
            else if (Text[index] == ')' && open.TryPop(out var closed) && closed == opener)
            {
                closer = index;
            }
        }

        return open.Any(other => other < opener) ? null : closer;
    }

    private int? ClosingBracketOf(int opener)
    {
        var closer = Text.IndexOf(']', opener);
        return closer >= 0 && closer < LineEndFrom(opener) && Text.IndexOf('[', opener + 1, closer - opener - 1) < 0 ? closer : null;
    }

    private int LineEndFrom(int offset) => Text.IndexOf(LineEnd, offset) is var end and >= 0 ? end : Text.Length;

    private bool IsQuote(int offset) => offset < Text.Length && Text[offset] == '"';

    private bool IsSecondOfDoubled(int offset) => offset > 0 && IsQuote(offset - 1) && _places[offset - 1] == LinePlace.StringLiteral;

    private static LinePlace After(string text, int index, LinePlace place) => (place, text[index]) switch
    {
        (LinePlace.Comment, _) => LinePlace.Comment,
        (_, LineEnd) => LinePlace.Code,
        (LinePlace.StringLiteral, '"') or (LinePlace.BracketedName, ']') => LinePlace.Code,
        (LinePlace.Code, '"') => LinePlace.StringLiteral,
        (LinePlace.Code, '[') => LinePlace.BracketedName,
        (LinePlace.Code, '\'') => LinePlace.Comment,
        (LinePlace.Code, _) when CompletionSite.IsRemAt(text, index) => LinePlace.Comment,
        _ => place,
    };
}
