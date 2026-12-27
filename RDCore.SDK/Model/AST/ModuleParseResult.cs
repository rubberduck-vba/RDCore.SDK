using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.Errors;
using RDCore.SDK.Workspace.Forms;
using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace RDCore.SDK.Model.AST;

public record class ModuleParseResult
{
    public static ModuleParseResult Success(ModuleNode node) => new() { SyntaxTree = node };

    public ModuleNode? SyntaxTree { get; init; }
    public ImmutableArray<SyntaxNode> PrecompilerTrivia { get; init; } = [];

    /// <summary>
    /// The source of the module that is not code, in the order it is written: the <c>.cls</c> file header (<see cref="ModuleHeaderTriviaNode"/>),
    /// comments (<see cref="CommentTriviaNode"/>) and the annotations in them (<see cref="AnnotationTriviaNode"/>, inside the range of the comment that holds them),
    /// the unary <c>+</c> signs, which the VBE erases (<see cref="ErasedPlusTriviaNode"/>), and the line continuations (<see cref="LineContinuationTriviaNode"/>).
    /// </summary>
    /// <remarks>
    /// Together with <see cref="SyntaxTree"/> and <see cref="PrecompilerTrivia"/> it accounts for every token of the source, which is what a formatter
    /// or an exporter needs to write the module back out. Trivia is not among the children of the syntax nodes, since it can be written anywhere.
    /// <para>
    /// A file that has blocks (<see cref="BlockModules"/>) has the trivia of all its modules here, and the header and the end line of each block
    /// (<see cref="BlockBoundaryTriviaNode"/>), which no module's tree holds.
    /// </para>
    /// </remarks>
    public ImmutableArray<SyntaxNode> Trivia { get; init; } = [];
    public ImmutableArray<VBSyntaxErrorInfo> SyntaxErrors { get; init; } = [];

    /// <summary>
    /// The characters the lines of the module's text end with: <c>"\r\n"</c>, <c>"\n"</c> or <c>"\r"</c>, as the first line of the text ends; <c>"\r\n"</c>
    /// for a text of one line.
    /// </summary>
    /// <remarks>
    /// An edit that writes lines of its own ends them with it, so that they end the way the lines around them do (<see cref="Extensibility.Diagnostics.LineEdits"/>).
    /// A text whose lines do not all end the same way has the ending of its first line. The parser sets it, from the text it reads.
    /// </remarks>
    public string LineEnding { get; init; } = "\r\n";

    /// <summary>
    /// What the module's designer declares, when the module is a form module: the form's class and its controls, read from the module's designer block and
    /// its companion <c>.frx</c> file (<see cref="FormDesigner.Read(string?, ReadOnlyMemory{byte})"/>); <c>null</c> for any other module, and for a form whose
    /// designer data cannot be read.
    /// </summary>
    /// <remarks>
    /// The parser, which reads text alone, never sets it: the language server, which has the companion file, does, on the parse it caches. It travels with the
    /// parse to the host, whose checks of the module's declarations need to know the names its controls take.
    /// </remarks>
    public FormDescriptor? Designer { get; init; }

    /// <summary>
    /// The modules that blocks of the file declare (<c>Class Name ... End Class</c>, <c>Module Name ... End Module</c>), in the order they are written; empty
    /// for a file that has none, which is every file of one module.
    /// </summary>
    /// <remarks>
    /// <see cref="SyntaxTree"/> is the file's own module: what is outside every block. <see cref="Trivia"/>, <see cref="PrecompilerTrivia"/>,
    /// <see cref="SyntaxErrors"/> and <see cref="LineEnding"/> are the whole file's, the blocks' included. Positions in a block's tree are positions in the
    /// file. <see cref="Workspace.RDCoreDocument"/> maps the file to its modules and back.
    /// </remarks>
    public ImmutableArray<BlockModule> BlockModules { get; init; } = [];

