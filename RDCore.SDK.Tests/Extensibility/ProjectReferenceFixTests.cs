using System.IO.Abstractions.TestingHelpers;
using RDCore.SDK.Extensibility.Diagnostics;
using RDCore.SDK.Runtime.Libraries;
using RDCore.SDK.Workspace;

namespace RDCore.SDK.Tests.Extensibility;

/// <summary>
/// A fix that drops a reference of the project, or replaces one by another library: the project it makes, what it says as it travels in a diagnostic's
/// <c>data</c>, and why it is refused.
/// </summary>
[TestClass]
public sealed class ProjectReferenceFixTests
{
    private const string ScriptingGuid = "420b2830-e718-11cf-893d-00a0c9054228";

    private static readonly string Root = Path.Combine(Path.GetTempPath(), "rdcore-project-reference-fix");
    private static readonly string Symbols = Path.Combine(Path.GetTempPath(), "rdcore-project-reference-fix-symbols");
    private static readonly Uri Module = new(Path.Combine(Root, "Module1.bas"));

    private static ILibrarySource Libraries() => new DirectoryLibrarySource(new MockFileSystem(new Dictionary<string, MockFileData>
    {
        [Path.Combine(Symbols, "Scripting.json")] = new($$"""{ "formatVersion": 1, "name": "Scripting", "origin": { "guid": "{{{ScriptingGuid.ToUpperInvariant()}}}", "version": "1.0" } }"""),
        [Path.Combine(Symbols, "Excel.json")] = new("""{ "formatVersion": 1, "name": "Excel", "origin": { "guid": "{00020813-0000-0000-C000-000000000046}", "version": "1.9" } }"""),
    }), Symbols);

    private static ProjectFile Project(params RDCoreReference[] references) => new(Root, new RDCoreProject { Name = "Book1", References = references });

    private static readonly RDCoreReference Misspelled = new() { Name = "Scriptng" };
    private static readonly RDCoreReference Mscomctl = new() { Name = "MSComCtl", Guid = Guid.NewGuid(), Major = 2, Minor = 0 };
    private static readonly RDCoreReference Unremovable = new() { Name = "Core", IsUnremovable = true };

    private static ProjectFile? Apply(ProjectChange change, ProjectFile project, out ProjectChange? refused)
        => new ProjectFix { Changes = [change] }.ApplyTo(project, Module, Libraries(), out refused);

    private static string[] NamesOf(ProjectFile project) => [.. project.ProjectInfo.References.Select(reference => reference.Name)];

    [TestMethod]
    public void ADroppedReference_IsNoLongerListed_ByItsNameWhateverItsCase_AndTheOthersKeepTheirOrder()
    {
        var changed = Apply(ProjectChange.RemoveReference("SCRIPTNG"), Project(Mscomctl, Misspelled, new RDCoreReference { Name = "Excel" }), out var refused);

        Assert.IsNull(refused);
        Assert.IsNotNull(changed);
        Assert.IsTrue(changed.IsDirty);
        CollectionAssert.AreEqual(new[] { "MSComCtl", "Excel" }, NamesOf(changed));
        Assert.AreEqual(Mscomctl.Guid, changed.ProjectInfo.References[0].Guid);
    }

    [TestMethod]
    public void AReferenceTheProjectDoesNotHave_IsNotDropped_AndTheProjectIsNotChanged()
    {
        var project = Project(Mscomctl);

        var changed = Apply(ProjectChange.RemoveReference("Scriptng"), project, out var refused);

        Assert.IsNull(refused);
        Assert.AreSame(project, changed);
    }

    [TestMethod]
    public void AReferenceTheProjectCannotDoWithout_IsNotDropped_AndTheChangeIsRefused()
    {
        var change = ProjectChange.RemoveReference("core");

        var changed = Apply(change, Project(Unremovable), out var refused);

        Assert.IsNull(changed);
        Assert.AreEqual(change, refused);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(" ")]
    public void AReferenceThatNamesNothing_IsRefused(string? name)
    {
        var change = ProjectChange.RemoveReference(name!);

        Assert.IsNull(Apply(change, Project(Mscomctl), out var refused));
        Assert.AreEqual(change, refused);
    }

    [TestMethod]
    public void AReplacedReference_KeepsItsPlaceInTheList_AndIsToTheTypeLibraryOfTheDescription()
    {
        var changed = Apply(ProjectChange.ReplaceReference("scriptng", "scripting"), Project(Mscomctl, Misspelled, new RDCoreReference { Name = "Excel" }), out var refused);

        Assert.IsNull(refused);
        Assert.IsNotNull(changed);
        Assert.IsTrue(changed.IsDirty);
        CollectionAssert.AreEqual(new[] { "MSComCtl", "Scripting", "Excel" }, NamesOf(changed));
        var scripting = changed.ProjectInfo.References[1];
        Assert.AreEqual(Guid.Parse(ScriptingGuid), scripting.Guid);
        Assert.AreEqual(1, scripting.Major);
        Assert.AreEqual(0, scripting.Minor);
    }

