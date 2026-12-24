using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Completion;
using RDCore.SDK.Platform.Protocol;
using System.Text.RegularExpressions;

namespace RDCore.SDK.Formatting;

/// <summary>
/// What a line break makes of the string literal it is in, and the inverse: a literal that is not closed gets its closing quote, one that is becomes two
/// literals joined by <c>&amp;</c> on a continued line, with a <c>vbNewLine</c> between them or not, and two such literals become one again. It is text in and
/// text out, for whatever edits the lines.
/// </summary>
internal static partial class StringLineBreak
{
    /// <summary>
    /// The line continuations a logical line can have: it joins at most 25 physical lines, as MS-VBA has it (<strong>MS-VBAL §3.2.1</strong> leaves the length
    /// of a line to the implementation).
    /// </summary>
    internal const int MaxLineContinuations = 24;

    private const string Quote = "\"";
    private const string Continued = "\" & _";
    private const string ContinuedAfterNewLine = "\" & vbNewLine & _";

    /// <summary>
    /// The two lines of a break, once the string literal it was typed in is closed, or split in two.
    /// </summary>
    /// <remarks>
    /// A literal is split when what is after the caret closes it. It is left as the break cut it in a directive, an <c>Attribute</c> line or a <c>Declare</c>,
    /// where a literal is not an expression, and where the logical line has no room for one more continuation. When nothing after the caret closes it, the
    /// literal gets its closing quote where the break ends the line, and what is after the caret is not changed; unless the line ends with <c> _</c>,
    /// which may be the text of the literal or a continuation. Between the two quotes of a doubled one, a literal is split after both: the first
    /// is doubled again, and the second opens the second literal.
    /// </remarks>
    /// <param name="lines">The lines of the text, the break in it.</param>
    /// <param name="line">The index of the line the break starts, 1 or more.</param>
    /// <param name="caret">Where the text that was after the caret starts on that line: what is before it is the indentation an editor gave the line.</param>
    /// <param name="splits">Whether a literal is split; one that is not closed is closed all the same.</param>
    /// <returns>The line the break ends and the line it starts; <see langword="null"/> when both stay as they are.</returns>
    public static (string Ended, string Started)? Break(string[] lines, int line, int caret, bool splits)
    {
        var ended = lines[line - 1];
        var after = lines[line][caret..];
        string[] unbroken = [.. lines[..(line - 1)], ended + after, .. lines[(line + 1)..]];
        var scan = LineScan.Around(unbroken, line - 1);
        var at = scan.OffsetOf(line - 1, ended.Length);
        if (scan.IsInDoubledQuote(at))
        {
            return splits && scan.ClosingQuoteFrom(at + 1) is not null && CanSplit(unbroken, scan) ? (ended + Quote + Continued, lines[line]) : null;
        }

        if (scan.PlaceAt(at) != LinePlace.StringLiteral)
        {
            return null;
        }

        if (scan.ClosingQuoteFrom(at) is null)
        {
            return ModuleIndenter.StatementAround(lines, line - 1).Last > line - 1 ? null : (ended + Quote, lines[line]);
        }

        return splits && CanSplit(unbroken, scan) ? (ended + Continued, lines[line][..caret] + Quote + after) : null;
    }

    /// <summary>
    /// The edit that splits the string literal at a caret in two, joined by <c>&amp; vbNewLine &amp;</c>, before any line break is typed.
    /// </summary>
    /// <param name="lines">The lines of the text.</param>
    /// <param name="caret">The caret.</param>
    /// <param name="lineEnd">What ends a line of the text.</param>
    /// <param name="options">How the lines a statement is continued on are indented.</param>
    /// <returns>
    /// The edit, whose text ends right after the quote that opens the second literal; <see langword="null"/> where <see cref="Break"/> splits none.
    /// </returns>
    public static RefactorTextEdit? BreakWithNewLine(string[] lines, SourcePosition caret, string lineEnd, CodeFormattingOptions options)
    {
        var scan = LineScan.Around(lines, caret.Line);
        var at = scan.OffsetOf(caret.Line, caret.Character);
        var doubled = scan.IsInDoubledQuote(at) ? 1 : 0;
        at += doubled;
        if (scan.PlaceAt(at) != LinePlace.StringLiteral || scan.ClosingQuoteFrom(at) is null || !CanSplit(lines, scan))
        {
            return null;
        }

        var text = lines[caret.Line];
        var ending = (doubled > 0 ? Quote : string.Empty) + ContinuedAfterNewLine;
        string[] statement = [.. lines[scan.First..caret.Line], text[..caret.Character] + ending];
        var indentation = ModuleIndenter.ContinuationIndentation(statement, Quote + text[(caret.Character + doubled)..], options);
        return new RefactorTextEdit
        {
            Range = new SourceRange(caret, caret with { Character = caret.Character + doubled }),
            NewText = ending + lineEnd + indentation + Quote,
        };
    }

