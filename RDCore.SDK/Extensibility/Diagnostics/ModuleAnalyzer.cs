using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using RDCore.SDK.Model.AST;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Workspace;

namespace RDCore.SDK.Extensibility.Diagnostics;

/// <summary>
/// What an analyzer is given of a module: the syntax tree, and the facts the platform's semantic analysis pass found out about it.
/// </summary>
/// <remarks>
/// An analyzer is a function of facts: the pass says what is (<strong>RD-VBAL §5.0.3</strong>), and the analyzer decides what is worth saying. A fact is stated
/// only when it is true, so an analyzer can rely on one that is there and has nothing to say about one that is not.
/// </remarks>
/// <param name="Document">The document being analyzed.</param>
/// <param name="ParseResult">The parsed module: the syntax tree, for where things are written.</param>
/// <param name="Semantics">
/// What the environment host found out about the module, or <see langword="null"/> when it has not: it is not part of the platform, or has not loaded the module.
/// </param>
public sealed record class ModuleAnalysisContext(Uri Document, ModuleParseResult ParseResult, ModuleSemanticsDto? Semantics)
{
    /// <summary>
    /// The codes whose diagnostics are disabled for the document, in the platform's settings or the workspace's (<c>Analysis.DisabledDiagnostics</c>): an
    /// analyzer does not report them, and skips the work of finding them (<see cref="IsEnabled"/>). None, unless said otherwise.
    /// </summary>
    public IReadOnlySet<RDCoreDiagnosticCode> DisabledCodes { get; init; } = new HashSet<RDCoreDiagnosticCode>();

    /// <summary>
    /// Whether the module is a module of no project (<see cref="DiagnoseDocumentPayload.BelongsToNoProject"/>): the program a client itself runs and edits,
    /// which the host holds as the session's module, or a program of the BASIC (a <c>.rdc</c> file), which is no module of a project
    /// (<strong>RD-VBAL §2.2.3</strong>). An analyzer that reports what only a project's author can act on - the module's name as the project's other modules
    /// see it, the folder it is filed under - has nothing to say of it. <see langword="false"/>, unless said otherwise.
    /// </summary>
    public bool BelongsToNoProject { get; init; }

    /// <summary>
    /// Whether the diagnostics of a code are reported for the document: an analyzer that reports several codes asks of each before it does the work of finding
    /// its diagnostics. A code of the language's own errors is always reported (<see cref="RDCoreDiagnosticCode.CanBeDisabled"/>).
    /// </summary>
    /// <remarks>
    /// An analyzer whose every code is disabled is not run (<see cref="ModuleAnalyzerHost"/>); a finding of a disabled code that an analyzer reports anyway is
    /// dropped.
    /// </remarks>
    /// <param name="code">The code.</param>
    public bool IsEnabled(RDCoreDiagnosticCode code) => !code.CanBeDisabled || !DisabledCodes.Contains(code);

    private readonly string? _moduleName;

    /// <summary>
    /// The name of the module, as code refers to it (<see cref="RDCoreDocument.NameOf"/>): what its <c>Attribute VB_Name</c> says
    /// (<strong>MS-VBAL §4.2</strong>), else its file's name; a block's module is its block's name.
    /// </summary>
    /// <remarks>
    /// The language server says it (<see cref="DiagnoseDocumentPayload.ModuleName"/>). When it does not, it is the name the block's address ends in for a
    /// block's module (<see cref="RDCoreDocument.BlockUri"/>), and otherwise what the parse's <c>Attribute VB_Name</c> says, else the document's file name
    /// without its extension.
    /// </remarks>
    public string ModuleName
    {
        get => _moduleName ?? NameOf(Document, ParseResult);
        init => _moduleName = value;
    }

    private static string NameOf(Uri document, ModuleParseResult parse)
        => RDCoreDocument.FileOf(document) != document
            ? Uri.UnescapeDataString(document.Segments[^1])
            : parse.SyntaxTree?.GetDeclaredName()
                ?? Workspace.ModuleName.FromFileName(document.IsAbsoluteUri ? document.LocalPath : document.OriginalString);

    private readonly ModuleType? _moduleKind;

    /// <summary>
    /// The kind of the module: a standard module, a class module, or a host's document module (<see cref="Workspace.ModuleKinds"/>). The code of a form is a
    /// class module, whose <see cref="ModuleParseResult.Designer"/> the language server sets.
    /// </summary>
    /// <remarks>
    /// The language server says it (<see cref="DiagnoseDocumentPayload.ModuleKind"/>). When it does not, the module is a document module when the
    /// environment host says so (<see cref="ModuleSemanticsDto.Document"/>), a class module when the host says so (<see cref="ModuleSemanticsDto.Class"/>),
    /// and otherwise the kind its parse and its file say (<see cref="ModuleKinds.Of(ModuleParseResult, string?)"/>): a class module for a designer, a
    /// <c>VERSION</c> header or an RDForms form's code, and a standard module otherwise, as a document module or a class block is when none of these says it.
    /// </remarks>
    public ModuleType ModuleKind
    {
        get => _moduleKind ?? KindOf(Document, ParseResult, Semantics);
        init => _moduleKind = value;
    }

