using Microsoft.Extensions.Logging.Abstractions;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using OmniSharp.Extensions.LanguageServer.Protocol.Serialization;
using RDCore.SDK.Extensibility.Diagnostics;
using RDCore.SDK.Model.AST;
using RDCore.SDK.Model.Diagnostics;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Workspace;
using RDCore.Tests.Platform;
using System.Text.Json;

namespace RDCore.Tests.Extensibility;

/// <summary>
/// The handler an extension registers for <c>rdcore/diagnostics/projectModules</c> (<see cref="ProjectModulesAnalyzerDiagnosticsHandler"/>): it runs the
/// extension's project modules analyzers on the modules the language server pushes down, and answers with their findings as diagnostics, under the module each
/// is in and of that module's version.
/// </summary>
[TestClass]
public sealed class ProjectModulesAnalyzerDiagnosticsHandlerTests
{
    private static readonly RDCoreDiagnosticCode Duplicate = new("XYZ", 5);
    private static readonly RDCoreDiagnosticCode Other = new("XYZ", 6);
    private static readonly Uri ProjectFile = new("file:///c:/ws/.rdproj");
    private static readonly Uri Orders = new("file:///c:/ws/Orders.cls");
    private static readonly Uri Invoices = new("file:///c:/ws/Invoices.cls");
    private static readonly Uri Customers = new("file:///c:/ws/Customers.cls");

    public TestContext TestContext { get; set; } = null!;

    // an analyzer that reports its code in Orders and in Invoices, with a fix that inserts a line there.
    private sealed class Analyzer : IProjectModulesAnalyzer
    {
        public IReadOnlyList<RDCoreDiagnosticCode> Codes => [Duplicate];

        public bool ReadsSemantics => false;

        public IEnumerable<AnalyzerFinding> Analyze(ProjectModulesAnalysisContext context)
            => [.. new[] { Orders, Invoices }.Select(document => new AnalyzerFinding(Duplicate, new SourceRange(2, 0, 2, 4), DiagnosticSeverity.Error, "Twice.")
            {
                Document = document,
                Fixes = new DiagnosticFixes
                {
                    Edits = [new EditFix { Title = "Add a line", Edits = [new TextEdit { NewText = "'@Line\n", Range = new(2, 0, 2, 0) }] }],
                },
            })];
    }

    // an analyzer that reads semantics, in the phase it is told to; whether it ran.
    private sealed class SemanticsAnalyzer(AnalysisPhase phase) : IProjectModulesAnalyzer
    {
        public bool Ran { get; private set; }

        public IReadOnlyList<RDCoreDiagnosticCode> Codes => [Other];

        public AnalysisPhase Phase => phase;

        public bool ReadsSemantics => true;

        public IEnumerable<AnalyzerFinding> Analyze(ProjectModulesAnalysisContext context)
        {
            Ran = true;
            return [];
        }
    }

    private Task<DiagnoseProjectModulesResult> SendAsync(string json, params IProjectModulesAnalyzer[] analyzers)
        => new ProjectModulesAnalyzerDiagnosticsHandler(
                new DiagnosticFactory(), analyzers, NullLogger<ProjectModulesAnalyzerDiagnosticsHandler>.Instance)
            .Handle(new DiagnoseProjectModulesParams { Json = json }, TestContext.CancellationToken);

    private static string TreesRequest(bool? hasSemantics, params RDCoreDiagnosticCode[] disabled) => TreesRequest(AnalysisPhase.All, hasSemantics, disabled);

    private static string TreesRequest(AnalysisPhase phase, bool? hasSemantics, params RDCoreDiagnosticCode[] disabled)
        => PlatformJson.Serialize(new DiagnoseProjectModulesPayload(ProjectFile, new RDCoreProject { Name = "Billing" },
            [new DiagnoseDocumentPayload(Orders, 7, new ModuleParseResult())], phase)
        {
            HasSemantics = hasSemantics,
            DisabledCodes = disabled,
        });

    [TestMethod]
    [DataRow(AnalysisPhase.Static)]
    [DataRow(AnalysisPhase.Runtime)]
    [DataRow(AnalysisPhase.All)]
    public async Task TheAnswerToTheSyntaxTrees_AsksForTheSemantics_InThePhaseOfTheAnalyzerThatReadsThem(AnalysisPhase phase)
    {
        var result = await SendAsync(TreesRequest(hasSemantics: false), new Analyzer(), new SemanticsAnalyzer(phase));

        Assert.AreEqual(phase, result.SemanticsFor);
    }

    [TestMethod]
    public async Task TheSemantics_AreAskedForInAPhaseThatTheRequestOfTheSyntaxTreesDoesNotAskFor()
    {
        var result = await SendAsync(TreesRequest(AnalysisPhase.Static, hasSemantics: false), new SemanticsAnalyzer(AnalysisPhase.Runtime));

        Assert.AreEqual(AnalysisPhase.Runtime, result.SemanticsFor);
    }

