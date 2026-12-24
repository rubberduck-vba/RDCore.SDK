using RDCore.SDK.Extensibility.Annotations;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Values.Intrinsic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace RDCore.SDK.Model.AST;

/// <summary>
/// The comment annotations of a parsed module (<strong>RD-VBAL §3.0.1.1</strong>), each bound to its one target: the module, or the declaration it is
/// written above.
/// </summary>
/// <remarks>
/// An annotation is trivia (<see cref="ModuleParseResult.Trivia"/>), which no node of the tree holds, so these readers take the whole parse. For a file that
/// has blocks, they take the parse of one module (<see cref="Workspace.RDCoreDocument.ParseOf"/>), which holds that module's trivia alone.
/// <para>
/// Where an annotation is written says what it can annotate: the module, in the module's declarations section or above a block's header; a member, directly
/// above the declaration of a procedure, a <c>Declare</c> or an <c>Event</c>; a variable or a constant, directly above one of the module's. Written on the
/// last lines of the declarations section, directly above the first procedure or above a variable, an annotation could annotate the module or that
/// declaration. An annotation has one target, never two, so what the annotation is decides: the catalogue says what each one annotates
/// (<see cref="AnnotationDeclaration.Targets"/>).
/// </para>
/// <list type="bullet">
/// <item>
/// An annotation the catalogue declares binds to the declaration it is written above when it annotates that kind of declaration, else to the module when it
/// is written where it can annotate the module and it annotates modules, else to nothing: written where its target is not, it is misplaced.
/// <c>'@Folder</c> right above the first procedure is the module's, and <c>'@Description</c> there is the procedure's.
/// </item>
/// <item>
/// An annotation the catalogue does not declare binds to the declaration it is written above, else to the module. An annotation on the last line of the
/// declarations section binds to the first procedure "instead of the module itself" (<strong>RD-VBAL §3.0.1.1</strong>): the declaration is the nearer
/// target.
/// </item>
/// </list>
/// <para>
/// Directly above an <c>Enum</c>, a <c>Type</c> or a statement that declares nothing (<c>Option Explicit</c>), an annotation annotates no declaration:
/// written in the declarations section, it is the module's.
/// </para>
/// </remarks>
public static class Annotations
{
    /// <summary>
    /// The name of the legacy Rubberduck annotation <c>'@Ignore</c>, without the <c>@</c>: deprecated, and kept as a suppression of the codes it lists
    /// (<strong>RD-VBAL §2.6.4</strong>). It suppresses them in the whole file when the file is one module, in a block's module when it is written directly
    /// above the block's header, and nowhere else (<see cref="GetSuppressionAnnotations"/>).
    /// </summary>
    public const string IgnoreAnnotation = "Ignore";

    /// <summary>
    /// The name of the legacy Rubberduck annotation <c>'@IgnoreModule</c>, without the <c>@</c>: deprecated, and kept as a suppression of the codes it
    /// lists in the module it is written in (<strong>RD-VBAL §2.6.4</strong>, <see cref="GetSuppressionAnnotations"/>).
    /// </summary>
    public const string IgnoreModuleAnnotation = "IgnoreModule";

    private const string ObsoleteArgumentReader = "It reads no declaration, and gives null alike for a missing argument and one of another kind. Read the "
        + "annotation against its declaration (AnnotationDeclaration.Bind, AnnotationCatalogue.Bind), which reads each argument by its parameter's kind "
        + "and reports every mismatch.";

