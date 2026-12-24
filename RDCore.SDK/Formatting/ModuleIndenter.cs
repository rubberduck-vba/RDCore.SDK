using RDCore.SDK.Model.AST;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.AST.Directives;
using RDCore.SDK.Model.AST.Statements;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Semantics.Refactoring;
using System.Text.RegularExpressions;

namespace RDCore.SDK.Formatting;

/// <summary>
/// An edit of the spaces, tabs and empty lines of a module: what is from <paramref name="Character"/> of line <paramref name="Line"/> to
/// <paramref name="EndCharacter"/> of line <paramref name="EndLine"/> is replaced by <paramref name="NewText"/>. What is replaced is spaces and tabs, empty
/// lines, or nothing, and so is what replaces it: a run of spaces and tabs within a line, or the empty lines between two procedures, from the end of the line
/// before them. No other white space is a blank: a no-break space is kept where it is.
/// </summary>
/// <param name="Line">The line where what is replaced starts, from 0.</param>
/// <param name="Character">Where what is replaced starts, in UTF-16 code units from the start of its line.</param>
/// <param name="EndLine">The line where what is replaced ends.</param>
/// <param name="EndCharacter">Where what is replaced ends, in UTF-16 code units from the start of its line: the character after it.</param>
/// <param name="NewText">What replaces it.</param>
public readonly record struct IndentationEdit(int Line, int Character, int EndLine, int EndCharacter, string NewText)
{
    /// <summary>
    /// An edit within a line: the <paramref name="length"/> characters at <paramref name="character"/> of line <paramref name="line"/> are replaced by
    /// <paramref name="newText"/>.
    /// </summary>
    /// <param name="line">The line, from 0.</param>
    /// <param name="character">Where what is replaced starts.</param>
    /// <param name="length">How many characters are replaced.</param>
    /// <param name="newText">What replaces them.</param>
    public IndentationEdit(int line, int character, int length, string newText)
        : this(line, character, line, character + length, newText)
    {
    }
}

/// <summary>
/// Indents the lines of a module by what encloses them in its syntax tree (<see cref="CodeFormattingOptions"/>): a line is indented one level for each body it
/// is in - of a procedure, an <c>Enum</c> or a <c>Type</c>, a branch of an <c>If</c> block, a <c>Case</c>, a loop, a <c>With</c> block, a branch of an
/// <c>#If</c> directive.
/// </summary>
/// <remarks>
/// <para>
/// A level is <see cref="CodeFormattingOptions.IndentSpaces"/> spaces: the code of a module is indented with spaces, as VBA code is. A block's opener and its
/// closer, and the <c>ElseIf</c>, <c>Else</c> and <c>Case</c> lines between them, are at the level of the block, and so is a line that has its closer after
/// other code (<c>x = 1: End If</c>); what they guard is a level further in. A procedure's body is indented when
/// <see cref="CodeFormattingOptions.IndentEntireProcedureBody"/> says so, the <c>Case</c> lines of a <c>Select Case</c> when
/// <see cref="CodeFormattingOptions.IndentCase"/> does, and what an <c>#If</c> guards when <see cref="CodeFormattingOptions.IndentCompilerDirectives"/> does.
/// A procedure whose header is written once in each branch of an <c>#If</c> has the <c>#If</c> block as its header: its lines are at the procedure's level,
/// and the body after the <c>#End If</c> is indented once.
/// </para>
/// <para>
/// A line the syntax tree has no statement of is indented by its keywords instead: code the parser could not build as you type, or kept only as its text
/// (<see cref="UnbuiltStatementTriviaNode"/>). It is indented from the level of where it is: a block's opener indents the lines after it, and its closer ends that. A block the parser
/// could not find the closer of is open to its last line. The indenter never refuses to indent.
/// </para>
/// <para>
/// A line number stays at the start of its line, and so does a line label, as the VBE has it: the code after either is where the line's level has it, a space
/// after the number or the label at least. A line continued from the one before (<c>_</c>) lines up with the lines of its statement before it. A comment
/// alone on its line is at the level of the code around it. The header of a class or a form module (<c>VERSION</c>, <c>BEGIN</c> ... <c>END</c>) and its
/// <c>Attribute</c> lines are left as they are written.
/// </para>
/// <para>
/// Between procedures - a <c>Sub</c>, a <c>Function</c>, a <c>Property</c>, an <c>Enum</c> or a <c>Type</c>, with the comments right above it - there are
/// <see cref="CodeFormattingOptions.LinesBetweenProcedures"/> empty lines when <see cref="CodeFormattingOptions.VerticallySpaceProcedures"/> says so, and as many
/// after what is above the first; none between the accessors of a property when <see cref="CodeFormattingOptions.GroupRelatedProperties"/> groups them.
/// </para>
/// </remarks>
public static partial class ModuleIndenter
{
    /// <summary>
    /// The edits that indent the lines of a module, from its first line to its last, or of the lines from <paramref name="firstLine"/> to
    /// <paramref name="lastLine"/>; none for a line that is indented as it should be.
    /// </summary>
    /// <remarks>
    /// A file of blocks (<see cref="ModuleParseResult.BlockModules"/>) is indented module by module, each as it would be alone in a file
    /// (<see cref="Workspace.RDCoreDocument.ParseOf"/>): the lines between a block's header and its end as the block's module has them, from the margin, and
    /// every other line, the header and the end of each block included, as the file's own module has them.
    /// </remarks>
    /// <param name="parse">The module, as it was parsed from <paramref name="text"/>.</param>
    /// <param name="text">The text of the module. A line ends with a carriage return, a line feed, or both, as the Language Server Protocol counts them.</param>
    /// <param name="options">How code is indented.</param>
    /// <param name="firstLine">The first line to indent, from 0. A line that continues the one before it widens the range to the first line of its statement.</param>
    /// <param name="lastLine">The last line to indent. A line that is continued widens the range to the last line of its statement.</param>
    /// <returns>
    /// The edits, in the order of the text: by line, then by character, none of them overlapping, so that each can be made where the text as it is has it.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="parse"/>, <paramref name="text"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<IndentationEdit> Indent(ModuleParseResult parse, string text, CodeFormattingOptions options, int firstLine = 0, int lastLine = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(parse);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(options);