    [TestMethod]
    public void AReferenceReplacedByALibraryTheProjectReferencesAlready_IsDroppedAlone()
    {
        var already = new RDCoreReference { Name = "scripting" };

        var changed = Apply(ProjectChange.ReplaceReference("Scriptng", "Scripting"), Project(Misspelled, already), out var refused);

        Assert.IsNull(refused);
        CollectionAssert.AreEqual(new[] { "scripting" }, NamesOf(changed!));
        Assert.AreSame(already, changed!.ProjectInfo.References.Single());
    }

    // a name is one reference of a project: the entries of the replaced name become one, where the first was; any other entry stays as it is.
    [TestMethod]
    [DataRow("Scriptng", "Scriptng", "Scripting", DisplayName = "once")]
    [DataRow("Scriptng", "Scriptng|Scriptng", "Scripting", DisplayName = "twice")]
    [DataRow("Scriptng", "Scriptng|Scriptng|Scriptng", "Scripting", DisplayName = "three times")]
    [DataRow("Scriptng", "Scriptng|SCRIPTNG", "Scripting", DisplayName = "twice, another case")]
    [DataRow("SCRIPTNG", "MSComCtl|Scriptng|Excel|Scriptng", "MSComCtl|Scripting|Excel", DisplayName = "twice, apart")]
    [DataRow("Scriptng", "Scriptng|MSComCtl|SCRIPTNG|Excel|scriptng", "Scripting|MSComCtl|Excel", DisplayName = "three times, apart, in cases")]
    [DataRow("Scriptng", "Excel|Scriptng|Excel", "Excel|Scripting|Excel", DisplayName = "once, between a name listed twice")]
    [DataRow("scripting", "scripting|scripting", "Scripting", DisplayName = "case only, twice")]
    [DataRow("scripting", "scripting|Excel|SCRIPTING", "Scripting|Excel", DisplayName = "case only, apart")]
    [DataRow("Scriptng", "Scriptng|Scripting|Scriptng", "Scripting", DisplayName = "twice around the library listed already")]
    [DataRow("Scriptng", "Scripting|Excel|Scriptng|Scriptng", "Scripting|Excel", DisplayName = "twice after the library listed already")]
    public void AReferenceListedMoreThanOnce_IsReplacedByTheLibraryOnce_WhereTheFirstEntryWas(string replaced, string listed, string expected)
    {
        var references = listed.Split('|').Select(name => name == "MSComCtl" ? Mscomctl : new RDCoreReference { Name = name });

        var changed = Apply(ProjectChange.ReplaceReference(replaced, "Scripting"), Project([.. references]), out var refused);

        Assert.IsNull(refused);
        CollectionAssert.AreEqual(expected.Split('|'), NamesOf(changed!));
    }

    [TestMethod]
    public void AReferenceListedTwiceWithDifferentMembers_IsReplacedByTheOneOfTheDescription()
    {
        var pinned = new RDCoreReference { Name = "Scriptng", Guid = Guid.NewGuid(), Major = 7, Minor = 7 };

        var changed = Apply(ProjectChange.ReplaceReference("scriptng", "Scripting"), Project(Mscomctl, new RDCoreReference { Name = "scriptng" }, pinned), out var refused);

        Assert.IsNull(refused);
        CollectionAssert.AreEqual(new[] { "MSComCtl", "Scripting" }, NamesOf(changed!));
        var scripting = changed!.ProjectInfo.References[1];
        Assert.AreEqual(Guid.Parse(ScriptingGuid), scripting.Guid);
        Assert.AreEqual(1, scripting.Major);
        Assert.AreEqual(0, scripting.Minor);
    }

    [TestMethod]
    public void AReferenceReplacedByALibraryNoDescriptionDescribes_IsKept_AndTheChangeIsRefused()
    {
        var change = ProjectChange.ReplaceReference("Scriptng", "Word");

        Assert.IsNull(Apply(change, Project(Misspelled), out var refused));
        Assert.AreEqual(change, refused);
    }

    [TestMethod]
    public void AReferenceTheProjectDoesNotHave_IsNotReplaced_AndTheProjectIsNotChanged()
    {
        var project = Project(Mscomctl);

        var changed = Apply(ProjectChange.ReplaceReference("Scriptng", "Scripting"), project, out var refused);

        Assert.IsNull(refused);
        Assert.AreSame(project, changed);
    }

    [TestMethod]
    public void AReferenceTheProjectCannotDoWithout_IsNotReplaced_AndTheChangeIsRefused()
    {
        var change = ProjectChange.ReplaceReference("Core", "Scripting");

        Assert.IsNull(Apply(change, Project(Unremovable), out var refused));
        Assert.AreEqual(change, refused);
    }