    private static ModuleType KindOf(Uri document, ModuleParseResult parse, ModuleSemanticsDto? semantics)
        => semantics?.Document is not null ? ModuleType.DocumentModule
            : semantics?.Class is not null ? ModuleType.ClassModule
            : ModuleKinds.Of(parse, document.IsAbsoluteUri ? document.LocalPath : document.OriginalString);
}

/// <summary>
/// One thing an analyzer has to say about a module.
/// </summary>
/// <param name="Code">The code the diagnostic is reported under, with the prefix the analyzer's extension declares (<strong>RD-VBAL §1.1.4</strong>).</param>
/// <param name="Range">Where in the document it is.</param>
/// <param name="Severity">How serious it is.</param>
/// <param name="Message">What is worth saying about it, in the language of the reader.</param>
public sealed record class AnalyzerFinding(RDCoreDiagnosticCode Code, SourceRange Range, DiagnosticSeverity Severity, string Message)
{
    /// <summary>
    /// What the client is told about how to render the range (<strong>LSP 3.17</strong> <c>DiagnosticTag</c>): <see cref="DiagnosticTag.Unnecessary"/> for code
    /// that is dead, which a client renders faded, as it renders code that cannot be reached.
    /// </summary>
    public IReadOnlyList<DiagnosticTag> Tags { get; init; } = [];

    /// <summary>
    /// What can be done about the finding, which the platform offers as code actions (<see cref="DiagnosticFixes"/>); <see langword="null"/> when nothing is
    /// known to fix it.
    /// </summary>
    public DiagnosticFixes? Fixes { get; init; }

    /// <summary>
    /// The other places that the finding is about (<strong>LSP 3.17</strong> <c>DiagnosticRelatedInformation</c>): one finding that stands for many of them - each
    /// line of a module that one change is to move - says where each of them is, and what it is, instead of being reported at each.
    /// </summary>
    public IReadOnlyList<RelatedFinding> Related { get; init; } = [];

    /// <summary>
    /// The document the finding is in, when the analyzer is given more than one (<see cref="IProjectModulesAnalyzer"/>): one of the modules of the project,
    /// which <see cref="Range"/> is a range of. <see langword="null"/> for the document a module analyzer is given and for the project file of a project
    /// analyzer, the only documents their findings can be in.
    /// </summary>
    public Uri? Document { get; init; }
}

/// <summary>
/// A place an <see cref="AnalyzerFinding"/> is about, besides its own range.
/// </summary>
/// <param name="Document">The document the place is in.</param>
/// <param name="Range">Where in the document it is.</param>
/// <param name="Message">What is there, in the language of the reader.</param>
public sealed record class RelatedFinding(Uri Document, SourceRange Range, string Message);

/// <summary>
/// Looks at a module and says what is worth saying about it (<strong>RD-VBAL §2.6.4</strong>).
/// </summary>
/// <remarks>
/// Implement this in an extension to add a diagnostic: the platform calls every analyzer it knows of for each document it diagnoses. An analyzer is a pure function
/// of the <see cref="ModuleAnalysisContext"/>: it does not evaluate code, and it does not resolve names - what resolving found out is among the facts it is given.
/// The analyzers of an extension are run with <see cref="ModuleAnalyzerHost"/>.
/// </remarks>
public interface IModuleAnalyzer
{
    /// <summary>
    /// The codes of every diagnostic the analyzer reports: an analyzer whose every code is disabled for a document is not run for it.
    /// </summary>
    /// <remarks>
    /// An analyzer that reports several codes is run while any of them is enabled, and asks of each before it does the work of finding it
    /// (<see cref="ModuleAnalysisContext.IsEnabled"/>). An analyzer may report several codes, or each code may have an analyzer of its own.
    /// </remarks>
    IReadOnlyList<RDCoreDiagnosticCode> Codes { get; }

    /// <summary>
    /// The phase in which the analyzer is asked: the earliest that has everything it reads (<see cref="AnalysisPhase"/>).
    /// </summary>
    /// <remarks>
    /// An analyzer that reads the syntax tree, or the facts of the static pass, is asked as soon as they are there and is not kept waiting for slower facts. One
    /// that reads <see cref="RDCore.SDK.Platform.Protocol.ProcedureSemanticsDto.Runtime"/> overrides this to say so.
    /// </remarks>
    AnalysisPhase Phase => AnalysisPhase.Static;

    /// <summary>
    /// What the analyzer has to say about the module.
    /// </summary>
    /// <param name="context">The module, and what is known of it.</param>
    /// <returns>Every finding, in no particular order; none when there is nothing to say.</returns>
    IEnumerable<AnalyzerFinding> Analyze(ModuleAnalysisContext context);
}
