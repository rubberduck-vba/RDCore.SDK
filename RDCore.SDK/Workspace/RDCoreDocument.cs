using RDCore.SDK.Model.AST;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.Source;

namespace RDCore.SDK.Workspace;

/// <summary>
/// A source file and the modules it holds: its own module, which is what is outside every block, and the module of each of its blocks
/// (<see cref="ModuleParseResult.BlockModules"/>).
/// </summary>
/// <remarks>
/// A client edits files, and the platform compiles modules. A file of one module is its own module, addressed by the file's URI. A block's module is
/// addressed under it, by the file's URI with the module's name as one more segment (<see cref="BlockUri"/>): <c>file:///c:/ws/Backup.vbs/Logger</c>.
/// That is no file on disk, so what is decided by a file (its language, whether it is a script, the extension it has) is decided by the file the module is
/// in (<see cref="FileOf(string)"/>).
/// </remarks>
/// <param name="File">The file's URI.</param>
/// <param name="Parse">The file's parse: its own module, and its blocks' modules.</param>
public sealed record class RDCoreDocument(Uri File, ModuleParseResult Parse)
{
    /// <summary>
    /// The address of every module of the file: the file's own first, then each block's, in the order they are written.
    /// </summary>
    public IEnumerable<Uri> ModuleUris => [File, .. Parse.BlockModules.Select(block => block.Uri)];

    /// <summary>
    /// The module a position of the file is in: the block whose range holds it, its end included, and the file's own module otherwise.
    /// </summary>
    /// <param name="position">A position in the file.</param>
    /// <returns>The address of the module: a block's (<see cref="BlockUri"/>), or the file's.</returns>
    public Uri ModuleAt(SourcePosition position)
        => Parse.BlockModules.FirstOrDefault(block => block.Range.Contains(position) || block.Range.End == position)?.Uri ?? File;

    /// <summary>
    /// The tree of one of the file's modules.
    /// </summary>
    /// <param name="module">The address of the module: the file's, or a block's.</param>
    /// <returns>The module's tree; <see langword="null"/> when the file holds no module at that address, or its own module could not be read.</returns>
    public ModuleNode? SyntaxTreeOf(Uri module)
        => module == File ? Parse.SyntaxTree : Parse.BlockModules.FirstOrDefault(block => block.Uri == module)?.SyntaxTree;

    /// <summary>
    /// The parse of one of the file's modules: its tree, and what of the file's trivia, directives and syntax errors is that module's.
    /// </summary>
    /// <remarks>
    /// The file's parse holds the trivia (<see cref="ModuleParseResult.Trivia"/>), the directives (<see cref="ModuleParseResult.PrecompilerTrivia"/>) and the
    /// syntax errors (<see cref="ModuleParseResult.SyntaxErrors"/>) of all its modules. An item is the module's whose lines hold its start: a block's module
    /// has the lines between its header and its end, and the comment lines directly above its header, which hold the annotations of the block's module
    /// (<see cref="Annotations.GetHeaderAnnotations"/>). Those comment lines end, going up from the header, at a blank line, a line of code (a comment
    /// written after code included), a directive's line, or a line of another block, its header and its end line included.
    /// The file's own module has every other line. An item that runs on past the module's lines (a <c>#If</c> left open) is still the module's it starts in.
    /// The header and the end lines of a block (<see cref="BlockBoundaryTriviaNode"/>) are the file's, and no module's: a comment on either is the file's own
    /// module's. Positions are the file's, as in the file's parse.
    /// <para>
    /// A block's module has the file's <see cref="ModuleParseResult.LineEnding"/> and <see cref="ModuleParseResult.DeadBranches"/>, and no
    /// <see cref="ModuleParseResult.Designer"/>; the file's own module has the file's line ending, dead branches and designer. Neither has
    /// <see cref="ModuleParseResult.BlockModules"/>. The module's <see cref="ModuleParseResult.First"/> is the file's, cut by the same rule: the module's part
    /// of the parse of the text as written. A block's module has its block's range (<see cref="ModuleParseResult.BlockRange"/>), and the file's own module
    /// none. A file with no block has the file's parse as its own module's.
    /// </para>
    /// </remarks>
    /// <param name="module">The address of the module: the file's (<see cref="File"/>), or a block's (<see cref="BlockUri"/>).</param>
    /// <returns>
    /// The module's parse; <see langword="null"/> when the file holds no module at that address. When two blocks have one name, the first block's.
    /// </returns>
    public ModuleParseResult? ParseOf(Uri module)
    {
        if (Parse.BlockModules.IsEmpty)
        {
            return module == File ? Parse : null;
        }

        var block = Parse.BlockModules.FirstOrDefault(each => each.Uri == module);
        if (block is null && module != File)
        {
            return null;
        }

        var headerComments = HeaderCommentLines();
        bool IsBlocks(BlockModule each, SourcePosition start)
            => IsInside(each, start) || (start.Line >= headerComments[each] && start.Line < each.Range.Start.Line);
        bool Holds(SourcePosition start) => block is null
            ? !Parse.BlockModules.Any(each => IsBlocks(each, start))
            : IsBlocks(block, start);

        return new ModuleParseResult
        {
            SyntaxTree = block is null ? Parse.SyntaxTree : block.SyntaxTree,
            Trivia = [.. Parse.Trivia.Where(node => node is not BlockBoundaryTriviaNode && Holds(node.SourceLocation.Range.Start))],
            PrecompilerTrivia = [.. Parse.PrecompilerTrivia.Where(node => Holds(node.SourceLocation.Range.Start))],
            SyntaxErrors = [.. Parse.SyntaxErrors.Where(error => Holds(error.Location.Range.Start))],
            LineEnding = Parse.LineEnding,
            DeadBranches = Parse.DeadBranches,
            Designer = block is null ? Parse.Designer : null,
            BlockRange = block?.Range,
            BlockLines = block is null
                ? [.. Parse.BlockModules.Select(each => new SourceRange(new SourcePosition(headerComments[each], 0), each.Range.End))]
                : [],
            // the parse of the text as written is sliced by the same rule: the module's part of it.
            First = Parse.First is { } first ? new RDCoreDocument(File, first).ParseOf(module) : null,
        };
    }

