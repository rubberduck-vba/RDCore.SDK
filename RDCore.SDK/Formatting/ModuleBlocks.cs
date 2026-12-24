using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using Range = OmniSharp.Extensions.LanguageServer.Protocol.Models.Range;
using RDCore.SDK.Model.AST;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Statements;
using RDCore.SDK.Model.Source;

namespace RDCore.SDK.Formatting;

/// <summary>
/// A block of a module that is open at one of its lines: its opener is at or before the line, and the module has no closer for it.
/// </summary>
/// <param name="Opener">The line of the block's opener, from 0: its <c>Sub</c>, <c>Function</c>, <c>Property</c>, <c>Enum</c> or <c>Type</c> line, or its
/// <c>If</c>, <c>Select Case</c>, <c>For</c>, <c>Do</c>, <c>While</c> or <c>With</c> line.</param>
/// <param name="Branch">The line that starts the block's last branch at or before the line: an <c>ElseIf</c>, an <c>Else</c>, a <c>Case</c> or a
/// <c>Case Else</c> line; <paramref name="Opener"/> when the block has no branch there.</param>
/// <param name="Closer">The keywords that close the block: <c>End Sub</c>, <c>End Function</c>, <c>End Property</c>, <c>End Enum</c>, <c>End Type</c>,
/// <c>End If</c>, <c>End Select</c>, <c>Next</c>, <c>Loop</c>, <c>Wend</c> or <c>End With</c>.</param>
/// <param name="HasBody">Whether the line comes after <paramref name="Branch"/>, so that the block's last branch has a line at or before the line.</param>
public readonly record struct ModuleBlock(int Opener, int Branch, string Closer, bool HasBody);

/// <summary>
/// The blocks of a module that a line is in and that the module does not close, and what an editor does with them when a line break is typed: it indents the
/// new line, closes the block the line before it opens, and closes or splits the string literal the break is in.
/// </summary>
/// <remarks>
/// <para>
/// What is a block, and which closer ends it, is what the module's syntax tree says, as <see cref="ModuleIndenter"/> has it: a <c>Sub</c>, a
/// <c>Function</c> or a <c>Property</c> (MS-VBAL §5.3.1), an <c>Enum</c> (§5.2.3.4), a <c>Type</c> (§5.2.3.3), an <c>If</c> block (§5.4.2.8), a
/// <c>Select Case</c> (§5.4.2.10), a <c>For</c> or <c>For Each</c> loop (§5.4.2.3, §5.4.2.4), a <c>Do</c> loop (§5.4.2.6), a <c>While</c> loop
/// (§5.4.2.2) and a <c>With</c> block (§5.4.2.21). A single-line <c>If</c> (§5.4.2.9) is not a block.
/// </para>
/// <para>
/// A block is closed by a statement that starts with its closer on the line it ends on, the last statement of its lines or one after a colon
/// (<c>x = 1: End If</c>); a closer that ends a block within it does not close it as well. A <c>Next</c> that lists names closes one loop for each name.
/// </para>
/// </remarks>
public static class ModuleBlocks
{
    /// <summary>
    /// The blocks a line of a module is in that the module has no closer for: the line's own block when it opens one, and each block it is in.
    /// </summary>
    /// <remarks>
    /// In a file of blocks (<see cref="ModuleParseResult.BlockModules"/>), the blocks are those of the module the line is in
    /// (<see cref="Workspace.RDCoreDocument.ParseOf"/>): a block's module for a line between its header and its end, and the file's own module otherwise.
    /// </remarks>
    /// <param name="parse">The module, as it was parsed from <paramref name="text"/>.</param>
    /// <param name="text">The text of the module. A line ends with a carriage return, a line feed, or both, as the Language Server Protocol counts them.</param>
    /// <param name="line">The line, from 0.</param>
    /// <returns>The open blocks, the innermost first; none when the line is in no open block, or is not a line of the text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parse"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<ModuleBlock> OpenAt(ModuleParseResult parse, string text, int line)
    {
        ArgumentNullException.ThrowIfNull(parse);
        ArgumentNullException.ThrowIfNull(text);
        ModuleIndenter.ResetWork();
        var lines = ModuleIndenter.LinesIn(text);
        if (line < 0 || line >= lines.Length)
        {
            return [];
        }

        var module = ModuleIndenter.ModuleAt(parse, line);
        return OpenAt(module, lines, line, ModuleIndenter.ProcedureAround(module, lines, line, line));
    }

