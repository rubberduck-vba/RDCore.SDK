using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Platform.Protocol;
using Range = OmniSharp.Extensions.LanguageServer.Protocol.Models.Range;

namespace RDCore.SDK.Formatting;

/// <summary>
/// What else a key changes in the text it is typed in, where the code around the caret decides: the closer of a deleted <c>(</c>, <c>[</c> or <c>"</c>, the
/// two halves of a string literal, the quotes of a text put in quotes. The line break is <see cref="ModuleBlocks"/>'s.
/// </summary>
/// <remarks>
/// It reads the logical line the caret is in (<strong>MS-VBAL §3.2.2</strong>) and needs no parse, so that an answer does not wait for one. A parenthesis or a
/// quote in a string literal (<strong>§3.3.4</strong>), a comment (<strong>§3.3.1</strong>) or a name in brackets (<strong>§3.3.5.3</strong>) is text, and
/// is paired with none.
/// </remarks>
public static class KeyEdits
{
    /// <summary>
    /// The edits a client asks for with <c>rdcore/textDocument/keyEdits</c>.
    /// </summary>
    /// <remarks>
    /// <list type="table">
    /// <listheader><term>Kind</term><description>Edits</description></listheader>
    /// <item><term><see cref="KeyEditsKind.DeletedOpener"/></term><description>A quote that opened the second of two string literals joined with <c>&amp;</c>
    /// across a line continuation: the first one's closing quote and what follows it, up to the caret, are deleted, with the <c>vbNewLine</c>, <c>vbCrLf</c>,
    /// <c>vbCr</c> or <c>vbLf</c> between the two; nothing when either literal is an operand of an arithmetic operator, which binds tighter than
    /// <c>&amp;</c> (<strong>§5.6.9</strong>): the value would be another. Any other opener: its closer is deleted, with the line and the line continuation
    /// it leaves empty. Nothing when a <c>(</c> around a deleted <c>(</c> has no closer, or when the line ended in an open string literal before a quote was
    /// deleted: the closer found may not be the deleted one's.</description></item>
    /// <item><term><see cref="KeyEditsKind.BreakString"/></term><description>The string literal at the caret is split in two, joined with
    /// <c>&amp; vbNewLine &amp;</c> on a continued line. Nothing where <see cref="ModuleBlocks"/> does not split one, nor in a literal that is not
    /// closed.</description></item>
    /// <item><term><see cref="KeyEditsKind.Wrapped"/></term><description>Each quote of the text is doubled, one already doubled included, so that the value of
    /// the string literal is the text. In a string literal, the quotes around the text are doubled too. Nothing in a comment, or for a text of more than one
    /// line.</description></item>
    /// </list>
    /// </remarks>
    /// <param name="text">The text of the module. A line ends with a carriage return, a line feed, or both, as the Language Server Protocol counts them.</param>
    /// <param name="key">The key, and where it was pressed.</param>
    /// <param name="options">How code is indented, and whether string literals are split and joined (<see cref="CodeFormattingOptions.SplitStrings"/>).</param>
    /// <returns>The edits, in the order of the text; <see langword="null"/> when the key changes nothing else, or its range is not one of the text.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static IReadOnlyList<RefactorTextEdit>? Of(string text, KeyEditsParams key, CodeFormattingOptions options)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(options);
        var lines = ModuleIndenter.LinesIn(text);
        var caret = key.Range.Start;
        if (!IsIn(lines, caret) || !IsIn(lines, key.Range.End) || (key.Kind != KeyEditsKind.Wrapped && !key.Range.IsEmpty))
        {
            return null;
        }

        switch (key.Kind)
        {
            case KeyEditsKind.DeletedOpener when key.Deleted is "(" or "[" or "\"":
                return DelimiterPairs.WithoutOpener(lines, caret, key.Deleted[0], options.SplitStrings) is { } deletion ? [deletion] : null;
            case KeyEditsKind.BreakString when options.SplitStrings:
                var ends = ModuleIndenter.LineEndsIn(text);
                var lineEnd = ends.Length > 0 ? ends[Math.Min(caret.Line, ends.Length - 1)] : "\r\n";
                return StringLineBreak.BreakWithNewLine(lines, caret, lineEnd, options) is { } split ? [split] : null;
            case KeyEditsKind.Wrapped:
                return DelimiterPairs.Wrapped(lines, key.Range);
            default:
                return null;
        }
    }

    /// <summary>
    /// The edits a typed <c>"</c> brings (<strong>LSP 3.17</strong> §Document on Type Formatting Request): the closing quote of the string literal it was typed
    /// at the end of is deleted when the quote was typed after a backslash.
    /// </summary>
    /// <remarks>
    /// An editor that pairs quotes types over the closing one, but takes a quote after a backslash for an escaped one, and writes it: <c>"C:\"</c> would end
    /// with two quotes, and not be closed.
    /// </remarks>
    /// <param name="text">The text of the module, the quote in it. A line ends with a carriage return, a line feed, or both, as the Language Server Protocol
    /// counts them.</param>
    /// <param name="caret">The caret, after the quote.</param>
    /// <param name="options">Whether code is formatted as it is typed (<see cref="CodeFormattingOptions.FormatOnType"/>).</param>
    /// <returns>The edits; none when the quote is where it should be, or the caret is not in the text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<TextEdit> OnQuote(string text, SourcePosition caret, CodeFormattingOptions options)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(options);
        var lines = ModuleIndenter.LinesIn(text);
        return options.FormatOnType && IsIn(lines, caret) && DelimiterPairs.ExtraQuote(lines, caret) is { Start: var start, End: var end }
            ? [new TextEdit { Range = new Range(start.Line, start.Character, end.Line, end.Character), NewText = string.Empty }]
            : [];
    }

    private static bool IsIn(string[] lines, SourcePosition position)
        => position.Line >= 0 && position.Line < lines.Length && position.Character >= 0 && position.Character <= lines[position.Line].Length;
}