    /// <summary>
    /// The name of one of the file's modules, as RD-VBA names a module (<strong>MS-VBAL §4.2</strong>). The file's own module is named by its
    /// <c>Attribute VB_Name</c> (<see cref="ModuleNodeExtensions.GetDeclaredName"/>), or by the file's name without its extension when it declares none
    /// or could not be read (<see cref="ModuleName.FromFileName"/>), as <see cref="ModuleName.Resolve"/> names it from the file's text. A block's module
    /// is named by its header (<see cref="BlockModule.Name"/>).
    /// </summary>
    /// <param name="module">The address of the module: the file's (<see cref="File"/>), or a block's (<see cref="BlockUri"/>).</param>
    /// <returns>
    /// The module's name; <see langword="null"/> when the file holds no module at that address. When two blocks have one name, the first block's.
    /// </returns>
    public string? NameOf(Uri module)
        => module == File
            ? Parse.SyntaxTree?.GetDeclaredName() ?? ModuleName.FromFileName(File.IsAbsoluteUri ? File.LocalPath : File.OriginalString)
            : Parse.BlockModules.FirstOrDefault(block => block.Uri == module)?.Name;

    /// <summary>
    /// The kind of one of the file's modules: a block's module is its block's (<see cref="BlockModule.Kind"/>), and the file's own module is read from the
    /// file's parse (<see cref="ModuleKinds.Of(ModuleParseResult, string?)"/>): a class module when the file has a <c>VERSION</c> header or a designer, or
    /// is the code of an RDForms form, and a standard module otherwise.
    /// </summary>
    /// <remarks>
    /// A document holds no project entry, so a host's document module reads as its header says. A host that has the project and the text asks
    /// <see cref="ModuleKinds.Of(RDCoreModule?, string?)"/>, which knows a document module.
    /// </remarks>
    /// <param name="module">The address of the module: the file's (<see cref="File"/>), or a block's (<see cref="BlockUri"/>).</param>
    /// <returns>
    /// The module's kind; <see langword="null"/> when the file holds no module at that address. When two blocks have one name, the first block's.
    /// </returns>
    public ModuleType? KindOf(Uri module)
        => module == File
            ? ModuleKinds.Of(Parse, File.IsAbsoluteUri ? File.LocalPath : File.OriginalString)
            : Parse.BlockModules.FirstOrDefault(block => block.Uri == module)?.Kind;

    // whether a position is on a line between a block's header and its end.
    private static bool IsInside(BlockModule block, SourcePosition position)
        => position.Line > block.Range.Start.Line && position.Line < block.Range.End.Line;

    // the first of the comment lines directly above each block's header: no blank line and no code is between them and the header, and no code is before
    // the comment on its line. A block with none has its header's line. Code is what the file's own tree writes (CodeLines), a directive's line, a header
    // or an end line, and the lines of a block.
    private Dictionary<BlockModule, int> HeaderCommentLines()
    {
        var comments = new HashSet<int>();
        var code = new HashSet<int>();
        foreach (var node in Parse.Trivia)
        {
            var range = node.SourceLocation.Range;
            var lines = node is CommentTriviaNode ? comments : node is BlockBoundaryTriviaNode ? code : null;
            for (var line = range.Start.Line; lines is not null && line <= range.End.Line; line++)
            {
                lines.Add(line);
            }
        }

        foreach (var child in Parse.SyntaxTree?.Children ?? [])
        {
            code.UnionWith(CodeLines(child));
        }

        code.UnionWith(Parse.PrecompilerTrivia.Select(directive => directive.SourceLocation.Range.Start.Line));
        var first = new Dictionary<BlockModule, int>(ReferenceEqualityComparer.Instance);
        foreach (var block in Parse.BlockModules)
        {
            var line = block.Range.Start.Line;
            while (line > 0 && comments.Contains(line - 1) && !code.Contains(line - 1)
                && !Parse.BlockModules.Any(each => IsInside(each, new SourcePosition(line - 1, 0))))
            {
                line--;
            }

            first[block] = line;
        }

        return first;
    }

    // the lines a node of the file's own tree writes code on. A script's procedure (ProgramEntryPoint.ScriptName) writes its code on its statements'
    // lines, and none when the script has no code: its range runs from its first statement to its last, across the blocks and the comments between them,
    // and is of no width where the file starts when there is none.
    private static IEnumerable<int> CodeLines(SyntaxNode node)
    {
        var range = node.SourceLocation.Range;
        return node is MemberDeclarationNode { MemberKind: MemberKind.Procedure, Name: ProgramEntryPoint.ScriptName }
            ? node.Children.SelectMany(CodeLines)
            : Enumerable.Range(range.Start.Line, range.End.Line - range.Start.Line + 1);
    }

    /// <inheritdoc cref="FileBlocks.BlockUri(Uri, string)"/>
    public static Uri BlockUri(Uri file, string name) => FileBlocks.BlockUri(file, name);

    /// <inheritdoc cref="FileBlocks.FileOf(Uri)"/>
    public static Uri FileOf(Uri module) => FileBlocks.FileOf(module);

    /// <inheritdoc cref="FileBlocks.FileOf(string)"/>
    public static string FileOf(string path) => FileBlocks.FileOf(path);
}