    // the open blocks at a line, from the blocks of the procedure the line is in when it is in one that nothing outside reaches into: no block outside a
    // procedure has a line of it.
    private static List<ModuleBlock> OpenAt(ModuleParseResult parse, string[] lines, int line, ModuleIndenter.Procedure? procedure)
    {
        var open = new List<ModuleBlock>();
        foreach (var (block, closer) in ModuleIndenter.UnclosedBlocks(parse, lines, procedure))
        {
            var range = block.SourceLocation.Range;
            var last = range.End.Character == 0 && range.End.Line > range.Start.Line ? range.End.Line - 1 : range.End.Line;
            if (range.Start.Line > line || last < line)
            {
                continue;
            }

            var branch = Branches(block).Where(start => start <= line).DefaultIfEmpty(range.Start.Line).Max();
            open.Add(new ModuleBlock(range.Start.Line, branch, closer, line > branch));
        }

        // the tree's order has a block before the blocks in it: the innermost is the last.
        open.Reverse();
        return open;
    }

    /// <summary>
    /// The edits a line break typed into a module brings, as an editor makes them once it has the new line: the line the break ends and the new line are
    /// indented as <see cref="ModuleIndenter"/> has them, the new line even when it is empty; and when the line before the new one opens a block that the module
    /// has no closer for, and the new line is empty, the block's closer is written on a line of its own after it, at the level of the opener.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The edits leave the new line where it is, and what is written on it: the closer goes on the line after it, so that what the user types next is the
    /// block's body. A block that has its closer further down, as one does when its opener is typed again, is not closed a second time.
    /// </para>
    /// <para>
    /// The lines are indented as the module is once the closer is in it, which is parsed again for that: the new line is then in the block's body, as a
    /// procedure's is although the module has nothing after its header yet.
    /// </para>
    /// <para>
    /// The work grows with the procedure the line is in: when the line is in a <c>Sub</c>, a <c>Function</c> or a <c>Property</c> that has its
    /// closer, and no <c>#If</c> block is around it or in it, only that procedure's lines and nodes are looked at, and the text parsed again is the procedure
    /// with the closer in it, from its first line to its closer. Anywhere else (the declarations of the module, a procedure that has no closer yet, one an
    /// <c>#If</c> block reaches into), the whole module is, as the indentation of its lines can depend on the rest of it. The edits are the same either way.
    /// </para>
    /// <para>
    /// In a file of blocks (<see cref="ModuleParseResult.BlockModules"/>), the block to close and the procedure are those of the module the line the break
    /// ends is in, and the lines are indented as <see cref="ModuleIndenter.Indent"/> indents a file of blocks. The whole file is parsed again where the whole
    /// module would be.
    /// </para>
    /// </remarks>
    /// <param name="parse">The module, as it was parsed from <paramref name="text"/>, the line break in it.</param>
    /// <param name="text">The text of the module, the line break in it. A line ends with a carriage return, a line feed, or both, as the Language Server
    /// Protocol counts them.</param>
    /// <param name="line">The line the break starts, from 0. All that is on it was after the caret; the overload that takes the caret tells the indentation an
    /// editor gave the line from the text of a string literal the break is in.</param>
    /// <param name="options">How code is indented, and what a line break does (<see cref="CodeFormattingOptions.FormatOnType"/>,
    /// <see cref="CodeFormattingOptions.CompleteBlocks"/>, <see cref="CodeFormattingOptions.SplitStrings"/>).</param>
    /// <param name="reparse">Parses a text of the module with the closer in it: the procedure the line is in, from its first line to its closer, or the whole
    /// module.</param>
    /// <param name="token">A token that cancels the parse.</param>
    /// <returns>The edits, in the order they are to be made: by line, then by character, and the closer's insertion after the edits of the new line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parse"/>, <paramref name="text"/>, <paramref name="options"/> or <paramref name="reparse"/> is
    /// <see langword="null"/>.</exception>
    public static Task<IReadOnlyList<TextEdit>> OnLineBreakAsync(ModuleParseResult parse, string text, int line, CodeFormattingOptions options,
        Func<string, CancellationToken, Task<ModuleParseResult>> reparse, CancellationToken token = default)
        => OnLineBreakAsync(parse, text, new SourcePosition(line, 0), options, reparse, token);