    /// <summary>
    /// The annotations of the module: those written in its declarations section that bind to it, in the order they are written.
    /// </summary>
    /// <param name="parse">The module's parse.</param>
    /// <param name="catalogue">The annotations the platform knows, which say what each annotation annotates.</param>
    /// <returns>
    /// Each annotation that no procedure of its file starts at or before, and that binds to the module rather than to the declaration it is written above
    /// (<see cref="Annotations"/>); empty when the module has no tree. In a tree that holds the nodes of several files, each annotation is in the
    /// declarations section of its own file, as each node's <see cref="Source.SourceLocation.Uri"/> says.
    /// </returns>
    /// <remarks>
    /// The module of a block of a file (<see cref="BlockModule"/>) has module annotations outside it too: those on the comment lines directly above its
    /// header (<see cref="GetHeaderAnnotations"/>), which its parse holds (<see cref="Workspace.RDCoreDocument.ParseOf"/>). They come first, as they are
    /// written first, and they are never a member's.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="catalogue"/> is <see langword="null"/>.</exception>
    public static ImmutableArray<AnnotationTriviaNode> GetModuleAnnotations(this ModuleParseResult parse, AnnotationCatalogue catalogue)
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        var places = PlacesOf(parse);
        return [.. places.InDeclarationsSection.Where(annotation
            => TargetOf(annotation, places.Below.GetValueOrDefault(annotation), inDeclarationsSection: true, catalogue) is AnnotationTargets.Module)];
    }

    /// <summary>
    /// The annotations of each comment line of the parse that has any: the annotation list of the line (<strong>RD-VBAL §3.0.1.1.1</strong>).
    /// </summary>
    /// <param name="parse">The parse of a module or of a file.</param>
    /// <returns>
    /// For each comment that holds an annotation, in the order of the parse's <see cref="ModuleParseResult.Trivia"/>, its annotations in the order they are
    /// written, whatever each one annotates. A comment that line continuations carry over several lines is one line. A comment with no annotation is not
    /// listed.
    /// </returns>
    /// <remarks>
    /// The annotations of a line share its comment and the text left over after them (<see cref="AnnotationTriviaNode.Leftover"/>), so a consumer that
    /// reports that text once reads them together. An annotation is in the comment that is written on its line: a comment runs to the end of its line, so no
    /// line has two.
    /// </remarks>
    public static ImmutableArray<ImmutableArray<AnnotationTriviaNode>> GetAnnotationLines(this ModuleParseResult parse)
    {
        var annotations = parse.Trivia.OfType<AnnotationTriviaNode>()
            .ToLookup(annotation => (annotation.SourceLocation.Uri, annotation.SourceLocation.Range.Start.Line));
        return [.. parse.Trivia.OfType<CommentTriviaNode>().Select(comment => AnnotationsIn(comment.SourceLocation)).Where(line => !line.IsEmpty)];

        // found by line rather than by the order of the trivia.
        ImmutableArray<AnnotationTriviaNode> AnnotationsIn(SourceLocation comment)
            => [.. Enumerable.Range(comment.Range.Start.Line, comment.Range.End.Line - comment.Range.Start.Line + 1)
                .SelectMany(line => annotations[(comment.Uri, line)])
                .OrderBy(annotation => annotation.SourceLocation.Range.Start)];
    }

    /// <summary>
    /// The annotations written in the module's declarations section, in the order they are written: the ones that can annotate the module, whether or not
    /// they do (<see cref="GetModuleAnnotations"/>).
    /// </summary>
    /// <param name="parse">The module's parse.</param>
    internal static ImmutableArray<AnnotationTriviaNode> InDeclarationsSection(this ModuleParseResult parse) => PlacesOf(parse).InDeclarationsSection;

    /// <summary>
    /// The annotations written on the comment lines directly above the header of a block's module (<c>Class Name</c>, <c>Module Name</c>), in the order
    /// they are written: the module annotations of the block that are outside it.
    /// </summary>
    /// <param name="parse">The parse of the block's module (<see cref="Workspace.RDCoreDocument.ParseOf"/>), which holds those comment lines.</param>
    /// <returns>
    /// The annotations of the module's file written before the start of the module's tree; empty for a module that is not a block's, whose tree starts where
    /// its file starts, and when the module has no tree.
    /// </returns>
    public static ImmutableArray<AnnotationTriviaNode> GetHeaderAnnotations(this ModuleParseResult parse)
    {
        if (parse.SyntaxTree is not { } module)
        {
            return [];
        }

        var start = module.SourceLocation;
        return [.. parse.Trivia.OfType<AnnotationTriviaNode>()
            .Where(annotation => annotation.SourceLocation.Uri == start.Uri && annotation.SourceLocation.Range.Start < start.Range.Start)];
    }

    /// <summary>
    /// The annotations that suppress the diagnostics of the module (<strong>RD-VBAL §2.6.4</strong>), in the order they are written: <c>'@IgnoreModule</c>
    /// wherever it is written in the module, and <c>'@Ignore</c> where the file's layout lets it suppress.
    /// </summary>
    /// <param name="parse">
    /// The module's parse: the parse of the file when it has no blocks, else the parse of one of its modules, a block's or the file's own module outside
    /// every block (<see cref="Workspace.RDCoreDocument.ParseOf"/>).
    /// </param>
    /// <param name="fileHasBlocks">Whether the module's file has blocks (<see cref="ModuleParseResult.BlockModules"/> is not empty).</param>
    /// <returns>
    /// Every <c>'@IgnoreModule</c> of the parse. Every <c>'@Ignore</c> of the parse when the file has no blocks, where the file is the one module; when it has
    /// blocks, only those on the comment lines directly above a block's header (<see cref="GetHeaderAnnotations"/>), which are the block module's, and
    /// none of the <c>'@Ignore</c> written elsewhere, which suppress nothing: none for the file's own module. Names match in any case
    /// (<see cref="IsNamed"/>).
    /// </returns>
    /// <remarks>
    /// Which diagnostics each of these suppresses, by its arguments, is for the caller: this says only which annotations suppress in the module at all.
    /// </remarks>
    public static ImmutableArray<AnnotationTriviaNode> GetSuppressionAnnotations(this ModuleParseResult parse, bool fileHasBlocks)
    {
        var header = fileHasBlocks ? parse.GetHeaderAnnotations() : [];
        return [.. parse.Trivia.OfType<AnnotationTriviaNode>().Where(annotation
            => annotation.IsNamed(IgnoreModuleAnnotation) || (annotation.IsNamed(IgnoreAnnotation) && (!fileHasBlocks || header.Contains(annotation))))];
    }

    /// <summary>
    /// The annotations of a declaration of the module: those written immediately above it that bind to it, in the order they are written.
    /// </summary>
    /// <param name="parse">The module's parse.</param>
    /// <param name="declaration">
    /// A declaration of the module's tree: one of the children of its <see cref="ModuleNode"/>, such as a <see cref="MemberDeclarationNode"/> or a
    /// <see cref="VariableDeclarationNode"/>.
    /// </param>
    /// <param name="catalogue">The annotations the platform knows, which say what each annotation annotates.</param>
    /// <returns>
    /// The annotations on the comment lines that end on the line before the declaration's first line, with no blank line, no code and no directive written
    /// between them, and no code before the comment on its line, that bind to the declaration rather than to the module (<see cref="Annotations"/>). Empty
    /// for a node that is not a child of the module's tree; for an <c>Enum</c>, a <c>Type</c> and a statement that declares nothing, which no annotation
    /// annotates; and for a variable declared after another in one statement (<c>b</c> of <c>Dim a, b</c>), which has no lines above it of its own.
    /// </returns>
    /// <remarks>
    /// In a tree that holds the nodes of several files, an annotation and a declaration match only in one file, as each node's
    /// <see cref="Source.SourceLocation.Uri"/> says.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="catalogue"/> is <see langword="null"/>.</exception>
    public static ImmutableArray<AnnotationTriviaNode> GetAnnotations(this ModuleParseResult parse, SyntaxNode declaration, AnnotationCatalogue catalogue)
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        var places = PlacesOf(parse);
        return TargetOf(declaration) is var below and not AnnotationTargets.None
            ? [.. AnnotationsAbove(parse, declaration).Where(annotation
                => TargetOf(annotation, below, places.InSection.Contains(annotation), catalogue) == below)]
            : [];
    }

    /// <summary>
    /// The annotations written immediately above a declaration of the module, in the order they are written: the ones that can annotate it, whether or not
    /// they do (<see cref="GetAnnotations"/>).
    /// </summary>
    /// <param name="parse">The module's parse.</param>
    /// <param name="declaration">A child of the module's tree.</param>
    internal static ImmutableArray<AnnotationTriviaNode> AnnotationsAbove(this ModuleParseResult parse, SyntaxNode declaration)
        => PlacesOf(parse).Above.TryGetValue(declaration, out var annotations) ? annotations : [];

    /// <summary>
    /// What an annotation written directly above a child of a module's tree can annotate there: <see cref="AnnotationTargets.Member"/> above a procedure, a
    /// <c>Declare</c> or an <c>Event</c>; <see cref="AnnotationTargets.Variable"/> above a variable or a constant of the module; and
    /// <see cref="AnnotationTargets.None"/> above an <c>Enum</c>, a <c>Type</c> or a statement that declares nothing.
    /// </summary>
    /// <param name="declaration">A child of the module's tree.</param>
    internal static AnnotationTargets TargetOf(SyntaxNode declaration) => declaration switch
    {
        MemberDeclarationNode { MemberKind: MemberKind.ModuleField } or VariableDeclarationNode or ConstantDeclarationNode => AnnotationTargets.Variable,
        MemberDeclarationNode { MemberKind: MemberKind.Enum or MemberKind.UserDefinedType or MemberKind.UserDefinedTypeField } => AnnotationTargets.None,
        MemberDeclarationNode => AnnotationTargets.Member,
        _ => AnnotationTargets.None,
    };

    // the one target of an annotation written above a declaration of a kind (none, when it is above none), in the declarations section or not: the
    // declaration when the annotation annotates its kind, else the module when the annotation annotates modules and is written in the declarations section,
    // else nothing. An annotation the catalogue does not declare annotates the nearer of the two (RD-VBAL 3.0.1.1).
    private static AnnotationTargets TargetOf(
        AnnotationTriviaNode annotation, AnnotationTargets below, bool inDeclarationsSection, AnnotationCatalogue catalogue)
    {
        var declared = catalogue.Find(annotation.Name)?.Targets;
        if (below is not AnnotationTargets.None && (declared is null || declared.Value.HasFlag(below)))
        {
            return below;
        }

        return inDeclarationsSection && (declared is null || declared.Value.HasFlag(AnnotationTargets.Module))
            ? AnnotationTargets.Module
            : AnnotationTargets.None;
    }

    /// <summary>
    /// The value of a string literal argument of the annotation: <c>"/orders"</c> of <c>'@HttpGet("/orders")</c>.
    /// </summary>
    /// <param name="annotation">The annotation.</param>
    /// <param name="index">The zero-based position of the argument in the annotation's argument list.</param>
    /// <returns>
    /// The string the literal writes; <see langword="null"/> when the annotation has no argument at that position, or when the argument is not a string
    /// literal.
    /// </returns>
    /// <remarks>
    /// It reads no declaration: a null is the same for a missing argument, for one of another kind, and for a name (<c>'@HttpGet orders</c>), which is
    /// the same text as the string; an argument after the last parameter is read as any other. Read an annotation against its declaration instead
    /// (<see cref="AnnotationDeclaration.Bind"/>, <see cref="AnnotationCatalogue.Bind"/>), which reads each argument by the kind its parameter takes and
    /// reports every mismatch (<see cref="BoundAnnotation.Mismatches"/>).
    /// </remarks>
    [Obsolete(ObsoleteArgumentReader)]
    public static string? GetStringArgument(this AnnotationTriviaNode annotation, int index = 0)
        => index >= 0 && index < annotation.Children.Length && annotation.Children[index] is LiteralExpressionNode { StaticValue: VBStringValue value }
            ? value.Value
            : null;

    /// <summary>
    /// The text of a name or string literal argument of the annotation: <c>RDC00315</c> of <c>'@Ignore RDC00315</c>, and <c>/orders</c> of
    /// <c>'@HttpGet("/orders")</c>.
    /// </summary>
    /// <param name="annotation">The annotation.</param>
    /// <param name="index">The zero-based position of the argument in the annotation's argument list; the first argument when omitted.</param>
    /// <returns>
    /// The name as it is written, or the string the literal writes; <see langword="null"/> when the annotation has no argument at that position, or when the
    /// argument is neither a simple name nor a string literal (a number, a member access).
    /// </returns>
    /// <remarks>
    /// It reads no declaration: a null is the same for a missing argument and for one of another kind, a name and a string read alike where a number
    /// is declared, and an argument after the last parameter is read as any other. Read an annotation against its declaration instead
    /// (<see cref="AnnotationDeclaration.Bind"/>, <see cref="AnnotationCatalogue.Bind"/>), which reads each argument by the kind its parameter takes and
    /// reports every mismatch (<see cref="BoundAnnotation.Mismatches"/>).
    /// </remarks>
    [Obsolete(ObsoleteArgumentReader)]
    public static string? GetArgumentText(this AnnotationTriviaNode annotation, int index = 0)
        => index < 0 || index >= annotation.Children.Length ? null : annotation.Children[index] switch
        {
            SimpleNameExpressionNode name => name.IdentifierName,
            LiteralExpressionNode { StaticValue: VBStringValue value } => value.Value,
            _ => null,
        };

    /// <summary>
    /// Whether the annotation has a name, matched as VBA matches names, whatever their case (<strong>MS-VBAL §3.3.5.2</strong>): <c>'@ignoremodule</c> is
    /// named <c>IgnoreModule</c>.
    /// </summary>
    /// <param name="annotation">The annotation.</param>
    /// <param name="name">The name, without the <c>@</c>.</param>
    /// <returns><see langword="true"/> when the annotation's <see cref="AnnotationTriviaNode.Name"/> is the name in any case.</returns>
    public static bool IsNamed(this AnnotationTriviaNode annotation, string name) => string.Equals(annotation.Name, name, StringComparison.OrdinalIgnoreCase);

    // where each annotation of a module is written: in the declarations section or not, and above which child of the module, if any.
    private sealed record class Places(
        ImmutableArray<AnnotationTriviaNode> InDeclarationsSection, HashSet<AnnotationTriviaNode> InSection,
        Dictionary<SyntaxNode, ImmutableArray<AnnotationTriviaNode>> Above, Dictionary<AnnotationTriviaNode, AnnotationTargets> Below);

    // the places of the annotations, gathered once for each parse: a consumer reads them for each declaration, and reading the trivia anew for each is
    // quadratic in their number. A parse is immutable, so what is gathered of it stays true of it. The nodes are keyed by reference: a node is a record, and
    // two declarations or two annotations written alike are still two.
    private static readonly ConditionalWeakTable<ModuleParseResult, Places> _places = [];

    private static Places PlacesOf(ModuleParseResult parse)
        => _places.GetValue(parse, static parse =>
        {
            var section = SectionOf(parse);
            var above = AboveEachChild(parse);
            var below = new Dictionary<AnnotationTriviaNode, AnnotationTargets>(ReferenceEqualityComparer.Instance);
            foreach (var (child, annotations) in above)
            {
                foreach (var annotation in annotations)
                {
                    below[annotation] = TargetOf(child);
                }
            }

            return new Places(section, new HashSet<AnnotationTriviaNode>(section, ReferenceEqualityComparer.Instance), above, below);
        });

    private static ImmutableArray<AnnotationTriviaNode> SectionOf(ModuleParseResult parse)
    {
        if (parse.SyntaxTree is not { } module)
        {
            return [];
        }

        var procedures = module.Children.OfType<MemberDeclarationNode>().Where(member => member.MemberKind.IsProcedure())
            .Select(procedure => procedure.SourceLocation).ToArray();
        return [.. parse.Trivia.OfType<AnnotationTriviaNode>().Where(annotation => !procedures.Any(procedure => procedure.Uri == annotation.SourceLocation.Uri
            && procedure.Range.Start <= annotation.SourceLocation.Range.Start))];
    }

    private static Dictionary<SyntaxNode, ImmutableArray<AnnotationTriviaNode>> AboveEachChild(ModuleParseResult parse)
    {
        var above = new Dictionary<SyntaxNode, ImmutableArray<AnnotationTriviaNode>>(ReferenceEqualityComparer.Instance);
        if (parse.SyntaxTree is not { } module)
        {
            return above;
        }

        var comments = new HashSet<(Uri File, int Line)>();
        foreach (var comment in parse.Trivia.OfType<CommentTriviaNode>())
        {
            var range = comment.SourceLocation.Range;
            for (var line = range.Start.Line; line <= range.End.Line; line++)
            {
                comments.Add((comment.SourceLocation.Uri, line));
            }
        }

        var annotations = parse.Trivia.OfType<AnnotationTriviaNode>()
            .ToLookup(annotation => (annotation.SourceLocation.Uri, annotation.SourceLocation.Range.Start.Line));

        // the children of each file in the order they are written, and the last line of the code before each one.
        foreach (var file in module.Children.GroupBy(child => child.SourceLocation.Uri))
        {
            var codeEnds = -1;
            foreach (var child in file.OrderBy(child => child.SourceLocation.Range.Start))
            {
                var first = child.SourceLocation.Range.Start.Line;
                while (first - 1 > codeEnds && comments.Contains((file.Key, first - 1)))
                {
                    first--;
                }

                var bound = Enumerable.Range(first, child.SourceLocation.Range.Start.Line - first)
                    .SelectMany(line => annotations[(file.Key, line)].OrderBy(annotation => annotation.SourceLocation.Range.Start))
                    .ToImmutableArray();
                if (!bound.IsEmpty)
                {
                    above[child] = bound;
                }

                codeEnds = Math.Max(codeEnds, child.SourceLocation.Range.End.Line);
            }
        }

        return above;
    }
}