    /// <summary>
    /// Where the block that declares the module is in its file (<see cref="BlockModule.Range"/>), from the start of its header to the end of its
    /// <c>End Class</c> or <c>End Module</c>, when this is the parse of a block's module (<see cref="Workspace.RDCoreDocument.ParseOf"/>);
    /// <see langword="null"/> for the parse of a file, and for a file's own module.
    /// </summary>
    /// <remarks>
    /// The lines of a block's module are those between its header and its end: what an edit adds to the module is written on them, before the end line
    /// (<see cref="Semantics.Refactoring.DeclarationEdits.SectionEnd"/>).
    /// </remarks>
    public Source.SourceRange? BlockRange { get; init; }

    /// <summary>
    /// The lines of the file's blocks, each from the comment lines above its header that are its own to the end of its <c>End Class</c> or
    /// <c>End Module</c>, when this is the parse of a file's own module (<see cref="Workspace.RDCoreDocument.ParseOf"/>): lines the module does not have,
    /// though nothing of it is written on them. Empty for the parse of a file, and for a block's module, whose lines are those inside
    /// <see cref="BlockRange"/>.
    /// </summary>
    public ImmutableArray<Source.SourceRange> BlockLines { get; init; } = [];

    /// <summary>
    /// The parse of the module as written, every branch of its conditional compilation read, when this parse is of its live lines instead: a block that opens
    /// in one branch and closes after the <c>#End If</c> is a block of the live lines, and of no others (<strong>MS-VBAL §3.4</strong>: conditional
    /// compilation is applied to the lines, before the syntax). <see langword="null"/> for a parse of the text as written, which is every parse of a module
    /// with no such block.
    /// </summary>
    /// <remarks>
    /// This parse has nothing of the lines of an excluded branch: they are blank, and every position is what it is in the text. What those branches declare
    /// and write is in the tree of <see cref="First"/>. The two trees number their nodes from the start, so a node of one is never the node of the other: a
    /// node is told from its position. <see cref="PrecompilerTrivia"/> is the one of the text as written.
    /// </remarks>
    public ModuleParseResult? First { get; init; }

    /// <summary>
    /// The branches of the module's <c>#If</c> blocks that are not live, each where it is in the file it is written in (<strong>MS-VBAL §3.4</strong>): what
    /// they declare is in <see cref="SyntaxTree"/>, and is not part of the module. Empty when every branch is live, and when nobody has said which are.
    /// </summary>
    /// <remarks>
    /// The parser reads every branch and never sets it: whoever chooses a module's parse does, once it knows the dead branches
    /// (<see cref="WithExcludedDirectives"/>), so that whoever reads the module's declarations can tell the live ones (<see cref="DeadBranchAt"/>). The two
    /// meanings of an empty list need not be told apart to choose among the declarations of a name that is written in two branches of a block: at most one of
    /// the branches is live, so another is in the list once the branches are known.
    /// <para>
    /// The parse of a block's module (<see cref="BlockRange"/>) has the dead branches of its whole file, as positions in its tree are the file's.
    /// </para>
    /// <para>
    /// It is not written when the parse is serialized: the environment host evaluates the directives itself.
    /// </para>
    /// </remarks>
    [JsonIgnore]
    public ImmutableArray<Source.SourceLocation> DeadBranches { get; init; } = [];

    public bool IsSuccess => SyntaxTree is not null && SyntaxErrors.Length == 0;