    /// <summary>
    /// The edits a line break typed into a module brings, from where the caret is once the break is typed: as the overload that takes the line
    /// has them, the indentation before the caret told from the text after it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A break typed in a string literal (<strong>MS-VBAL §3.3.4</strong>) leaves two lines that are not code, and is completed. When what was after the caret
    /// closes the literal, the literal is split: the line the break ends gets <c>" &amp; _</c>, and the new line starts with a quote, so that
    /// <c>x = "abcdef"</c> broken after the <c>c</c> is <c>x = "abc" &amp; _</c> and <c>"def"</c>. Otherwise the literal was never closed, and gets its
    /// closing quote at the end of the line the break ends. The two lines are then indented, and a block closed, as in the module with those edits in it, which
    /// is parsed again whole.
    /// </para>
    /// <para>
    /// Between the two quotes of a doubled one, which are one character of the text, the literal is split after them: <c>"a""b"</c> is <c>"a""" &amp; _</c> and
    /// <c>"b"</c>.
    /// </para>
    /// <para>
    /// A literal is not split in a directive, an <c>Attribute</c> line or a <c>Declare</c>, nor in a logical line of 25 lines, which takes no other
    /// continuation, nor when <see cref="CodeFormattingOptions.SplitStrings"/> is not set. One that is not closed, on a line that ends with <c> _</c>, does not
    /// get a quote. A <c>&amp;</c> binds less tightly than an arithmetic operator: a literal that is an operand of one is split without parentheses.
    /// </para>
    /// <para>
    /// The quote that starts the second literal is the last character of the edit of the new line, which replaces what is before the caret, and the quote after
    /// it when the break was between the two of a doubled one: an editor that puts the caret after what such an edit writes has it in the literal.
    /// </para>
    /// </remarks>
    /// <param name="parse">The module, as it was parsed from <paramref name="text"/>, the line break in it.</param>
    /// <param name="text">The text of the module, the line break in it. A line ends with a carriage return, a line feed, or both, as the Language Server
    /// Protocol counts them.</param>
    /// <param name="caret">Where the caret is after the break, on the line the break starts: the spaces and tabs before it are the indentation the editor gave
    /// the line, and what is after it is the rest of the line the break was typed in.</param>
    /// <param name="options">How code is indented, and what a line break does: nothing when <see cref="CodeFormattingOptions.FormatOnType"/> is not set, no
    /// block is closed when <see cref="CodeFormattingOptions.CompleteBlocks"/> is not, and no string literal is split when
    /// <see cref="CodeFormattingOptions.SplitStrings"/> is not.</param>
    /// <param name="reparse">Parses a text of the module with what the break adds in it: the procedure the line is in, from its first line to its closer, or
    /// the whole module.</param>
    /// <param name="token">A token that cancels the parse.</param>
    /// <returns>The edits, in the order they are to be made: by line, then by character, and the closer's insertion after the edits of the new line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parse"/>, <paramref name="text"/>, <paramref name="options"/> or <paramref name="reparse"/> is
    /// <see langword="null"/>.</exception>
    public static async Task<IReadOnlyList<TextEdit>> OnLineBreakAsync(ModuleParseResult parse, string text, SourcePosition caret, CodeFormattingOptions options,
        Func<string, CancellationToken, Task<ModuleParseResult>> reparse, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(parse);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(reparse);
        ModuleIndenter.ResetWork();
        var lines = ModuleIndenter.LinesIn(text);
        var line = caret.Line;
        if (!options.FormatOnType || line < 1 || line >= lines.Length)
        {
            return [];
        }

        // what is before the caret on the new line is the editor's only when it is blank: the text of the line is the user's.
        var character = caret.Character > 0 && caret.Character <= lines[line].Length && Blanks.IsAll(lines[line][..caret.Character]) ? caret.Character : 0;
        if (StringLineBreak.Break(lines, line, character, options.SplitStrings) is not { } broken)
        {
            return await FormattedAsync(parse, text, lines, line, options, reparse, token);
        }

        var ends = ModuleIndenter.LineEndsIn(text);
        var start = Enumerable.Range(0, line - 1).Sum(index => lines[index].Length + ends[index].Length);
        var rest = start + lines[line - 1].Length + ends[line - 1].Length + lines[line].Length;
        var written = text[..start] + broken.Ended + ends[line - 1] + broken.Started + text[rest..];
        var reparsed = await reparse(written, token);
        var edits = await FormattedAsync(reparsed.First ?? reparsed, written, ModuleIndenter.LinesIn(written), line, options, reparse, token);
        return WithTheBreak(edits, lines, line, character, broken);
    }