        ResetWork();
        return IndentLines(parse, text, LinesOf(text), options, firstLine, lastLine);
    }

    // what Indent has for the lines of a module whose lines are read already; its work counted with what was counted before it. A file of blocks is indented
    // module by module (ModulesOf).
    internal static IReadOnlyList<IndentationEdit> IndentLines(ModuleParseResult parse, string text, string[] lines, CodeFormattingOptions options, int firstLine,
        int lastLine)
    {
        if (parse.BlockModules.IsEmpty)
        {
            return IndentIn(parse, text, new ModuleLines(lines), options, firstLine, lastLine, Scope.Of(parse, lines));
        }

        var (own, blocks) = ModulesOf(parse);
        bool InABlock(int line) => blocks.Any(block => block.First <= line && line <= block.Last);
        var edits = IndentIn(own, text, new ModuleLines(lines), options, firstLine, lastLine, Scope.Of(own, lines))
            .Where(edit => !InABlock(edit.Line) && !InABlock(edit.EndLine)).ToList();
        foreach (var (module, first, last) in blocks)
        {
            if (Math.Max(firstLine, first) is var from && Math.Min(lastLine, last) is var to && from <= to)
            {
                edits.AddRange(IndentIn(module, text, new ModuleLines(lines), options, from, to, Scope.Of(module, lines))
                    .Where(edit => edit.Line >= first && edit.EndLine <= last));
            }
        }

        return [.. edits.OrderBy(edit => edit.Line).ThenBy(edit => edit.Character)];
    }

    // the parse of the module a line of a file is in (ModulesOf): the file's own module's for the header and the end of a block.
    internal static ModuleParseResult ModuleAt(ModuleParseResult parse, int line)
    {
        if (parse.BlockModules.IsEmpty)
        {
            return parse;
        }

        var (own, blocks) = ModulesOf(parse);
        return blocks.FirstOrDefault(block => block.First <= line && line <= block.Last).Parse ?? own;
    }

    // the modules of a file of blocks: the file's own module, which has every line but those of its blocks, the header and the end of each block included;
    // and each block's module, which has the lines between its header and its end, from its own parse (RDCoreDocument.ParseOf). Each module is indented as
    // it would be alone in a file, so that a block's code starts at the margin, as its header does in the file's own module.
    private static (ModuleParseResult Own, (ModuleParseResult Parse, int First, int Last)[] Blocks) ModulesOf(ModuleParseResult parse)
    {
        var document = new Workspace.RDCoreDocument(Workspace.RDCoreDocument.FileOf(parse.BlockModules[0].Uri), parse);

        // two blocks of one name have the first's parse (ParseOf): the second one's lines have no nodes there.
        return (document.ParseOf(document.File)!,
            [.. parse.BlockModules.Select(block => (document.ParseOf(block.Uri)!, block.Range.Start.Line + 1, block.Range.End.Line - 1))]);
    }

    /// <summary>
    /// The edits <see cref="Indent(ModuleParseResult, string, CodeFormattingOptions, int, int)"/> has for lines of one procedure of a module, worked out from
    /// the procedure alone: its lines and its nodes, and none of the rest of the module.
    /// </summary>
    /// <param name="parse">The module, as it was parsed from <paramref name="text"/>.</param>
    /// <param name="text">The text of the module.</param>
    /// <param name="lines">The lines of <paramref name="text"/> (<see cref="LinesIn"/>).</param>
    /// <param name="options">How code is indented. The procedures are not spaced (<see cref="CodeFormattingOptions.VerticallySpaceProcedures"/>).</param>
    /// <param name="firstLine">The first line to indent, a line of the procedure.</param>
    /// <param name="lastLine">The last line to indent, a line of the procedure.</param>
    /// <param name="procedure">The procedure, as <see cref="ProcedureAround"/> has it.</param>
    internal static IReadOnlyList<IndentationEdit> IndentWithin(ModuleParseResult parse, string text, string[] lines, CodeFormattingOptions options, int firstLine,
        int lastLine, Procedure procedure)
        => IndentIn(parse, text, new ModuleLines(lines), options with { VerticallySpaceProcedures = false }, firstLine, lastLine,
            new Scope(procedure.First, procedure.Last, [procedure.Node], IsModule: false));

    /// <summary>
    /// A procedure of a module that its lines can be indented from alone (<see cref="IndentWithin"/>): a <c>Sub</c>, a <c>Function</c> or a <c>Property</c>
    /// with its closer, from its first line to the line of its closer.
    /// </summary>
    /// <param name="Node">The procedure's node.</param>
    /// <param name="First">The line of its header, from 0.</param>
    /// <param name="Last">The last line of the statement that closes it.</param>
    internal readonly record struct Procedure(MemberDeclarationNode Node, int First, int Last);

    /// <summary>
    /// The procedure that lines of a module are in, when nothing outside it changes how its lines are indented; <see langword="null"/> when the lines are
    /// in none, or when something outside the procedure reaches into it: an <c>#If</c> block it is in, or one in it (a branch of a split header among them),
    /// a procedure the parser found no closer of, as it is typed, or a header that continues the line before it.
    /// </summary>
    /// <param name="parse">The module, as it was parsed from the text of <paramref name="lines"/>.</param>
    /// <param name="lines">The lines of the module's text (<see cref="LinesIn"/>).</param>
    /// <param name="firstLine">The first of the lines, from 0.</param>
    /// <param name="lastLine">The last of the lines.</param>
    internal static Procedure? ProcedureAround(ModuleParseResult parse, string[] lines, int firstLine, int lastLine)
    {
        if (parse.SyntaxTree is not { } tree || firstLine < 0 || lastLine >= lines.Length || firstLine > lastLine)
        {
            return null;
        }

        // down the tree through the nodes the lines are in, to the procedure: the module's members are not inside one another, and are in the order they are
        // written, so the one the lines are in is searched for by halves.
        var module = new ModuleLines(lines);
        bool Covers(SyntaxNode child) => child.SourceLocation.Range.Start.Line <= firstLine && module.LastLineOf(child.SourceLocation.Range) >= lastLine;
        SyntaxNode node = tree;
        while (node is not MemberDeclarationNode)
        {
            SyntaxNode? found;
            if (node is ModuleNode)
            {
                var (low, high) = (0, node.Children.Length - 1);
                while (low < high)
                {
                    var middle = low + ((high - low + 1) / 2);
                    (low, high) = node.Children[middle].SourceLocation.Range.Start.Line <= firstLine ? (middle, high) : (low, middle - 1);
                }

                found = node.Children.Length > 0 && Covers(node.Children[low]) ? node.Children[low] : null;
            }
            else
            {
                found = node.ChildNodes().FirstOrDefault(Covers);
            }

            if (found is null)
            {
                return null;
            }

            node = found;
        }

        var member = (MemberDeclarationNode)node;
        if (!member.MemberKind.IsProcedure())
        {
            return null;
        }

        var range = member.SourceLocation.Range;
        var (start, end) = (range.Start.Line, module.LastLineOf(range));
        var bodyEnd = BodyEnd(member, module, start, end);
        if (bodyEnd == end || module.IsContinuation(start))
        {
            return null;
        }

        var last = module.HeaderEnd(bodyEnd + 1);
        if (lastLine > last)
        {
            return null;
        }

        // no #If block around the procedure, and none in it: the directives above it are counted, a line looked at no further than its first character when it
        // is not one.
        var depth = 0;
        for (var line = 0; line <= last; line++)
        {
            if (!lines[line].AsSpan().TrimStart(Blanks.Characters).StartsWith('#') || module.IsContinuation(line))
            {
                continue;
            }

            var code = lines[line].TrimStart(Blanks.Characters);
            if (line >= start && (DirectiveIf().IsMatch(code) || DirectiveBranch().IsMatch(code) || DirectiveEnd().IsMatch(code)))
            {
                return null;
            }

            depth += DirectiveIf().IsMatch(code) ? 1 : DirectiveEnd().IsMatch(code) && depth > 0 ? -1 : 0;
        }

        return depth == 0 ? new Procedure(member, start, last) : null;
    }

    [ThreadStatic]
    private static int t_lines;

    [ThreadStatic]
    private static int t_nodes;

    /// <summary>
    /// The lines the indenting of this thread worked out the level of since its work was last counted from 0 (<see cref="ResetWork"/>), as many times as it
    /// worked each out: what a guard of the indenter's work counts, where a clock would count the machine.
    /// </summary>
    internal static int LinesIndented => t_lines;

    /// <summary>
    /// The nodes of a syntax tree the indenting of this thread looked at since its work was last counted from 0, as many times as it looked at each.
    /// </summary>
    internal static int NodesWalked => t_nodes;

    /// <summary>
    /// Counts the indenting work of this thread from 0: <see cref="Indent(ModuleParseResult, string, CodeFormattingOptions, int, int)"/> does as it starts,
    /// and so do <see cref="ModuleBlocks.OpenAt(ModuleParseResult, string, int)"/> and the edits of a line break there.
    /// </summary>
    internal static void ResetWork() => (t_lines, t_nodes) = (0, 0);

    // what an indenting looks at: the lines from First to Last, and the nodes under Roots. The whole module, or a procedure of it (ProcedureAround).
    private sealed record class Scope(int First, int Last, IReadOnlyList<SyntaxNode> Roots, bool IsModule)
    {
        public static Scope Of(ModuleParseResult parse, string[] lines)
            => new(0, lines.Length - 1, parse.SyntaxTree is { } tree ? [.. tree.ChildNodes()] : [], IsModule: true);
    }

    // the nodes of a scope, each root before the nodes under it, in the order they are written.
    private static IEnumerable<SyntaxNode> NodesIn(Scope scope)
    {
        foreach (var root in scope.Roots)
        {
            t_nodes++;
            yield return root;
            foreach (var node in root.Descendants())
            {
                t_nodes++;
                yield return node;
            }
        }
    }

    private static IReadOnlyList<IndentationEdit> IndentIn(ModuleParseResult parse, string text, ModuleLines module, CodeFormattingOptions options, int firstLine,
        int lastLine, Scope scope)
    {
        var lines = module.Lines;
        var blocks = DirectiveBlocks(module, scope);
        var splitHeaders = parse.SyntaxTree is not null ? SplitHeadersOf(scope, module, blocks).ToDictionary() : [];
        var asWritten = WrittenAsTheyAre(parse, module, scope);
        var labels = LabelsOf(parse, module, scope);
        var levels = LevelsOf(parse, module, options, blocks, splitHeaders, scope);
        var firstBlocks = FirstBlocksAtColumn1(parse, module, options, splitHeaders, scope);
        var members = EnumOrTypeMembers(parse, module, scope);

        // a range never splits a statement: its lines are aligned together.
        while (firstLine > 0 && firstLine < lines.Length && module.IsContinuation(firstLine))
        {
            firstLine--;
        }

        if (lastLine >= 0 && lastLine < lines.Length)
        {
            lastLine = module.HeaderEnd(lastLine);
        }

        // the empty lines between procedures, as many as the setting says: those of a gap that has more or fewer are written again, from the end of the line
        // before them, with its line end, each as an empty line at its level is. A range spaces only the gaps it takes in whole, from the line before them to
        // the procedure after them: it changes no line outside of it.
        var edits = new List<IndentationEdit>();
        var spaced = new bool[lines.Length];
        if (options.VerticallySpaceProcedures && scope.IsModule && parse.SyntaxTree is { } procedures)
        {
            var ends = LineEnd().Split(text).Where((_, index) => index % 2 == 1).ToArray();
            foreach (var gap in GapsBetweenProcedures(procedures, module, options, splitHeaders, asWritten))
            {
                if (gap.Block - gap.Above - 1 == gap.EmptyLines || gap.Above < firstLine || gap.Block > lastLine)
                {
                    continue;
                }

                var empty = options.EmptyLineHandlingMethod == EmptyLineHandlingMethod.Indent ? new string(' ', levels[gap.Block] * options.IndentSpaces) : string.Empty;
                edits.Add(new IndentationEdit(gap.Above, lines[gap.Above].Length, gap.Block, 0,
                    ends[gap.Above] + string.Concat(Enumerable.Repeat(empty + ends[gap.Above], gap.EmptyLines))));
                for (var line = gap.Above + 1; line < gap.Block; line++)
                {
                    spaced[line] = true;
                }
            }
        }

        Continuation? statement = null;
        var keep = false;
        for (var line = scope.First; line <= scope.Last; line++)
        {
            t_lines++;
            var next = line + 1 < lines.Length ? lines[line + 1] : null;
            string wanted;
            if (module.IsContinuation(line) && statement is not null)
            {
                wanted = keep ? lines[line] : statement.Place(lines[line], next);
            }
            else
            {
                var isDeclaration = IsDeclaration(lines[line]);
                var level = firstBlocks[line] || IsForcedToColumn1(lines[line], options) ? 0 : levels[line];
                var column = 0;
                keep = asWritten[line];
                wanted = keep ? lines[line] : StartedText(module, line, level, labels, isDeclaration, options, out column);
                statement = new Continuation(options, column, IsComment(lines[line]), members[line], isDeclaration);
                statement.Saw(wanted, next);
            }

            if (line >= firstLine && line <= lastLine && !spaced[line])
            {
                edits.AddRange(WhitespaceEdits(line, lines[line], wanted));
            }
        }

        return [.. edits.OrderBy(edit => edit.Line).ThenBy(edit => edit.Character)];
    }

    // the empty lines between two procedures, or before the first after what is above it: from the line above them to the first line of the procedure, its
    // comments right above it, which are of it. A procedure is a Sub, a Function, a Property, an Enum or a Type; what is in a procedure is not spaced, nor what
    // follows a directive that opens a branch, the module's header or its attributes.
    private readonly record struct Gap(int Above, int Block, int EmptyLines);

    private static IEnumerable<Gap> GapsBetweenProcedures(ModuleNode tree, ModuleLines module, CodeFormattingOptions options, IReadOnlyDictionary<int, DirectiveBlock> splitHeaders,
        bool[] asWritten)
    {
        var procedures = tree.Descendants().OfType<MemberDeclarationNode>()
            .Where(member => member.MemberKind.IsProcedure() || member.MemberKind is MemberKind.Enum or MemberKind.UserDefinedType).ToList();
        var endingOn = new Dictionary<int, MemberDeclarationNode>();
        foreach (var procedure in procedures)
        {
            endingOn.TryAdd(module.LastLineOf(procedure.SourceLocation.Range), procedure);
        }

        var emptyLines = Math.Clamp(options.LinesBetweenProcedures, 0, CodeFormattingOptions.MaximumLinesBetweenProcedures);
        foreach (var procedure in procedures)
        {
            var start = procedure.SourceLocation.Range.Start.Line;
            var block = splitHeaders.TryGetValue(start, out var header) ? header.If : start;
            for (var line = block - 1; line >= 0; line--)
            {
                var first = line;
                while (first > 0 && module.IsContinuation(first))
                {
                    first--;
                }

                if (!IsComment(module.Lines[first]))
                {
                    break;
                }

                (block, line) = (first, first);
            }

            var above = block - 1;
            while (above >= 0 && Blanks.IsAll(module.Lines[above]))
            {
                above--;
            }

            var code = above < 0 ? string.Empty : module.Lines[above].TrimStart(Blanks.Characters);
            if (above < 0 || asWritten[above] || DirectiveIf().IsMatch(code) || DirectiveBranch().IsMatch(code))
            {
                continue;
            }

            // the accessors of a property together, when the setting groups them.
            var grouped = options.GroupRelatedProperties && procedure.MemberKind.IsProperty()
                && endingOn.TryGetValue(above, out var before) && before.MemberKind.IsProperty()
                && string.Equals(before.Name, procedure.Name, StringComparison.OrdinalIgnoreCase);
            yield return new Gap(above, block, grouped ? 0 : emptyLines);
        }
    }

    /// <summary>
    /// The text of a module with indentation edits made to it (<see cref="Indent"/>).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="edits">The edits, none of them overlapping; in any order.</param>
    /// <returns>The text with the edits made, the line ends it keeps as they were.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="edits"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An edit is of a line the text does not have, or of characters its line does not have, or two edits
    /// overlap.</exception>
    /// <remarks>The text is read once, from the first edit to the last: the time it takes grows with the text and the edits, and not with the one times the other.</remarks>
    public static string Apply(string text, IReadOnlyList<IndentationEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(edits);
        if (edits.Count == 0)
        {
            return text;
        }

        var lines = TextLines.Of(text);
        int OffsetOf(int line, int character)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(line);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, lines.Count);
            ArgumentOutOfRangeException.ThrowIfNegative(character);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(character, lines.EndOf(line).Character);
            return lines.Offset(new SourcePosition(line, character));
        }

        // the edits from the first to the last: the text between them is copied as it is.
        var edited = new System.Text.StringBuilder(text.Length);
        var copied = 0;
        foreach (var (start, end, newText) in edits.Select(edit => (Start: OffsetOf(edit.Line, edit.Character), End: OffsetOf(edit.EndLine, edit.EndCharacter), edit.NewText))
            .OrderBy(edit => edit.Start).ThenBy(edit => edit.End))
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(end, start);
            ArgumentOutOfRangeException.ThrowIfLessThan(start, copied);
            edited.Append(text, copied, start - copied).Append(newText);
            copied = end;
        }

        return edited.Append(text, copied, text.Length - copied).ToString();
    }

    // what ends a line, kept by a split: a carriage return and a line feed, or either alone.
    [GeneratedRegex(@"(\r\n|\r|\n)")]
    private static partial Regex LineEnd();

    // the edits that make a line the text it is to have: one for each run of whitespace that is not what it is to be. What is to change otherwise is the whole
    // line replaced, which the engine never asks for but does not fail on.
    private static IEnumerable<IndentationEdit> WhitespaceEdits(int line, string text, string wanted)
    {
        if (text == wanted)
        {
            return [];
        }

        var edits = new List<IndentationEdit>();
        var (at, to) = (0, 0);
        while (at < text.Length || to < wanted.Length)
        {
            if (at < text.Length && to < wanted.Length && !Blanks.Is(text[at]) && !Blanks.Is(wanted[to]))
            {
                if (text[at] != wanted[to])
                {
                    return [new IndentationEdit(line, 0, text.Length, wanted)];
                }

                (at, to) = (at + 1, to + 1);
                continue;
            }

            var (from, into) = (at, to);
            while (at < text.Length && Blanks.Is(text[at]))
            {
                at++;
            }

            while (to < wanted.Length && Blanks.Is(wanted[to]))
            {
                to++;
            }

            if (at == from && to == into)
            {
                return [new IndentationEdit(line, 0, text.Length, wanted)];
            }

            if (text[from..at] != wanted[into..to])
            {
                edits.Add(new IndentationEdit(line, from, at - from, wanted[into..to]));
            }
        }

        return edits;
    }

    // the lines of the text, without what ends them.
    private static string[] LinesOf(string text) => [.. LineEnd().Split(text).Where((_, index) => index % 2 == 0)];

    internal static string[] LinesIn(string text) => LinesOf(text);

    // what ends each line of the text but the last, which nothing ends.
    internal static string[] LineEndsIn(string text) => [.. LineEnd().Split(text).Where((_, index) => index % 2 == 1)];

    // the first and the last line of the statement a line is of, by the line continuations.
    internal static (int First, int Last) StatementAround(string[] lines, int line)
    {
        var module = new ModuleLines(lines);
        var first = line;
        while (module.IsContinuation(first))
        {
            first--;
        }

        return (first, module.HeaderEnd(line));
    }

    // the blanks a line that continues a statement starts with, as Indent has them, from the lines of the statement as they are written: no parse is needed,
    // since what starts the statement is where the level of its first line has it already.
    internal static string ContinuationIndentation(string[] statement, string line, CodeFormattingOptions options)
    {
        var first = statement[0];
        var column = LineNumber().Match(first) is { Success: true } number ? number.Length : first.Length - first.TrimStart(Blanks.Characters).Length;
        var continuation = new Continuation(options, column, isComment: false, isMember: false, IsDeclaration(first));
        for (var index = 0; index < statement.Length; index++)
        {
            continuation.Saw(statement[index], index + 1 < statement.Length ? statement[index + 1] : line);
        }

        var placed = continuation.Place(line, next: null);
        return placed[..(placed.Length - placed.TrimStart(Blanks.Characters).Length)];
    }

    // a comment alone on its line: an apostrophe, or Rem.
    private static bool IsComment(string line) => CommentLine().IsMatch(line);

    // a line its setting puts in column 1, whatever its level: a directive, a bare Debug.Print, Debug.Assert or Stop.
    private static bool IsForcedToColumn1(string line, CodeFormattingOptions options)
    {
        var code = Keyworded(line);
        return (options.ForceCompilerDirectivesInColumn1 && code.StartsWith('#'))
            || (options.ForcesDebugPrintInColumn1 && DebugPrint().IsMatch(code))
            || (options.ForcesDebugAssertInColumn1 && DebugAssert().IsMatch(code))
            || (options.ForcesStopInColumn1 && StopStatement().IsMatch(code));
    }

    // the first blocks of a procedure that are not indented: what comes right after its header, its comments and its declarations in any order, up to the
    // first line that is neither - or an empty one, unless empty lines are ignored there. The first comments of an Enum or a Type too, when it is indented as a
    // procedure is.
    private static bool[] FirstBlocksAtColumn1(ModuleParseResult parse, ModuleLines module, CodeFormattingOptions options, IReadOnlyDictionary<int, DirectiveBlock> splitHeaders,
        Scope scope)
    {
        var atColumn1 = new bool[module.Lines.Length];
        if (parse.SyntaxTree is null || (options.IndentFirstCommentBlock && options.IndentFirstDeclarationBlock))
        {
            return atColumn1;
        }

        foreach (var member in NodesIn(scope).OfType<MemberDeclarationNode>())
        {
            var range = member.SourceLocation.Range;
            var end = module.LastLineOf(range);
            var isProcedure = member.MemberKind.IsProcedure();
            var isEnumOrType = member.MemberKind is MemberKind.Enum or MemberKind.UserDefinedType;
            if (!isProcedure && !(isEnumOrType && options.IndentEnumTypeAsProcedure && !options.IndentFirstCommentBlock))
            {
                continue;
            }

            var headerEnd = splitHeaders.TryGetValue(range.Start.Line, out var header) ? header.End : module.HeaderEnd(range.Start.Line);
            for (var line = headerEnd + 1; line < end; line++)
            {
                var text = module.Lines[line];
                if (Blanks.IsAll(text))
                {
                    if (!options.IgnoreEmptyLinesInFirstBlocks)
                    {
                        break;
                    }

                    continue;
                }

                if (IsComment(text))
                {
                    atColumn1[line] = !options.IndentFirstCommentBlock;
                    continue;
                }

                if (!isProcedure || !Declaration().IsMatch(Keyworded(text)))
                {
                    break;
                }

                // a declaration and the lines it is continued on.
                var last = module.HeaderEnd(line);
                for (; line <= last; line++)
                {
                    atColumn1[line] = !options.IndentFirstDeclarationBlock;
                }

                line = last;
            }
        }

        return atColumn1;
    }

    // the first line of a statement: indented to its level, a line number or a label kept at the start of it, its declaration and its end-of-line comment
    // aligned. The column its code starts at is the statement's.
    private static string StartedText(ModuleLines module, int line, int level, IReadOnlyDictionary<int, int> labels, bool isDeclaration, CodeFormattingOptions options,
        out int column)
    {
        var text = module.Lines[line];
        var indentation = level * options.IndentSpaces;
        column = indentation;
        if (Blanks.IsAll(text))
        {
            // an empty line is left as it is, emptied, or indented to its level, as the setting says.
            return options.EmptyLineHandlingMethod switch
            {
                EmptyLineHandlingMethod.Remove => string.Empty,
                EmptyLineHandlingMethod.Indent => new string(' ', indentation),
                _ => text,
            };
        }

        // a comment alone on its line that is not aligned with the code is where it is written.
        if (!options.AlignCommentsWithCode && IsComment(text))
        {
            return text;
        }

        // a line number or a label in column 1, and the code where the level has it: one space after it at least, and nothing after it when there is no code.
        string prefix;
        int codeAt;
        if (LineNumber().Match(text) is { Success: true } number)
        {
            (prefix, codeAt) = (number.Groups["number"].Value, number.Length);
        }
        else if (labels.TryGetValue(line, out var labelEnd))
        {
            var labelAt = text.Length - text.TrimStart(Blanks.Characters).Length;
            (prefix, codeAt) = (text[labelAt..labelEnd], text.Length - text[labelEnd..].TrimStart(Blanks.Characters).Length);
        }
        else
        {
            (prefix, codeAt) = (string.Empty, text.Length - text.TrimStart(Blanks.Characters).Length);
        }

        var head = prefix.Length == 0 ? new string(' ', indentation)
            : codeAt == text.Length ? prefix
            : prefix + new string(' ', Math.Max(indentation, prefix.Length + 1) - prefix.Length);
        column = head.Length;
        return Aligned(text, head, text[codeAt..], isDeclaration, options);
    }

    // a line as it is to be: its head - its indentation, or its line number and what follows it - then its code, with the As of a declaration and an end-of-line
    // comment where the settings have them. A declaration's line that starts with its As has it in the column of the setting.
    private static string Aligned(string text, string head, string code, bool isDeclaration, CodeFormattingOptions options)
    {
        if (options.AlignDims && isDeclaration)
        {
            if (LeadingAs().IsMatch(code))
            {
                head = new string(' ', Math.Max(options.AlignDimColumn - 1, head.Length));
            }
            else
            {
                code = WithDimAligned(head.Length, code, options);
            }
        }

        return WithCommentAligned(text, head + code, options);
    }

    // what the lines inside an Enum or a Type are: their members, whose continued lines are where they start.
    private static bool[] EnumOrTypeMembers(ModuleParseResult parse, ModuleLines module, Scope scope)
    {
        var members = new bool[module.Lines.Length];
        if (parse.SyntaxTree is null)
        {
            return members;
        }

        foreach (var member in NodesIn(scope).OfType<MemberDeclarationNode>().Where(member => member.MemberKind is MemberKind.Enum or MemberKind.UserDefinedType))
        {
            var range = member.SourceLocation.Range;
            for (var line = module.HeaderEnd(range.Start.Line) + 1; line < module.LastLineOf(range) && line < members.Length; line++)
            {
                members[line] = true;
            }
        }

        return members;
    }

    // the first As of a declaration's line, where the column of the setting has it: a space before it at least.
    private static string WithDimAligned(int column, string code, CodeFormattingOptions options)
    {
        if (FirstAs(code) is not { } at)
        {
            return code;
        }

        var name = code[..at].TrimEnd(Blanks.Characters);
        var gap = Math.Max(options.AlignDimColumn - 1 - column - name.Length, 1);
        return name + new string(' ', gap) + code[at..];
    }

    // where the first As of a line's code is, after what it declares: none in a string literal, a bracketed name, a date literal or a comment.
    private static int? FirstAs(string code)
    {
        var (isCode, _) = Lex(code);
        for (var index = 1; index + 2 < code.Length; index++)
        {
            if (isCode[index] && isCode[index + 1] && Blanks.Is(code[index - 1]) && Blanks.Is(code[index + 2])
                && string.Compare(code, index, "As", 0, 2, StringComparison.OrdinalIgnoreCase) == 0 && code[..index].Trim(Blanks.Characters).Length > 0)
            {
                return index;
            }
        }

        return null;
    }

    // an end-of-line comment where the style of the setting has it: at the column it was at, after the gap it had, after a standard gap, or in a column. A
    // space after the code at least.
    private static string WithCommentAligned(string text, string line, CodeFormattingOptions options)
    {
        if (CommentAt(text) is not { } written || CommentAt(line) is not { } now)
        {
            return line;
        }

        var gap = options.EndOfLineCommentStyle switch
        {
            EndOfLineCommentStyle.Absolute => written.Comment - now.CodeEnd,
            EndOfLineCommentStyle.SameGap => written.Comment - written.CodeEnd,
            EndOfLineCommentStyle.StandardGap => 2 * options.IndentSpaces,
            _ => options.EndOfLineCommentColumnSpaceAlignment - 1 - now.CodeEnd,
        };

        return line[..now.CodeEnd] + new string(' ', Math.Max(gap, 1)) + line[now.Comment..];
    }

    // where the code of a line ends and its end-of-line comment starts: none for a line with no code before its comment - nothing, or its line number alone - or
    // no comment.
    private static (int CodeEnd, int Comment)? CommentAt(string line)
    {
        if (Lex(line).Comment is not { } comment)
        {
            return null;
        }

        var codeEnd = line[..comment].TrimEnd(Blanks.Characters).Length;
        var numbered = LineNumber().Match(line[..comment]) is { Success: true } number && number.Length == comment;
        return codeEnd == 0 || numbered ? null : (codeEnd, comment);
    }

    // what of a line is code, and where its comment starts. A string literal, a bracketed name and a date literal are of one token: what is in them is none of the
    // code, and an apostrophe in them starts no comment. A comment is an apostrophe, or a Rem that starts a statement - at the start of the line, after its line
    // number, after a colon, a Then or an Else - and is the rest of the line: what is in it is no code either.
    private static (bool[] IsCode, int? Comment) Lex(string line)
    {
        var isCode = new bool[line.Length];
        var index = LineNumber().Match(line) is { Success: true } number ? number.Length : 0;
        for (var at = 0; at < index; at++)
        {
            isCode[at] = true;
        }

        var startsStatement = true;
        while (index < line.Length)
        {
            var character = line[index];
            if (character == '\'')
            {
                return (isCode, index);
            }

            if (character == '"')
            {
                var close = line.IndexOf('"', index + 1);
                index = close < 0 ? line.Length : close + 1;
                startsStatement = false;
                continue;
            }

            if (character == '[' || (character == '#' && DateLiteralEnd(line, index) is not null))
            {
                var close = line.IndexOf(character == '[' ? ']' : '#', index + 1);
                index = close < 0 ? line.Length : close + 1;
                startsStatement = false;
                continue;
            }

            if (char.IsLetter(character) || character == '_')
            {
                var end = index;
                while (end < line.Length && (char.IsLetterOrDigit(line[end]) || line[end] == '_'))
                {
                    end++;
                }

                var word = line[index..end];
                if (startsStatement && word.Equals("Rem", StringComparison.OrdinalIgnoreCase) && (end == line.Length || Blanks.Is(line[end])))
                {
                    return (isCode, index);
                }

                for (; index < end; index++)
                {
                    isCode[index] = true;
                }

                startsStatement = word.Equals("Then", StringComparison.OrdinalIgnoreCase) || word.Equals("Else", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            isCode[index] = true;
            if (character == ':')
            {
                startsStatement = index + 1 == line.Length || line[index + 1] != '=';
            }
            else if (!Blanks.Is(character))
            {
                startsStatement = false;
            }

            index++;
        }

        return (isCode, null);
    }

    // the code of a line without its end-of-line comment.
    private static string? CodeWithoutComment(string code) => CommentAt(code) is { } at ? code[..at.CodeEnd] : code;

    // a line that starts a declaration: Dim, Const, Static, or an access modifier that is not a procedure's, a Declare's, an Enum's, a Type's or an Event's.
    private static bool IsDeclaration(string line)
    {
        var code = Keyworded(line);
        return Declaration().IsMatch(code) && !ProcedureKeyword().IsMatch(code) && !NotAVariable().IsMatch(code);
    }

    // the lines the indenter leaves as they are written: a module's header, and its Attribute lines.
    private static bool[] WrittenAsTheyAre(ModuleParseResult parse, ModuleLines module, Scope scope)
    {
        var asWritten = new bool[module.Lines.Length];
        void Keep(int from, int to)
        {
            for (var line = Math.Max(from, 0); line <= to && line < asWritten.Length; line++)
            {
                asWritten[line] = true;
            }
        }

        foreach (var header in scope.IsModule ? parse.Trivia.OfType<ModuleHeaderTriviaNode>() : [])
        {
            Keep(header.SourceLocation.Range.Start.Line, module.LastLineOf(header.SourceLocation.Range));
        }

        if (parse.SyntaxTree is not null)
        {
            foreach (var attribute in NodesIn(scope).OfType<AttributeDirectiveNode>())
            {
                var start = attribute.SourceLocation.Range.Start.Line;
                Keep(start, module.HeaderEnd(start));
            }
        }

        return asWritten;
    }

    // the lines that start with a label, and where the label (and its colon) ends.
    private static Dictionary<int, int> LabelsOf(ModuleParseResult parse, ModuleLines module, Scope scope)
    {
        var labels = new Dictionary<int, int>();
        if (parse.SyntaxTree is null)
        {
            return labels;
        }

        foreach (var label in NodesIn(scope).OfType<LineLabelNode>().Where(label => label is not LineNumberNode))
        {
            var range = label.SourceLocation.Range;
            var text = module.Lines[range.Start.Line];
            if (range.Start.Line == range.End.Line && range.Start.Character == text.Length - text.TrimStart(Blanks.Characters).Length
                && IsLabel(label, module))
            {
                labels[range.Start.Line] = range.End.Character;
            }
        }

        return labels;
    }

    // a label is a name and its colon: what the parser recovered from an error as one - a statement it could not read - is none.
    private static bool IsLabel(LineLabelNode label, ModuleLines module)
    {
        var range = label.SourceLocation.Range;
        var text = module.Lines[range.Start.Line];
        return label is LineNumberNode
            || (range.Start.Line == range.End.Line && range.End.Character <= text.Length && LabelText().IsMatch(text[range.Start.Character..range.End.Character]));
    }

    private static int[] LevelsOf(ModuleParseResult parse, ModuleLines module, CodeFormattingOptions options, IReadOnlyList<DirectiveBlock> blocks,
        IReadOnlyDictionary<int, DirectiveBlock> splitHeaders, Scope scope)
    {
        var levels = new int[module.Lines.Length];
        var covered = new bool[module.Lines.Length];
        void Indent(int from, int to)
        {
            for (var line = Math.Max(from, 0); line <= Math.Min(to, levels.Length - 1); line++)
            {
                levels[line]++;
            }
        }

        if (parse.SyntaxTree is not null)
        {
            foreach (var block in splitHeaders.Values)
            {
                for (var line = block.If; line <= block.End; line++)
                {
                    covered[line] = true;
                }
            }

            // the tree is walked in the order it is written, with a stack of its own: an expression may be nested deeper than the caller's thread has stack for.
            var lastCode = Array.FindLastIndex(module.Lines, line => !Blanks.IsAll(line));
            var pending = new Stack<SyntaxNode>(scope.Roots.Reverse());
            while (pending.TryPop(out var node))
            {
                t_nodes++;
                if (IsCutShort(node, module, lastCode))
                {
                    continue;
                }

                Cover(covered, node, module);
                IndentBodiesOf(node, module, options, splitHeaders, Indent);
                foreach (var child in node.ChildNodes().Reverse())
                {
                    pending.Push(child);
                }
            }
        }

        if (options.IndentCompilerDirectives)
        {
            foreach (var block in blocks.Except(splitHeaders.Values))
            {
                int[] heads = [block.If, .. block.Branches, block.End];
                for (var index = 0; index + 1 < heads.Length; index++)
                {
                    Indent(heads[index] + 1, heads[index + 1] - 1);
                }
            }
        }

        IndentByKeywords(module, covered, levels, options, scope);
        return levels;
    }

    // the lines the statements and declarations of the tree start on: the others are indented by their keywords. A block covers the line of its opener, and
    // what is in it covers its own lines: a body the parser built nothing of is indented by its keywords. So is a statement it kept only as its text, which says
    // nothing of the blocks its keywords open or close (For i = 1 To 2 written outside a procedure).
    private static void Cover(bool[] covered, SyntaxNode node, ModuleLines module)
    {
        if (node is not (StatementNode or MemberDeclarationNode or VariableDeclarationNode or ConstantDeclarationNode or DirectiveNode)
            || node is UnbuiltStatementTriviaNode
            || (node is LineLabelNode label && !IsLabel(label, module)))
        {
            return;
        }

        var start = node.SourceLocation.Range.Start.Line;
        for (var line = start; line <= module.HeaderEnd(start) && line < covered.Length; line++)
        {
            covered[line] = true;
        }
    }

    // a block the parser cut short, recovering from an error: it has no closer, and code follows it - a block not closed yet, as it is typed, is open to the last
    // line. Neither it nor what is in it says where a line is: its lines are indented by their keywords.
    private static bool IsCutShort(SyntaxNode node, ModuleLines module, int lastCode)
    {
        if (node is not (StatementNode or MemberDeclarationNode) || BlockCloser(node) is null)
        {
            return false;
        }

        var range = node.SourceLocation.Range;
        var (start, end) = (range.Start.Line, module.LastLineOf(range));
        return end < lastCode && BodyEnd(node, module, start, end) == end;
    }

    // the blocks of a module that have no closer (its procedures, Enums and Types, and the blocks of their statements), each with the closer it needs, in the
    // order of the tree. A block is closed by a closer on the line it ends on that no block in it closes with: the inner blocks are looked at first, and a line
    // has as many closers as it has statements that start with one (Next j, i: one for each of its names). Within a procedure, only its own blocks: no closer
    // of a line in it closes a block outside of it.
    internal static List<(SyntaxNode Block, string Closer)> UnclosedBlocks(ModuleParseResult parse, string[] lines, Procedure? within = null)
    {
        var unclosed = new List<(SyntaxNode Block, string Closer)>();
        if (parse.SyntaxTree is null || lines.Length == 0)
        {
            return unclosed;
        }

        var module = new ModuleLines(lines);
        var scope = within is { } procedure ? new Scope(procedure.First, procedure.Last, [procedure.Node], IsModule: false) : Scope.Of(parse, lines);
        var blocks = NodesIn(scope).Where(node => node is StatementNode or MemberDeclarationNode && BlockCloser(node) is not null).ToList();
        var taken = new Dictionary<(int Line, string Closer), int>();
        for (var index = blocks.Count - 1; index >= 0; index--)
        {
            var block = blocks[index];
            var closer = BlockCloser(block)!;
            var range = block.SourceLocation.Range;
            var start = range.Start.Line;
            var last = Math.Min(module.LastLineOf(range), lines.Length - 1);
            while (last > start && (Blanks.IsAll(lines[last]) || module.IsContinuation(last)))
            {
                last--;
            }

            taken.TryGetValue((last, closer), out var closed);
            if (closed < ClosersOn(Keyworded(lines[last]), closer))
            {
                taken[(last, closer)] = closed + 1;
            }
            else
            {
                unclosed.Add((block, closer));
            }
        }

        unclosed.Reverse();
        return unclosed;
    }

    // how many blocks the code of a line closes with a closer: one for each statement that starts with it, and for a Next, one for each name it lists.
    private static int ClosersOn(string code, string closer)
    {
        var (isCode, comment) = Lex(code);
        var end = comment ?? code.Length;
        var count = 0;
        for (var index = 0; index < end; index++)
        {
            if (!isCode[index] || !(index == 0 || code[index - 1] == ':') || !StartsWithWords(code, index, closer))
            {
                continue;
            }

            count++;
            if (closer == "Next")
            {
                for (var at = index; at < end && !(isCode[at] && code[at] == ':'); at++)
                {
                    count += isCode[at] && code[at] == ',' ? 1 : 0;
                }
            }
        }

        return count;
    }

    private static void IndentBodiesOf(SyntaxNode node, ModuleLines module, CodeFormattingOptions options, IReadOnlyDictionary<int, DirectiveBlock> splitHeaders,
        Action<int, int> indent)
    {
        var range = node.SourceLocation.Range;
        var start = range.Start.Line;
        var end = module.LastLineOf(range);
        var bodyEnd = BodyEnd(node, module, start, end);
        switch (node)
        {
            case MemberDeclarationNode member when member.MemberKind.IsProcedure() && options.IndentEntireProcedureBody:
                indent((splitHeaders.TryGetValue(start, out var header) ? header.End : module.HeaderEnd(start)) + 1, bodyEnd);
                break;

            case MemberDeclarationNode { MemberKind: MemberKind.Enum or MemberKind.UserDefinedType }:
                indent(module.HeaderEnd(start) + 1, bodyEnd);
                break;

            case IfBlockStatementNode block when end > start:
                Branches(module, start, bodyEnd, [.. block.ElseIfBlocks.Select(StartOf), .. block.ElseBlock is { } elseBlock ? [StartOf(elseBlock)] : Array.Empty<int>()], indent);
                break;

            case SelectCaseStatementNode select when end > start:
                if (options.IndentCase)
                {
                    indent(module.HeaderEnd(start) + 1, bodyEnd);
                }

                int[] clauses = [.. select.CaseExpressionBlocks.Select(StartOf), .. select.CaseElseBlock is { } caseElse ? [StartOf(caseElse)] : Array.Empty<int>()];
                for (var index = 0; index < clauses.Length; index++)
                {
                    indent(module.HeaderEnd(clauses[index]) + 1, index + 1 < clauses.Length ? clauses[index + 1] - 1 : bodyEnd);
                }

                break;

            case ForStatementNode or ForEachStatementNode or DoLoopStatementNode or DoLoopUntilStatementNode or DoLoopWhileStatementNode or DoUntilLoopStatementNode
                or DoWhileLoopStatementNode or WhileWendStatementNode or WithStatementNode when end > module.HeaderEnd(start):
                indent(module.HeaderEnd(start) + 1, bodyEnd);
                break;
        }
    }

    // the last line of a block's body: the line before its closer, which is at the level of the block wherever it is on its line, and starts the statement
    // that closes it however many lines that statement is continued on (Loop Until a And _); the last line of the block when the parser found no closer, as
    // it is typed.
    private static int BodyEnd(SyntaxNode node, ModuleLines module, int start, int end)
    {
        var closer = BlockCloser(node);

        // a node the parser recovered from an error may end past its closer, on the empty lines after it.
        var last = end;
        while (last > start && Blanks.IsAll(module.Lines[last]))
        {
            last--;
        }

        while (last > start && module.IsContinuation(last))
        {
            last--;
        }

        return closer is not null && last > start && HasStatementStartingWith(Keyworded(module.Lines[last]), closer) ? last - 1 : end;
    }

    // the keyword that closes a block: none for a node that is no block.
    private static string? BlockCloser(SyntaxNode node)
        => node switch
        {
            MemberDeclarationNode { MemberKind: MemberKind.Procedure } => "End Sub",
            MemberDeclarationNode { MemberKind: MemberKind.Function } => "End Function",
            MemberDeclarationNode { MemberKind: MemberKind.PropertyGet or MemberKind.PropertyLet or MemberKind.PropertySet } => "End Property",
            MemberDeclarationNode { MemberKind: MemberKind.Enum } => "End Enum",
            MemberDeclarationNode { MemberKind: MemberKind.UserDefinedType } => "End Type",
            IfBlockStatementNode => "End If",
            SelectCaseStatementNode => "End Select",
            ForStatementNode or ForEachStatementNode => "Next",
            DoLoopStatementNode or DoLoopUntilStatementNode or DoLoopWhileStatementNode or DoUntilLoopStatementNode or DoWhileLoopStatementNode => "Loop",
            WhileWendStatementNode => "Wend",
            WithStatementNode => "End With",
            _ => null,
        };

    // whether a statement of a line starts with the words of a keyword: the first, or one after a colon of its code - none in a literal or a comment.
    private static bool HasStatementStartingWith(string code, string words)
    {
        var (isCode, comment) = Lex(code);
        for (var index = 0; index < (comment ?? code.Length); index++)
        {
            if (isCode[index] && (index == 0 || code[index - 1] == ':') && StartsWithWords(code, index, words))
            {
                return true;
            }
        }

        return false;
    }

    // whether code starts at an index with the words of a keyword, whitespace before and between them, and no more of a name after them.
    private static bool StartsWithWords(string code, int at, string words)
    {
        foreach (var word in words.Split(' '))
        {
            while (at < code.Length && Blanks.Is(code[at]))
            {
                at++;
            }

            if (string.Compare(code, at, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) != 0)
            {
                return false;
            }

            at += word.Length;
        }

        return at == code.Length || !(char.IsLetterOrDigit(code[at]) || code[at] == '_');
    }

    private static int StartOf(SyntaxNode node) => node.SourceLocation.Range.Start.Line;

    // the body before the first branch, and each branch's: a branch's line is at the level of the block.
    private static void Branches(ModuleLines module, int start, int bodyEnd, int[] branches, Action<int, int> indent)
    {
        var heads = new[] { start }.Concat(branches.Order()).ToArray();
        for (var index = 0; index < heads.Length; index++)
        {
            indent(module.HeaderEnd(heads[index]) + 1, index + 1 < heads.Length ? heads[index + 1] - 1 : bodyEnd);
        }
    }

    // an #If block: the line of its #If, those of its #ElseIf and #Else, and that of its #End If.
    private sealed record class DirectiveBlock(int If, IReadOnlyList<int> Branches, int End);

    private static List<DirectiveBlock> DirectiveBlocks(ModuleLines module, Scope scope)
    {
        var blocks = new List<DirectiveBlock>();
        var open = new Stack<(int If, List<int> Branches)>();
        for (var line = scope.First; line <= scope.Last; line++)
        {
            if (module.IsContinuation(line))
            {
                continue;
            }

            var code = module.Lines[line].TrimStart(Blanks.Characters);
            if (DirectiveIf().IsMatch(code))
            {
                open.Push((line, []));
            }
            else if (DirectiveBranch().IsMatch(code) && open.Count > 0)
            {
                open.Peek().Branches.Add(line);
            }
            else if (DirectiveEnd().IsMatch(code) && open.Count > 0)
            {
                var (start, branches) = open.Pop();
                blocks.Add(new DirectiveBlock(start, branches, line));
            }
        }

        // an #If with no #End If yet, as it is typed, is open to the last line.
        while (open.Count > 0)
        {
            var (start, branches) = open.Pop();
            blocks.Add(new DirectiveBlock(start, branches, module.Lines.Length));
        }

        return blocks;
    }

    // the procedures whose header is written in the branches of an #If block, around one body: the line each starts on, and its block. A procedure that starts
    // in an #If block and ends after its #End If has its header there.
    private static IEnumerable<(int Member, DirectiveBlock Block)> SplitHeadersOf(Scope scope, ModuleLines module, IReadOnlyList<DirectiveBlock> blocks)
    {
        foreach (var member in NodesIn(scope).OfType<MemberDeclarationNode>()
            .Where(member => member.MemberKind.IsProcedure()))
        {
            var range = member.SourceLocation.Range;
            var (start, end) = (range.Start.Line, module.LastLineOf(range));
            if (blocks.Where(block => block.If < start && start < block.End && end > block.End).MaxBy(block => block.If) is { } header)
            {
                yield return (start, header);
            }
        }
    }

    // a run of lines the tree has no statement of is indented by its keywords, from the level it is at: an opener indents what follows it, a closer ends that.
    private static void IndentByKeywords(ModuleLines module, bool[] covered, int[] levels, CodeFormattingOptions options, Scope scope)
    {
        var depth = 0;
        for (var line = scope.First; line <= scope.Last; line++)
        {
            if (covered[line])
            {
                depth = 0;
                continue;
            }

            var code = Keyworded(module.Lines[line]);
            if (code.Length == 0 || code.StartsWith('\'') || code.StartsWith('#') || module.IsContinuation(line))
            {
                levels[line] += Math.Max(depth, 0);
                continue;
            }

            var (closes, opens) = KeywordsOf(code, options);
            depth = Math.Max(depth - closes, 0);
            levels[line] += depth;
            depth += opens;
        }
    }

    // the code of a line, its line number, an end-of-line comment and the whitespace around it left out. A comment alone on its line is kept.
    private static string Keyworded(string line)
    {
        var code = LineNumber().Match(line) is { Success: true } number ? line[number.Length..] : line.TrimStart(Blanks.Characters);
        return (CodeWithoutComment(code) ?? code).TrimEnd(Blanks.Characters);
    }

    // how many levels a line ends before it, and how many it starts after it.
    private static (int Closes, int Opens) KeywordsOf(string code, CodeFormattingOptions options)
    {
        if (BranchKeyword().IsMatch(code))
        {
            return (1, 1);
        }

        if (CaseKeyword().IsMatch(code))
        {
            return (1, 1);
        }

        if (SelectKeyword().IsMatch(code))
        {
            // the first Case ends a body that is not there: the Select starts one for it, and one more for the Case lines when they are indented.
            return (0, options.IndentCase ? 2 : 1);
        }

        if (EndSelectKeyword().IsMatch(code))
        {
            return (options.IndentCase ? 2 : 1, 0);
        }

        if (CloserKeyword().IsMatch(code))
        {
            return (1, 0);
        }

        if (OpenerKeyword().IsMatch(code) || (ProcedureKeyword().IsMatch(code) && options.IndentEntireProcedureBody))
        {
            return (0, 1);
        }

        return (0, 0);
    }

    // where what a continued line starts with is to be: the anchors of the lines of its statement before it.
    private enum AnchorKind
    {
        // the first argument of an argument list, the one after a comma, a named argument's value: where an argument starts.
        Argument,

        // what an argument list opens on: where it is, once the arguments after a comma are let go.
        ArgumentList,

        // the value an assignment is of.
        Value,

        // what follows the name a statement starts with: a call's arguments.
        AfterName,
    }

    private readonly record struct Anchor(AnchorKind Kind, int Column, int Depth);

    // the lines a statement is continued on, each where what it starts with lines up with the lines before it: with the arguments of the argument list that is
    // open, with the value of an assignment, with what follows the statement's first name - a level further in when there is none of them. A line that starts
    // with an operator has the operator before that column, so that the operands line up, when the setting says so. A declaration's lines are where the
    // declaration starts, and a comment's - the statement's own, a member of an Enum or a Type, or a statement whose lines are not aligned - are too; what a comment
    // is continued on is where the comment is.
    private sealed class Continuation(CodeFormattingOptions options, int column, bool isComment, bool isMember, bool isDeclaration)
    {
        private readonly Stack<Anchor> _anchors = new();
        private int _depth;
        private int? _comment;

        public string Place(string text, string? next)
        {
            if (Blanks.IsAll(text))
            {
                return options.EmptyLineHandlingMethod switch
                {
                    EmptyLineHandlingMethod.Remove => string.Empty,
                    EmptyLineHandlingMethod.Indent => new string(' ', column),
                    _ => text,
                };
            }

            var code = text.TrimStart(Blanks.Characters);
            int at;
            if (!options.AlignContinuations || isComment || isMember)
            {
                at = column;
            }
            else if (_comment is { } comment)
            {
                at = comment;
            }
            else if (IsComment(code))
            {
                at = AnchorColumn();
                _comment = at;
            }
            else if (isDeclaration)
            {
                at = column;
            }
            else
            {
                var operatorAdjust = options.IgnoreOperatorsInContinuations && LeadingOperator().IsMatch(code) ? 2 : 0;
                at = Math.Max(AnchorColumn() - operatorAdjust, 0);
            }

            // what continues a comment is the comment's text, not the declaration's, and none of it is an end-of-line comment.
            var wanted = isComment || _comment is not null ? new string(' ', at) + code : Aligned(text, new string(' ', at), code, isDeclaration, options);
            Saw(wanted, next);
            return wanted;
        }

        // what a line of the statement, as it is to be, says of where its next line goes.
        public void Saw(string line, string? next)
        {
            // a comment's lines are all of its text: none of them says where the next goes.
            if (isComment || _comment is not null)
            {
                return;
            }

            if (CommentAt(line) is { } eol && line.TrimEnd(Blanks.Characters).EndsWith(" _", StringComparison.Ordinal))
            {
                // an end-of-line comment continued on the next line: what follows it is where it is.
                _comment ??= eol.Comment;
            }

            if (IsComment(line) || !options.AlignContinuations)
            {
                return;
            }

            var code = CodeWithoutComment(line) ?? line;
            Scan(code);

            // a line that ends with a comma, or with a named argument's :=, or is followed by one that starts with :=, starts the next argument: where the argument
            // list is. A line that ends with an opening parenthesis starts the list's first argument where the line before it says.
            var ending = code.TrimEnd(Blanks.Characters).TrimEnd('_').TrimEnd(Blanks.Characters);
            if (ending.EndsWith(',') || ending.EndsWith(":=", StringComparison.Ordinal)
                || (next?.TrimStart(Blanks.Characters).StartsWith(":=", StringComparison.Ordinal) ?? false))
            {
                while (_anchors.Count > 0 && _anchors.Peek().Kind == AnchorKind.Argument)
                {
                    _anchors.Pop();
                }
            }
            else if (ending.EndsWith('('))
            {
                for (var pop = 0; pop < 2 && _anchors.Count > 0; pop++)
                {
                    _anchors.Pop();
                }
            }
        }

        // the anchors a line's code sets, from after what it starts with that sets none: its line number, its Set, Let or Declare, its indentation.
        private void Scan(string code)
        {
            var start = IgnoredStart().Match(code).Length;

            // the While or the Until of a Do or a Loop is of its keyword: what follows the two of them is the condition, as what follows an If is.
            if (_anchors.Count == 0 && LoopCondition().Match(code[start..]) is { Success: true } condition)
            {
                start += condition.Length;
                _anchors.Push(new Anchor(AnchorKind.AfterName, start, _depth));
            }

            var (isCode, _) = Lex(code);
            for (var index = start; index < code.Length; index++)
            {
                // a string literal, a bracketed name and a date literal are of one token: what is in them sets no anchor.
                if (!isCode[index])
                {
                    continue;
                }

                var character = code[index];
                switch (character)
                {
                    case '(':
                        _depth++;
                        _anchors.Push(new Anchor(AnchorKind.ArgumentList, index + 1, _depth));
                        _anchors.Push(new Anchor(AnchorKind.Argument, index + 1, _depth));
                        break;
                    case ')':
                        // the list is closed: its anchors, and those of what was in it, are let go.
                        while (_anchors.Count > 0 && _anchors.Peek().Depth >= _depth && _depth > 0)
                        {
                            _anchors.Pop();
                        }

                        _depth = Math.Max(_depth - 1, 0);
                        break;
                    case ',':
                        _anchors.Push(new Anchor(AnchorKind.Argument, NextToken(code, index + 1), _depth));
                        break;
                    case ':' when index + 1 < code.Length && code[index + 1] == '=':
                        _anchors.Push(new Anchor(AnchorKind.Argument, NextToken(code, index + 2), _depth));
                        index++;
                        break;
                    case ':':
                        // another statement on the line: nothing of the one before it is an anchor.
                        _anchors.Clear();
                        _depth = 0;
                        break;
                    case ' ' when string.CompareOrdinal(code, index, " = ", 0, 3) == 0:
                        if (!_anchors.Any(anchor => anchor.Kind is AnchorKind.Value or AnchorKind.AfterName))
                        {
                            _anchors.Push(new Anchor(AnchorKind.Value, index + 3, _depth));
                        }

                        break;
                    case ' ' when index >= 5 && string.Compare(code, index - 5, " Then ", 0, 6, StringComparison.OrdinalIgnoreCase) == 0:
                        // what follows the Then of an If is where the If's condition was.
                        while (_anchors.Count > 1)
                        {
                            _anchors.Pop();
                        }

                        break;
                    case ' ' when _anchors.Count == 0 && index < code.Length - 3:
                        _anchors.Push(new Anchor(AnchorKind.AfterName, index + 1, _depth));
                        break;
                }
            }
        }

        // where the next line starts: the innermost argument, argument list or value; what follows the statement's name; or a level in.
        private int AnchorColumn()
        {
            int? anchored = null;
            int? afterName = null;
            foreach (var anchor in _anchors.Reverse())
            {
                if (anchor.Kind == AnchorKind.AfterName)
                {
                    afterName = anchor.Column;
                }
                else
                {
                    anchored = anchor.Column;
                }
            }

            return anchored ?? afterName ?? column + options.IndentSpaces;
        }

        private static int NextToken(string code, int index)
        {
            while (index < code.Length && code[index] == ' ')
            {
                index++;
            }

            return index;
        }
    }

    // where a date literal that starts at a # ends: at the # that closes it on the line. A # right after a name is its type hint (x#), and one after the
    // keyword of a file statement is a file number (Print #1, Open ... As #1).
    private static int? DateLiteralEnd(string code, int at)
    {
        var before = at - 1;
        if (before >= 0 && (char.IsLetterOrDigit(code[before]) || code[before] is '_' or ')' or ']'))
        {
            return null;
        }

        while (before >= 0 && Blanks.Is(code[before]))
        {
            before--;
        }

        var wordStart = before;
        while (wordStart >= 0 && (char.IsLetterOrDigit(code[wordStart]) || code[wordStart] == '_'))
        {
            wordStart--;
        }

        if (FileStatementKeywords.Contains(code[(wordStart + 1)..(before + 1)]))
        {
            return null;
        }

        var close = code.IndexOf('#', at + 1);
        return close < 0 ? null : close;
    }

    private static readonly HashSet<string> FileStatementKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "Print", "Write", "Input", "Get", "Put", "Close", "As", "Lock", "Unlock", "Seek", "Width",
    };

    [GeneratedRegex(@"^[+&][ \t]")]
    private static partial Regex LeadingOperator();

    // what a line starts with that sets no anchor: its indentation and line number, a Set or a Let, a Declare up to its name.
    [GeneratedRegex(@"^[ \t]*(?:(?:-?\d+|&H[0-9A-F]{1,8}):?[ \t]+)?(?:[LR]?Set[ \t]+|Let[ \t]+|(?:(?:Public|Private)[ \t]+)?Declare[ \t]+(?:PtrSafe[ \t]+)?(?:Function|Sub))?", RegexOptions.IgnoreCase)]
    private static partial Regex IgnoredStart();

    // the lines of a module, and which of them continue the one before.
    private sealed class ModuleLines(string[] lines)
    {
        // whether each line is continued, read the first time it is asked: an indenting of one procedure reads only its own lines. 0 when not read yet.
        private readonly sbyte[] _continued = new sbyte[lines.Length];

        public string[] Lines { get; } = lines;

        public bool IsContinuation(int line) => line > 0 && IsContinuedAt(line - 1);

        // the last line of a statement that starts at a line: the first that is not continued.
        public int HeaderEnd(int line)
        {
            while (line < _continued.Length - 1 && IsContinuedAt(line))
            {
                line++;
            }

            return line;
        }

        private bool IsContinuedAt(int line)
        {
            if (_continued[line] == 0)
            {
                _continued[line] = IsContinued(Lines[line]) ? (sbyte)1 : (sbyte)-1;
            }

            return _continued[line] > 0;
        }

        // the line a node ends on: one that ends at the start of a line ends on the line before it.
        public int LastLineOf(Model.Source.SourceRange range)
            => range.End.Character == 0 && range.End.Line > range.Start.Line ? range.End.Line - 1 : range.End.Line;

        private static bool IsContinued(string line)
        {
            var text = line.TrimEnd(Blanks.Characters);
            return text == "_" || text.EndsWith(" _", StringComparison.Ordinal) || text.EndsWith("\t_", StringComparison.Ordinal);
        }
    }

    [GeneratedRegex(@"^[ \t]*(?<number>(?:-?\d+|&H[0-9A-F]{1,8}):?)(?:[ \t]+|$)", RegexOptions.IgnoreCase)]
    private static partial Regex LineNumber();

    [GeneratedRegex(@"^[\p{L}_][\p{L}\p{N}_]*[ \t]*:$")]
    private static partial Regex LabelText();

    [GeneratedRegex(@"^[ \t]*(?:'|Rem(?:[ \t]|$))", RegexOptions.IgnoreCase)]
    private static partial Regex CommentLine();

    [GeneratedRegex(@"^Debug\.Print\b", RegexOptions.IgnoreCase)]
    private static partial Regex DebugPrint();

    [GeneratedRegex(@"^Debug\.Assert\b", RegexOptions.IgnoreCase)]
    private static partial Regex DebugAssert();

    [GeneratedRegex(@"^Stop[ \t]*(?:$|:|')", RegexOptions.IgnoreCase)]
    private static partial Regex StopStatement();

    [GeneratedRegex(@"^(?:Do|Loop)[ \t]+(?:While|Until)[ \t]+", RegexOptions.IgnoreCase)]
    private static partial Regex LoopCondition();

    [GeneratedRegex(@"^(Dim|Const|Static|Public|Private|Global)[ \t]", RegexOptions.IgnoreCase)]
    private static partial Regex Declaration();

    [GeneratedRegex(@"^((Public|Private|Friend|Global)[ \t]+)?(Declare|Enum|Type|Event|Implements)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NotAVariable();

    [GeneratedRegex(@"^As[ \t]", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingAs();

    [GeneratedRegex(@"^#If[ \t].+[ \t]Then\b", RegexOptions.IgnoreCase)]
    private static partial Regex DirectiveIf();

    [GeneratedRegex(@"^#(ElseIf[ \t]|Else\b)", RegexOptions.IgnoreCase)]
    private static partial Regex DirectiveBranch();

    [GeneratedRegex(@"^#End[ \t]*If\b", RegexOptions.IgnoreCase)]
    private static partial Regex DirectiveEnd();

    [GeneratedRegex(@"^(ElseIf[ \t].*[ \t]Then|Else:?)$", RegexOptions.IgnoreCase)]
    private static partial Regex BranchKeyword();

    [GeneratedRegex(@"^Case[ \t]", RegexOptions.IgnoreCase)]
    private static partial Regex CaseKeyword();

    [GeneratedRegex(@"^Select[ \t]+Case[ \t]", RegexOptions.IgnoreCase)]
    private static partial Regex SelectKeyword();

    [GeneratedRegex(@"^End[ \t]+Select\b", RegexOptions.IgnoreCase)]
    private static partial Regex EndSelectKeyword();

    [GeneratedRegex(@"^(End[ \t]+(If|With|Sub|Function|Property|Enum|Type)\b|Next\b|Loop\b|Wend\b)", RegexOptions.IgnoreCase)]
    private static partial Regex CloserKeyword();

    [GeneratedRegex(@"^(If[ \t].*[ \t]Then|With[ \t]|For[ \t]|Do\b|While[ \t]|((Public|Private)[ \t]+)?(Enum|Type)[ \t])", RegexOptions.IgnoreCase)]
    private static partial Regex OpenerKeyword();

    [GeneratedRegex(@"^((Public|Private|Friend)[ \t]+)?(Static[ \t]+)?(Sub|Function|Property[ \t]+(Get|Let|Set))[ \t]", RegexOptions.IgnoreCase)]
    private static partial Regex ProcedureKeyword();
}