    [TestMethod]
    [DataRow(null, "Scripting")]
    [DataRow("Scriptng", " ")]
    public void AReplacementThatNamesNothing_IsRefused(string? replaced, string? library)
    {
        var change = ProjectChange.ReplaceReference(replaced!, library!);

        Assert.IsNull(Apply(change, Project(Misspelled), out var refused));
        Assert.AreEqual(change, refused);
    }

    [TestMethod]
    public void ARemoval_AndAReplacement_AreReadBackFromADiagnosticsData_WithTheirNames()
    {
        var fixes = new DiagnosticFixes
        {
            Project = new ProjectFix { Title = "Use Scripting", Changes = [ProjectChange.ReplaceReference("Scriptng", "Scripting"), ProjectChange.RemoveReference("Old")] },
        };

        var data = fixes.ToData();
        var read = DiagnosticFixes.Of(new OmniSharp.Extensions.LanguageServer.Protocol.Models.Diagnostic { Message = "finding", Data = data });

        Assert.AreEqual("ReplaceReference", (string?)data["project"]?["changes"]?[0]?["kind"]);
        Assert.AreEqual("Scriptng", (string?)data["project"]?["changes"]?[0]?["replaces"]);
        Assert.AreEqual("Scripting", (string?)data["project"]?["changes"]?[0]?["library"]);
        Assert.IsNull(data["project"]?["changes"]?[1]?["replaces"]);
        CollectionAssert.AreEqual(fixes.Project.Changes.ToArray(), read!.Project!.Changes.ToArray());
    }

    [TestMethod]
    public void TheAlternativeProjectFixes_AreReadBack_AfterTheFirst_InTheirOrder()
    {
        var fixes = new DiagnosticFixes
        {
            Project = new ProjectFix { Title = "Use Scripting", Changes = [ProjectChange.ReplaceReference("Scriptng", "Scripting")] },
            ProjectAlternatives = [new ProjectFix { Title = "Remove the reference", Changes = [ProjectChange.RemoveReference("Scriptng")], ChangesBehavior = true }],
        };

        var read = DiagnosticFixes.Of(new OmniSharp.Extensions.LanguageServer.Protocol.Models.Diagnostic { Message = "finding", Data = fixes.ToData() });

        Assert.AreEqual("Use Scripting", read!.Project!.Title);
        Assert.AreEqual("Remove the reference", read.ProjectAlternatives.Single().Title);
        Assert.IsTrue(read.ProjectAlternatives.Single().ChangesBehavior);
        Assert.AreEqual(ProjectChange.RemoveReference("Scriptng"), read.ProjectAlternatives.Single().Changes.Single());
    }

    [TestMethod]
    public void AFixWithNoAlternativeProjectFix_WritesNone_AndAFixOfAlternativesAlone_IsStillRead()
    {
        var plain = new DiagnosticFixes { Project = new ProjectFix { Changes = [ProjectChange.RemoveReference("Scriptng")] } }.ToData();
        var alone = new DiagnosticFixes { ProjectAlternatives = [new ProjectFix { Changes = [ProjectChange.RemoveReference("Scriptng")] }] }.ToData();

        Assert.IsNull(plain["projectAlternatives"]);
        Assert.AreEqual(1, DiagnosticFixes.Of(new OmniSharp.Extensions.LanguageServer.Protocol.Models.Diagnostic { Message = "finding", Data = alone })!.ProjectAlternatives.Count);
    }

    [TestMethod]
    [DataRow("en", "The project cannot drop its reference to 'Core': the project cannot do without it.")]
    [DataRow("fr", "Le projet ne peut pas abandonner sa référence à « Core » : il ne peut pas s'en passer.")]
    public void WhyAReferenceIsNotDropped_NamesIt_InTheLanguageOfTheReader(string language, string expected)
        => Assert.AreEqual(expected, ProjectFixText.Refused(ProjectChange.RemoveReference("Core"), "Module1.bas", new System.Globalization.CultureInfo(language)));

    [TestMethod]
    [DataRow("en", "The project cannot reference 'Scripting' in place of 'Scriptng': the platform has no description of 'Scripting', or the project cannot do without 'Scriptng'.")]
    [DataRow("fr", "Le projet ne peut pas référencer « Scripting » à la place de « Scriptng » : la plateforme n'a pas de description de « Scripting », ou le projet ne peut pas se passer de « Scriptng ».")]
    public void WhyAReferenceIsNotReplaced_NamesBoth_InTheLanguageOfTheReader(string language, string expected)
        => Assert.AreEqual(expected, ProjectFixText.Refused(ProjectChange.ReplaceReference("Scriptng", "Scripting"), "Module1.bas", new System.Globalization.CultureInfo(language)));
}
