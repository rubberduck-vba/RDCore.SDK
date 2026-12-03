using OmniSharp.Extensions.LanguageServer.Protocol;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using RDCore.SDK.Extensibility;
using RDCore.SDK.Model.Errors;
using RDCore.SDK.Model.Errors.Abstract;
using RDCore.SDK.Server.ProtocolExtensions;
using RDCore.SDK.Extensibility.Diagnostics;
using System.Reflection;

namespace RDCore.SDK.Model.Diagnostics;

/// <summary>
/// Makes the LSP diagnostics of the errors and analyzer findings the language core reports (<strong>RD-VBAL §2.6</strong>).
/// </summary>
public interface ICoreDiagnosticsFactory
{
    /// <summary>
    /// Creates a new <c>Diagnostic</c> from the provided <c>VBSyntaxErrorInfo</c> representing a <em>semantic (static/CST)</em> syntax error.
    /// </summary>
    /// <param name="info">The CST compile-time error metadata.</param>
    /// <remarks>
    /// MS-VBAL does not differentiate compile-time errors thrown in static <em>token/concrete syntax tree</em> (CST) semantics 
    /// from errors thrown in static <em>abstract syntax tree</em> (AST) semantics.
    /// </remarks>
    /// <returns>A coded <c>VBC00000</c> (Visual Basic Compilation) error-level diagnostic in the range <c>[00001-00999]</c>.</returns>
    Diagnostic FromVBSyntaxError(VBSyntaxErrorInfo info);
    /// <summary>
    /// Creates a new <c>Diagnostic</c> from the provided <c>VBCompileErrorInfo</c> representing a <em>semantic (static/AST)</em> compile-time error.
    /// </summary>
    /// <param name="info">The AST compile-time error metadata</param>
    /// <returns>A coded <c>VBC00000</c> (Visual Basic Compilation) error-level diagnostic.</returns>
    Diagnostic FromVBCompileError(VBCompileErrorInfo info);
    /// <summary>
    /// Creates a new <c>Diagnostic</c> from the provided <c>VBRuntimeErrorInfo</c> representing a <em>semantic (runtime)</em> run-time error.
    /// </summary>
    /// <param name="info">The run-time error metadata.</param>
    /// <returns>A coded <c>VBR00000</c> (Visual Basic Runtime) error-level diagnostic. The numeric portion of the diagnostic code matches the corresponding MS-VBA run-time error code.</returns>
    Diagnostic FromVBRuntimeError(VBRuntimeErrorInfo info);
    /// <summary>
    /// Creates a new <c>Diagnostic</c> from what an analyzer found worth saying about a module.
    /// </summary>
    /// <param name="finding">What an <see cref="IModuleAnalyzer"/> found.</param>
    /// <returns>
    /// A diagnostic coded as the finding is (<c>RDC00000</c> for a Rubberduck Core one), with the severity the analyzer gave it. It links to the code's
    /// page in the platform's documentation when the code is one of the platform's own, and to the extension's page of it when the code is of the prefix
    /// the extension declares with a <see cref="DiagnosticPrefixAttribute.HelpBaseUri"/>.
    /// </returns>
    Diagnostic FromAnalyzerFinding(AnalyzerFinding finding);
}

/// <summary>
/// The language core's <see cref="ICoreDiagnosticsFactory"/>, and the factory of an extension's analyzers: a syntax, compile or run-time error's
/// diagnostic links to its code's page in the platform's documentation.
/// </summary>
public class DiagnosticFactory : ICoreDiagnosticsFactory
{
    /// <summary>
    /// The factory of the diagnostics of an extension: of the prefix its assembly declares (<see cref="DiagnosticPrefixAttribute"/>), or of none.
    /// </summary>
    /// <param name="assembly">The extension's assembly.</param>
    /// <returns>A factory whose <see cref="DeclaredPrefix"/> is the assembly's.</returns>
    public static DiagnosticFactory DeclaredBy(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        return new() { DeclaredPrefix = assembly.GetCustomAttribute<DiagnosticPrefixAttribute>() };
    }

    /// <summary>
    /// The prefix that the extension making the diagnostics declares (<see cref="DiagnosticPrefixAttribute"/>): a finding of that prefix links to the
    /// extension's page of its code (<see cref="DiagnosticPrefixAttribute.HelpBaseUri"/>). <see langword="null"/>, as for the core extension, whose codes all
    /// link to the platform's documentation.
    /// </summary>
    public DiagnosticPrefixAttribute? DeclaredPrefix { get; init; }

    public Diagnostic FromVBSyntaxError(VBSyntaxErrorInfo info) => FromError(info);
    public Diagnostic FromVBCompileError(VBCompileErrorInfo info) => FromError(info);
    public Diagnostic FromVBRuntimeError(VBRuntimeErrorInfo info) => FromError(info);

    public Diagnostic FromAnalyzerFinding(AnalyzerFinding finding)
    {
        var code = finding.Code.ToString();
        return new()
        {
            Code = new DiagnosticCode(code),
            CodeDescription = finding.Code.IsFirstParty ? CreateCodeDescription(code)
                : DeclaredPrefix is { HelpBaseUri: { } help } declared && declared.Prefix == finding.Code.Prefix
                    ? new() { Href = new Uri($"{help.TrimEnd('/')}/{code.ToLowerInvariant()}.html") }
                    : null,
            Message = finding.Message,
            Severity = finding.Severity,
            Source = nameof(RDCore),
            Range = finding.Range.ToLsp(),
            Tags = finding.Tags.Count == 0 ? null : new Container<DiagnosticTag>(finding.Tags),
            Data = finding.Fixes?.ToData(),
            RelatedInformation = finding.Related.Count == 0
                ? null
                : new Container<DiagnosticRelatedInformation>(finding.Related.Select(related => new DiagnosticRelatedInformation
                {
                    Location = new Location { Uri = DocumentUri.From(related.Document), Range = related.Range.ToLsp() },
                    Message = related.Message,
                })),
        };
    }

    // the LSP client opens this URL when the reader follows a diagnostic's "learn more" — it is the
    // per-code page docfx publishes from docs/diagnostics/<code>.md, hence the .html extension.
    private static Uri CreateCodeDescriptionUri(string code) =>
        new($"{RDCoreUrl.RDCoreDiagnosticCodeDescriptionBaseWebUrl}/{code.ToLowerInvariant()}.html");

    private static CodeDescription CreateCodeDescription(string code) =>
        new() { Href = CreateCodeDescriptionUri(code) };

    // a syntax, compile or run-time error: its code's page is in the platform's documentation.
    private static Diagnostic FromError(VBErrorInfo error)
    {
        var code = error.ToDiagnosticCode();
        return new()
        {
            Code = new DiagnosticCode(code),
            CodeDescription = CreateCodeDescription(code),
            Message = error.Description,
            Severity = DiagnosticSeverity.Error,
            Source = nameof(RDCore),
            Range = error.Location.Range.ToLsp(),
        };
    }
}