    // the edits of the text with a string literal closed or split in it, as edits of the text without: what is written in the literal is an edit of its own at
    // the end of the line the break ends, and the quote that starts the new line is written with the line's indentation: before the caret, or over the quote
    // after it, which opens the second literal when the break was between the two of a doubled one.
    private static List<TextEdit> WithTheBreak(IReadOnlyList<TextEdit> edits, string[] lines, int line, int character, (string Ended, string Started) broken)
    {
        var end = lines[line - 1].Length;
        List<TextEdit> made = [.. edits.Where(edit => edit.Range.Start.Line < line - 1 || (edit.Range.Start.Line == line - 1 && edit.Range.End.Character <= end)),
            new TextEdit { Range = new Range(line - 1, end, line - 1, end), NewText = broken.Ended[end..] }];
        if (broken.Ended.EndsWith('"'))
        {
            made.AddRange(edits.Where(edit => edit.Range.Start.Line >= line));
            return made;
        }

        var added = broken.Started.Length - lines[line].Length;
        var started = edits.Where(edit => edit.Range.Start.Line == line).ToList();
        var indentation = started.Find(edit => edit.Range.End.Character <= character)?.NewText ?? lines[line][..character];
        made.Add(new TextEdit { Range = new Range(line, 0, line, character + 1 - added), NewText = indentation + '"' });
        made.AddRange(started.Where(edit => edit.Range.Start.Character > character).Select(edit => new TextEdit
        {
            Range = new Range(line, edit.Range.Start.Character - added, line, edit.Range.End.Character - added),
            NewText = edit.NewText,
        }));
        made.AddRange(edits.Where(edit => edit.Range.Start.Line > line));
        return made;
    }