    [TestMethod]
    public async Task TheSemantics_AreAskedForInEveryPhaseOfTheAnalyzersThatReadThem()
    {
        var result = await SendAsync(TreesRequest(hasSemantics: false),
            new SemanticsAnalyzer(AnalysisPhase.Static), new SemanticsAnalyzer(AnalysisPhase.Runtime));

        Assert.AreEqual(AnalysisPhase.All, result.SemanticsFor);
    }

    [TestMethod]
    public async Task AnAnalyzerWhoseEveryCodeTheProjectDisables_AsksForNoSemantics()
    {
        var result = await SendAsync(TreesRequest(hasSemantics: false, Other), new SemanticsAnalyzer(AnalysisPhase.Static));

        Assert.AreEqual((AnalysisPhase)0, result.SemanticsFor);
    }

    [TestMethod]
    public async Task ARequestThatDoesNotSayWhetherItHasTheSemantics_RunsEveryAnalyzer_AndAsksForNone()
    {
        var semantics = new SemanticsAnalyzer(AnalysisPhase.Static);
        var json = TreesRequest(hasSemantics: null);

        var result = await SendAsync(json, new Analyzer(), semantics);

        Assert.DoesNotContain("hasSemantics", json, StringComparison.OrdinalIgnoreCase);
        Assert.HasCount(1, result.Modules);
        Assert.IsTrue(semantics.Ran);
        Assert.AreEqual((AnalysisPhase)0, result.SemanticsFor);
    }

    [TestMethod]
    public async Task TheAnswerToARequestWithTheSemantics_AsksForNoMore()
    {
        var result = await SendAsync(TreesRequest(hasSemantics: true), new SemanticsAnalyzer(AnalysisPhase.Static));

        Assert.AreEqual((AnalysisPhase)0, result.SemanticsFor);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(false)]
    [DataRow(true)]
    public void WhetherTheRequestHasTheSemantics_IsReadAsItWasWritten(bool? hasSemantics)
        => Assert.AreEqual(hasSemantics, PlatformJson.Deserialize<DiagnoseProjectModulesPayload>(TreesRequest(hasSemantics)).HasSemantics);

    [TestMethod]
    [DataRow(null, "null")]
    [DataRow((AnalysisPhase)0, "0")]
    [DataRow(AnalysisPhase.Runtime, "2")]
    public void ThePhasesAskedFor_AreWrittenAsANumber_AndReadAsWritten(AnalysisPhase? phases, string written)
    {
        var result = new DiagnoseProjectModulesResult { SemanticsFor = phases };

        using var json = JsonDocument.Parse(LspSerializer.Instance.SerializeObject(result));

        Assert.AreEqual(written, json.RootElement.GetProperty("semanticsFor").GetRawText());
        Assert.AreEqual(phases, Wire.RoundTrip(result).SemanticsFor);
    }

    [TestMethod]
    public void AnAnswerThatSaysNoPhases_IsReadAsSayingNothing()
        => Assert.IsNull(LspSerializer.Instance.DeserializeObject<DiagnoseProjectModulesResult>("{\"modules\":[]}").SemanticsFor);

    private async Task<DiagnoseProjectModulesResult> DiagnoseAsync()
    {
        var handler = new ProjectModulesAnalyzerDiagnosticsHandler(
            new DiagnosticFactory(), [new Analyzer()], NullLogger<ProjectModulesAnalyzerDiagnosticsHandler>.Instance);
        var payload = new DiagnoseProjectModulesPayload(ProjectFile, new RDCoreProject { Name = "Billing" },
        [
            new DiagnoseDocumentPayload(Orders, 7, new ModuleParseResult()),
            new DiagnoseDocumentPayload(Invoices, 3, new ModuleParseResult()),
            new DiagnoseDocumentPayload(Customers, 9, new ModuleParseResult()),
        ]);
        return await handler.Handle(new DiagnoseProjectModulesParams { Json = PlatformJson.Serialize(payload) }, TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task EachModulesDiagnostics_AreUnderIt_WithItsVersion_AndAModuleWithNone_IsNotListed()
    {
        var result = await DiagnoseAsync();

        CollectionAssert.AreEquivalent(
            new[] { ("Orders.cls", 7, "XYZ00005"), ("Invoices.cls", 3, "XYZ00005") },
            result.Modules.Select(module => (module.Document.Segments[^1], module.SourceVersion, module.Diagnostics.Single().Code?.String)).ToArray());
    }

    [TestMethod]
    public async Task AFindingsFix_IsOfTheVersionOfTheModuleItWasFoundIn()
    {
        var result = await DiagnoseAsync();

        var invoices = result.Modules.Single(module => module.Document == Invoices);
        Assert.AreEqual(3, DiagnosticFixes.Of(invoices.Diagnostics.Single())!.Edits.Single().Version);
    }
}
