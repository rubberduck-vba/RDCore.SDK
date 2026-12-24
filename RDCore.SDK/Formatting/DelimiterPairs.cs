using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Completion;
using RDCore.SDK.Platform.Protocol;

namespace RDCore.SDK.Formatting;

/// <summary>
/// What a key that writes or deletes a <c>(</c>, a <c>[</c> or a <c>"</c> leaves to do to the one it is paired with, once the text has the key's own effect.
/// </summary>
internal static class DelimiterPairs
{
    /// <summary>
    /// The edit that follows the deletion of an opener: the string literal it opened joined to the one on the line above, or its closer deleted. A line that
    /// had nothing but the closer goes with it, and with its line continuation.
    /// </summary>
    /// <param name="lines">The lines of the text, without the opener.</param>
    /// <param name="caret">Where the opener was.</param>
    /// <param name="opener">The character that was deleted.</param>
    /// <param name="joins">Whether a string literal is joined to the one it was split from.</param>
    /// <returns>
    /// The edit; <see langword="null"/> when the character opened nothing, when it has no closer that is surely its own, and when the two string literals made
    /// one would be another value.
    /// </returns>
    public static RefactorTextEdit? WithoutOpener(string[] lines, SourcePosition caret, char opener, bool joins)
    {
        string[] before = [.. lines];
        before[caret.Line] = lines[caret.Line].Insert(caret.Character, opener.ToString());
        var scan = LineScan.Around(before, caret.Line);
        var opening = scan.OffsetOf(caret.Line, caret.Character);
        if (scan.CloserOf(opening) is not { } closing)
        {
            return null;
        }

        if (joins && opener == '"' && StringLineBreak.SplitBefore(scan, opening) is { } split)
        {
            return StringLineBreak.AreOneText(scan, split, opening) ? Deleted(scan.PositionOf(split), caret) : null;
        }

        var closer = scan.PositionOf(closing);
        if (closer.Line == caret.Line)
        {
            return Deleted(closer with { Character = closer.Character - 1 }, closer);
        }

        var rest = lines[closer.Line].Remove(closer.Character, 1).Trim(Blanks.Characters);
        if (rest.Length == 0)
        {
            var above = closer.Line - 1;
            var end = WithoutContinuation(lines[above]);
            return Deleted(new SourcePosition(above, above == caret.Line ? Math.Max(end, caret.Character) : end),
                new SourcePosition(closer.Line, lines[closer.Line].Length));
        }

        return rest == "_" && closer.Line < scan.Last
            ? Deleted(new SourcePosition(closer.Line, 0), new SourcePosition(closer.Line + 1, 0))
            : Deleted(closer, closer with { Character = closer.Character + 1 });
    }

    /// <summary>
    /// The edits that follow two quotes written around a text: each quote in it doubled, so that the value of the string literal is the text; and the two
    /// quotes doubled as well when the text was in a string literal already.
    /// </summary>
    /// <remarks>
    /// The second quote of a doubled one is written on the side that is in the text, at its start as at its end: a selection of the text is still one of it.
    /// </remarks>
    /// <param name="lines">The lines of the text, the two quotes in it.</param>
    /// <param name="range">The text between the two.</param>
    /// <returns>The edits, in the order of the text; <see langword="null"/> when there is nothing to double, or the text is of more than one line.</returns>
    public static IReadOnlyList<RefactorTextEdit>? Wrapped(string[] lines, SourceRange range)
    {
        var (line, start, end) = (range.Start.Line, range.Start.Character, range.End.Character);
        var text = lines[line];
        if (range.End.Line != line || start < 1 || end <= start || end >= text.Length || text[start - 1] != '"' || text[end] != '"')
        {
            return null;
        }

        string[] before = [.. lines];
        before[line] = text.Remove(end, 1).Remove(start - 1, 1);
        var scan = LineScan.Around(before, line);
        var from = scan.PlaceAt(scan.OffsetOf(line, start - 1));
        var isInLiteral = from == LinePlace.StringLiteral;
        if (from != LinePlace.Code && !(isInLiteral && scan.PlaceAt(scan.OffsetOf(line, end - 1)) == LinePlace.StringLiteral))
        {
            return null;
        }

        var edits = new List<RefactorTextEdit>();
        void Double(int at) => edits.Add(new RefactorTextEdit { Range = new SourceRange(line, at, line, at), NewText = "\"" });
        if (isInLiteral)
        {
            Double(start - 1);
        }

        for (var index = start; index < end; index++)
        {
            if (text[index] == '"')
            {
                Double(index == start ? index + 1 : index);
            }
        }

        if (isInLiteral)
        {
            Double(end + 1);
        }

        return edits.Count > 0 ? edits : null;
    }

    /// <summary>
    /// The quote that closed a string literal, when one was typed right before it after a backslash: an editor that reads the backslash as an escape does not
    /// type over the closing quote there, as it does elsewhere.
    /// </summary>
    /// <param name="lines">The lines of the text, the typed quote in it.</param>
    /// <param name="caret">The caret, after the typed quote.</param>
    /// <returns>The range of the quote that is one too many; <see langword="null"/> when there is none.</returns>
    public static SourceRange? ExtraQuote(string[] lines, SourcePosition caret)
    {
        var (line, at) = (caret.Line, caret.Character);
        var text = lines[line];
        if (at < 2 || at >= text.Length || text[at - 2] != '\\' || text[at - 1] != '"' || text[at] != '"')
        {
            return null;
        }

        string[] before = [.. lines];
        before[line] = text.Remove(at - 1, 1);
        var scan = LineScan.Around(before, line);
        return scan.IsClosingQuote(scan.OffsetOf(line, at - 1)) ? new SourceRange(line, at, line, at + 1) : null;
    }

    private static RefactorTextEdit Deleted(SourcePosition start, SourcePosition end) => new() { Range = new SourceRange(start, end) };

    // where a continued line ends without its `_` and the blanks around it.
    private static int WithoutContinuation(string line) => line[..line.LastIndexOf('_')].TrimEnd(Blanks.Characters).Length;
}