    // the two lines of a break indented, and the block the first opens closed.
    private static async Task<IReadOnlyList<TextEdit>> FormattedAsync(ModuleParseResult parse, string text, string[] lines, int line,
        CodeFormattingOptions options, Func<string, CancellationToken, Task<ModuleParseResult>> reparse, CancellationToken token)
    {
        // the empty line indented as the code around it is; the procedures left as they are spaced, which a line break does not change.
        var indenting = options with { EmptyLineHandlingMethod = EmptyLineHandlingMethod.Indent, VerticallySpaceProcedures = false };
        // in a file of blocks, the blocks and the procedure are those of the module the line the break ends is in.
        var module = ModuleIndenter.ModuleAt(parse, line - 1);
        var procedure = ModuleIndenter.ProcedureAround(module, lines, line - 1, line);
        if (!Blanks.IsAll(lines[line])
            || OpenAt(module, lines, line - 1, procedure) is not [{ Opener: var opener, HasBody: false } block, ..]
            || opener != line - 1)
        {
            var edits = procedure is { } around
                ? ModuleIndenter.IndentWithin(module, text, lines, indenting, line - 1, line, around)
                : ModuleIndenter.IndentLines(parse, text, lines, indenting, line - 1, line);
            return [.. edits.Select(edit => Edit(edit, 0))];
        }

        // the closer after the new line, as the opener is indented: the text with it in it is parsed and indented again, the closer's line with the others.
        // The new line is in the block's body whether the closer is written or not.
        // That text is the procedure the line is in, from its first line to its closer, when nothing outside it reaches into it; the whole module otherwise.
        var ends = ModuleIndenter.LineEndsIn(text);
        var written = lines[opener][..(lines[opener].Length - lines[opener].TrimStart(Blanks.Characters).Length)] + block.Closer;
        var inserted = line + 1 < lines.Length
            ? (At: new Range(line + 1, 0, line + 1, 0), Text: written + ends[line])
            : (At: new Range(line, lines[line].Length, line, lines[line].Length), Text: ends[line - 1] + written);
        // the module's last line has no line end: a procedure whose closer is that line ends without one.
        string Written(int index) => index < ends.Length ? lines[index] + ends[index] : lines[index];
        var (first, closed) = procedure is { } scope
            ? (scope.First, string.Concat(Enumerable.Range(scope.First, line + 1 - scope.First).Select(Written))
                + inserted.Text + string.Concat(Enumerable.Range(line + 1, scope.Last - line).Select(Written)))
            : (0, text.Insert(Enumerable.Range(0, inserted.At.Start.Line).Sum(index => lines[index].Length + ends[index].Length) + inserted.At.Start.Character,
                inserted.Text));
        var closedLines = ModuleIndenter.LinesIn(closed);
        var indentation = ModuleIndenter.IndentLines(await reparse(closed, token), closed, closedLines, indenting, line - 1 - first, line + 1 - first);
        List<TextEdit> edited = [.. indentation.Where(edit => edit.Line <= line - first).Select(edit => Edit(edit, first))];
        if (options.CompleteBlocks)
        {
            var closer = ModuleIndenter.LinesIn(ModuleIndenter.Apply(closed, indentation))[line + 1 - first];
            edited.Add(new TextEdit { Range = inserted.At, NewText = line + 1 < lines.Length ? closer + ends[line] : ends[line - 1] + closer });
        }

        return edited;
    }

    // an indentation edit as an edit of the module, its lines from the line of the module that is the first of the text it was made in.
    private static TextEdit Edit(IndentationEdit edit, int first)
        => new() { Range = new Range(edit.Line + first, edit.Character, edit.EndLine + first, edit.EndCharacter), NewText = edit.NewText };

    // the lines a block's branches start on.
    private static IEnumerable<int> Branches(SyntaxNode block)
        => block switch
        {
            IfBlockStatementNode ifBlock => ifBlock.ElseIfBlocks.Select(StartOf).Concat(ifBlock.ElseBlock is { } elseBlock ? [StartOf(elseBlock)] : []),
            SelectCaseStatementNode select => select.CaseExpressionBlocks.Select(StartOf).Concat(select.CaseElseBlock is { } caseElse ? [StartOf(caseElse)] : []),
            _ => [],
        };

    private static int StartOf(StatementNode node) => node.SourceLocation.Range.Start.Line;
}