    /// <summary>
    /// Where the string literal that a quote opens was split from the one the line above ends with, whoever split it: with a <c>&amp;</c> on either line, and
    /// a <c>vbNewLine</c>, <c>vbCrLf</c>, <c>vbCr</c> or <c>vbLf</c> between them or not.
    /// </summary>
    /// <param name="scan">The logical line.</param>
    /// <param name="opening">The offset of the quote that opens the literal.</param>
    /// <returns>
    /// The offset of the quote that closes the first literal: without the text from there to after <paramref name="opening"/>, the two are one, and the
    /// break was there. <see langword="null"/> when the line above does not end with a literal joined to this one.
    /// </returns>
    public static int? SplitBefore(LineScan scan, int opening)
    {
        var line = scan.PositionOf(opening).Line;
        if (line == scan.First)
        {
            return null;
        }

        var above = scan.OffsetOf(line - 1, 0);
        if (Joining().Match(scan.Text[above..opening]) is not { Success: true } joining || !scan.IsClosingQuote(above + joining.Index))
        {
            return null;
        }

        var closing = above + joining.Index;
        return scan.PositionOf(closing).Line < line ? closing : null;
    }

    /// <summary>
    /// Whether two string literals joined by <c>&amp;</c> are one text wherever they are: no operator that binds tighter than <c>&amp;</c>
    /// (<strong>MS-VBAL §5.6.9</strong>) takes the first as its right operand, or the second as its left one. <c>"a" &amp; "1" * 2</c> is <c>"a2"</c>, where
    /// <c>"a1" * 2</c> is an error.
    /// </summary>
    /// <param name="scan">The logical line.</param>
    /// <param name="closing">The offset of the quote that closes the first literal.</param>
    /// <param name="opening">The offset of the quote that opens the second, which is closed.</param>
    /// <returns><see langword="false"/> when the value of the expression would change with the two made one.</returns>
    public static bool AreOneText(LineScan scan, int closing, int opening)
        => !EndsWithTighterOperator().IsMatch(scan.Text[..scan.OpeningQuoteOf(closing)])
            && scan.ClosingQuoteFrom(opening + 1) is { } end && !StartsWithTighterOperator().IsMatch(scan.Text[(end + 1)..]);

    // whether a closed literal of a logical line can be two: where it is an expression, and one more line can be continued.
    private static bool CanSplit(string[] lines, LineScan scan)
        => scan.Last - scan.First < MaxLineContinuations && !TakesNoExpression().IsMatch(lines[scan.First]);

    // the lines whose string literals are not expressions: a directive, an Attribute, and a Declare with its Lib and its Alias.
    [GeneratedRegex(@"^[ \t]*(?:#|Attribute[ \t]|(?:(?:Public|Private)[ \t]+)?Declare[ \t])", RegexOptions.IgnoreCase)]
    private static partial Regex TakesNoExpression();

    // from the quote that closes a literal to the one that opens the next, in a scan's text: the end of a line is a \n, and the `_` before it a blank.
    [GeneratedRegex(@"""[ \t\n]*&[ \t\n]*(?:vb(?:NewLine|CrLf|Cr|Lf)[ \t\n]*&[ \t\n]*)?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Joining();

    // the operators that bind tighter than &, a unary - included: ^ * / \ Mod + -.
    [GeneratedRegex(@"(?:[-+*/\\^]|\bMod)[ \t\n]*\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EndsWithTighterOperator();

    [GeneratedRegex(@"\A[ \t\n]*(?:[-+*/\\^]|Mod\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StartsWithTighterOperator();
}