    /// <summary>
    /// The parse with the directives of <see cref="SyntaxTree"/> and of each of <see cref="BlockModules"/> marked as
    /// <see cref="ModuleNodeExtensions.WithExcludedDirectives"/> marks them (<strong>MS-VBAL §3.4</strong>), and with <paramref name="dead"/> as its
    /// <see cref="DeadBranches"/>. <see cref="First"/> is left as it is.
    /// </summary>
    /// <param name="dead">Where the branches that are not live are, each in the file it is written in. One of a file that this is not the parse of is left
    /// out. Empty when every branch is live.</param>
    /// <returns>A copy of the parse with the directives marked and the dead branches it is given; this instance when every directive and
    /// <see cref="DeadBranches"/> already say what <paramref name="dead"/> says.</returns>
    /// <remarks>
    /// The locations are positions of this parse. For a parse of the module as edited, whose positions are not those the branches were evaluated at, they are
    /// what <c>ConditionalCompilationBlocks.DeadLocations</c> gives of the edited parse's own blocks: the parse takes them, and keeps them.
    /// </remarks>
    public ModuleParseResult WithExcludedDirectives(IReadOnlyCollection<Source.SourceLocation> dead)
    {
        var marked = WithEachTree(ModuleNodeExtensions.WithExcludedDirectives, dead);
        ImmutableArray<Source.SourceLocation> own = dead.Count == 0 ? [] : [.. dead.Where(branch => IsOfFile(branch.Uri))];
        return own.AsSpan().SequenceEqual(DeadBranches.AsSpan()) ? marked : marked with { DeadBranches = own };
    }

    /// <summary>
    /// The one of the <see cref="DeadBranches"/> that holds what is written at a location, which is then not part of the module
    /// (<strong>MS-VBAL §3.4</strong>).
    /// </summary>
    /// <param name="location">Where it is written: its file, and the start of its range. Both ends of a branch are in it.</param>
    /// <returns>The branch, the first of the list when several hold the location; <see langword="null"/> when none does, which is everywhere when the list is
    /// empty.</returns>
    public Source.SourceLocation? DeadBranchAt(Source.SourceLocation location)
    {
        foreach (var branch in DeadBranches)
        {
            if (ModuleNodeExtensions.Holds(branch, location))
            {
                return branch;
            }
        }

        return null;
    }

    // whether a file is the one this is the parse of: the trees of its blocks are in it too, and are all there is when its own could not be read.
    private bool IsOfFile(Uri file)
        => SyntaxTree?.SourceLocation.Uri == file || BlockModules.Any(block => block.SyntaxTree.SourceLocation.Uri == file);

    /// <summary>
    /// The parse with the procedures of <see cref="SyntaxTree"/> and of each of <see cref="BlockModules"/> given their live headers, as
    /// <see cref="ModuleNodeExtensions.WithLiveHeaders"/> gives them (<strong>MS-VBAL §3.4</strong>). <see cref="First"/> is left as it is.
    /// </summary>
    /// <param name="dead">Where the branches that are not live are, each in the file it is written in. Empty when every branch is live.</param>
    /// <returns>A copy of the parse with the live headers in place; this instance when no procedure takes another header.</returns>
    public ModuleParseResult WithLiveHeaders(IReadOnlyCollection<Source.SourceLocation> dead) => WithEachTree(ModuleNodeExtensions.WithLiveHeaders, dead);

    // the parse with its own tree and each block's as the function makes them of the dead branches; this instance when it returns each tree it is given.
    private ModuleParseResult WithEachTree(
        Func<ModuleNode, IReadOnlyCollection<Source.SourceLocation>, ModuleNode> made, IReadOnlyCollection<Source.SourceLocation> dead)
    {
        ArgumentNullException.ThrowIfNull(dead);

        var tree = SyntaxTree is { } own ? made(own, dead) : null;
        ImmutableArray<BlockModule>.Builder? blocks = null;
        for (var index = 0; index < BlockModules.Length; index++)
        {
            var block = BlockModules[index];
            var ofBlock = made(block.SyntaxTree, dead);
            if (!ReferenceEquals(ofBlock, block.SyntaxTree))
            {
                blocks ??= BlockModules.ToBuilder();
                blocks[index] = block with { SyntaxTree = ofBlock };
            }
        }

        return ReferenceEquals(tree, SyntaxTree) && blocks is null
            ? this
            : this with { SyntaxTree = tree, BlockModules = blocks?.ToImmutable() ?? BlockModules };
    }
}
