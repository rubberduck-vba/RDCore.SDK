using RDCore.SDK.Extensibility;
using RDCore.SDK.Extensibility.Commands;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;

namespace RDCore.Tests.Extensibility.Commands;

/// <summary>
/// What <c>rdc describe-ext</c> writes in an extension's manifest of the verbs its assembly contributes to <c>rdc</c>
/// (<see cref="ProvidesCliVerbAttribute{TVerb}"/>, <see cref="ExtensionInfo.Verbs"/>): each verb's name, aliases and workspace, and its summary in each
/// language of the platform; and the summary <c>rdc</c> shows of it, in the language of its user.
/// </summary>
[TestClass]
public sealed class ProvidedCliVerbsTests
{
    private const string Summaries = "RDCore.SDK.Tests.Extensibility.Commands.VerbSummaries";

    /// <summary>
    /// A verb of the tests' own, which no test runs.
    /// </summary>
    public sealed class Verb : ICliVerb
    {
        /// <inheritdoc/>
        public Task<int> ExecuteAsync(CliVerbRun run, CancellationToken token) => throw new NotSupportedException();
    }

    // an assembly of its own for each test, which says what the test gives it.
    private static Assembly AssemblyWith(params CustomAttributeBuilder[] attributes)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName($"Extension{Guid.NewGuid():N}"), AssemblyBuilderAccess.Run);
        foreach (var attribute in attributes)
        {
            assembly.SetCustomAttribute(attribute);
        }

        return assembly;
    }

    private static CustomAttributeBuilder Provides(string name, string[]? aliases = null, CliVerbWorkspace workspace = CliVerbWorkspace.CurrentFolder)
    {
        var type = typeof(ProvidesCliVerbAttribute<Verb>);
        return new CustomAttributeBuilder(
            type.GetConstructor([typeof(string), typeof(string)])!,
            [name, Summaries],
            [type.GetProperty(nameof(ProvidesCliVerbAttribute<Verb>.Aliases))!, type.GetProperty(nameof(ProvidesCliVerbAttribute<Verb>.Workspace))!],
            [aliases ?? [], workspace]);
    }

    [TestMethod]
    public void AVerbAnAssemblyProvides_IsListedWithItsAliasesItsWorkspace_AndItsSummaryInEachLanguage()
    {
        var verbs = ProvidedCliVerbs.Reflect(AssemblyWith(Provides("test", ["t"], CliVerbWorkspace.FirstArgument), Provides("other")));

        Assert.HasCount(2, verbs);
        var test = verbs[0];
        Assert.AreEqual("test", test.Name);
        CollectionAssert.AreEqual(new[] { "t" }, test.Aliases);
        Assert.AreEqual(CliVerbWorkspace.FirstArgument, test.Workspace);
        Assert.AreEqual("Runs the tests of a workspace.", test.Summaries["en"]);
        Assert.AreEqual("Exécute les tests d’un espace de travail.", test.Summaries["fr"]);
        Assert.AreEqual("other", verbs[1].Name);
        Assert.AreEqual(CliVerbWorkspace.CurrentFolder, verbs[1].Workspace);
        Assert.IsEmpty(verbs[1].Summaries, "the resources say nothing of it");
    }

    [TestMethod]
    [DataRow("test", "t", DisplayName = "the same name")]
    [DataRow("other", "TEST", DisplayName = "an alias that is another verb's name, in another case")]
    public void TwoVerbsWrittenTheSameWay_AreRefused(string second, string alias)
    {
        var refused = Assert.ThrowsExactly<InvalidOperationException>(
            () => ProvidedCliVerbs.Reflect(AssemblyWith(Provides("test"), Provides(second, [alias]))));

        StringAssert.Contains(refused.Message, "provided twice");
    }

    [TestMethod]
    public void AnAssemblyThatProvidesNoVerb_ListsNone()
        => Assert.IsEmpty(ProvidedCliVerbs.Reflect(AssemblyWith()));

    [TestMethod]
    [DataRow("fr-CA", "en et fr", "fr", DisplayName = "a regional language: its parent's summary")]
    [DataRow("de-DE", "en et fr", "en", DisplayName = "a language the manifest has not: the English summary")]
    [DataRow("fr", "en", "en", DisplayName = "a manifest with English only")]
    [DataRow("fr", "", "", DisplayName = "a manifest with no summary: none")]
    public void TheSummaryRdcShows_IsInItsUsersLanguage_OrTheNearestOneTheManifestHas(string culture, string languages, string expected)
    {
        var all = new Dictionary<string, string> { ["en"] = "en", ["fr"] = "fr" };
        var verb = new ExtensionVerb
        {
            Name = "test",
            Aliases = ["t"],
            Summaries = all.Where(summary => languages.Contains(summary.Key, StringComparison.Ordinal)).ToDictionary(),
        };

        var described = verb.Describe(CultureInfo.GetCultureInfo(culture));

        Assert.AreEqual(expected, described.Summary);
        Assert.AreEqual("test", described.Name);
        CollectionAssert.AreEqual(new[] { "t" }, described.Aliases.ToArray());
        Assert.IsEmpty(described.Forms, "rdc passes the verb's arguments as they are written");
    }

    [TestMethod]
    [DataRow("test", true)]
    [DataRow("TEST", true)]
    [DataRow("t", true)]
    [DataRow("tests", false)]
    public void AVerb_IsCalledByItsNameOrAlias_InAnyCase(string spelling, bool expected)
        => Assert.AreEqual(expected, new ExtensionVerb { Name = "test", Aliases = ["t"] }.IsCalled(spelling));
}
