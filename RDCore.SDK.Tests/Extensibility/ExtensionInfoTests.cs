using System.Text.Json;
using RDCore.SDK.Client;
using RDCore.SDK.Extensibility;
using RDCore.SDK.Extensibility.Annotations;
using RDCore.SDK.Extensibility.Commands;
using RDCore.SDK.Platform;

namespace RDCore.Tests.Extensibility;

/// <summary>
/// The extension manifest file (<c>extension.manifest.json</c>) is what <c>rdc describe-ext</c> writes, an extension package carries, and the language server
/// reads at platform assembly: every member is written under its own name, in one shape on both sides.
/// </summary>
[TestClass]
public sealed class ExtensionInfoTests
{
    private static readonly ExtensionInfo Manifest = new()
    {
        Name = "Ext.exe",
        Title = "Ext",
        Version = new Version(1, 2, 3),
        Publisher = "Publisher",
        PublisherWebUrl = "https://example.com",
        Description = "An extension.",
        FileHash = "aGFzaA==",
        FileHashes = new Dictionary<string, string> { ["Ext.exe"] = "aGFzaA==", ["lib/Ext.dll"] = "bGli" },
        Capabilities = [new PlatformExtensionServerCapability("Diagnostics")],
        DiagnosticPrefix = "EXT",
        IsCoreExtension = true,
        SdkVersion = PlatformVersion.Parse("0.2.1-alpha"),
        RuntimeIdentifier = "linux-x64",
        Libraries = [new("RDTest", "Symbols/RDTest.json", "Ext.Runtime.dll", "Ext.Runtime.RDTestFactory") { SdkVersion = PlatformVersion.Parse("0.2.8") }],
        PlatformServices = ["RunProcedures"],
        Annotations =
        [
            new AnnotationDeclaration
            {
                Name = "Fixture",
                Targets = AnnotationTargets.Member,
                Parameters = [new AnnotationParameter { Name = "Label", Takes = AnnotationArgumentKind.Text }],
            },
        ],
        AnnotationDescriptions = new()
        {
            ["en"] = new() { ["Fixture"] = "Marks a fixture.", ["Fixture_Label"] = "The label." },
            ["fr"] = new() { ["Fixture"] = "Marque un montage." },
        },
        Verbs =
        [
            new ExtensionVerb
            {
                Name = "test",
                Aliases = ["t"],
                Summaries = new() { ["en"] = "Runs the tests.", ["fr"] = "Exécute les tests." },
                Workspace = CliVerbWorkspace.FirstArgument,
            },
        ],
        ClientRequests =
        [
            new ExtensionClientRequests
            {
                Prefix = "rdcore/test/",
                Requests = ["rdcore/test/discover", "rdcore/test/run"],
                ClientNotifications = ["rdcore/test/stop"],
                Notifications = ["rdcore/test/result"],
            },
        ],
    };

    // IsCoreExtension is the platform's to say, and is never written. The annotation's JSON is the declaration's own (AnnotationDeclarationTests).
    // one line of JSON, written here on several.
    private static readonly string Golden = """
        {"Name":"Ext.exe","Title":"Ext","Id":"Ext","Version":"1.2.3","Publisher":"Publisher","PublisherWebUrl":"https://example.com",
        "Description":"An extension.","FileHash":"aGFzaA==","FileHashes":{"Ext.exe":"aGFzaA==","lib/Ext.dll":"bGli"},
        "Capabilities":[{"Name":"Diagnostics","IsSupported":true}],"DiagnosticPrefix":"EXT",
        "SdkVersion":"0.2.1-alpha","RuntimeIdentifier":"linux-x64","Settings":[],"SettingDescriptions":{},
        "Libraries":[{"Name":"RDTest","Description":"Symbols/RDTest.json","Assembly":"Ext.Runtime.dll",
        "Factory":"Ext.Runtime.RDTestFactory","SdkVersion":"0.2.8"}],
        "PlatformServices":["RunProcedures"],
        "Annotations":[{"Name":"Fixture","Aliases":[],"Targets":"Member","ModuleKinds":"All","Repeats":false,
        "Parameters":[{"Name":"Label","Takes":"Text","IsOptional":false,"Repeats":false}],"IsDeprecated":false,"ReplacedBy":null,"IsEntryPoint":false}],
        "AnnotationDescriptions":{"en":{"Fixture":"Marks a fixture.","Fixture_Label":"The label."},"fr":{"Fixture":"Marque un montage."}},
        "Verbs":[{"Name":"test","Aliases":["t"],"Summaries":{"en":"Runs the tests.","fr":"Ex\u00E9cute les tests."},"Workspace":"FirstArgument"}],
        "ClientRequests":[{"Prefix":"rdcore/test/","Requests":["rdcore/test/discover","rdcore/test/run"],"ClientNotifications":["rdcore/test/stop"],
        "Notifications":["rdcore/test/result"]}]}
        """.ReplaceLineEndings(string.Empty);

    [TestMethod]
    public void AManifest_IsWrittenAsItsGolden()
        => Assert.AreEqual(Golden, JsonSerializer.Serialize(Manifest));

    [TestMethod]
    public void TheGolden_IsReadBackAsTheManifest()
    {
        var read = JsonSerializer.Deserialize<ExtensionInfo>(Golden)!;

        Assert.AreEqual(Golden, JsonSerializer.Serialize(read));
        Assert.IsFalse(read.IsCoreExtension);
        Assert.AreEqual(CliVerbWorkspace.FirstArgument, Assert.ContainsSingle(read.Verbs).Workspace);
        Assert.IsTrue(read.Verbs[0].IsCalled("t"));
        var protocol = Assert.ContainsSingle(read.ClientRequests);
        CollectionAssert.AreEqual(
            new[] { "rdcore/test/discover", "rdcore/test/run", "rdcore/test/stop", "rdcore/test/result" }, protocol.Methods.ToArray());
        Assert.IsNull(protocol.Refusal());
        Assert.AreEqual("0.2.1-alpha", read.SdkVersion?.Text);
        Assert.AreEqual("linux-x64", read.RuntimeIdentifier);
        Assert.AreEqual("bGli", read.FileHashes?["lib/Ext.dll"]);
        Assert.AreEqual("Label", Assert.ContainsSingle(Assert.ContainsSingle(read.Annotations).Parameters).Name);
        Assert.AreEqual("Marque un montage.", read.AnnotationDescriptions["fr"]["Fixture"]);
        Assert.AreEqual(Manifest.Libraries[0], Assert.ContainsSingle(read.Libraries));
        Assert.IsTrue(read.Uses<RunProcedures>());
        Assert.IsFalse(read.Uses<StaticSemantics>());
    }

    [TestMethod]
    public void AnExtension_ProvidesTheCapabilitiesItsManifestHasAsSupported_AndNoOther()
    {
        // as rdc describe-ext writes them: the capability types' names.
        var manifest = Manifest with
        {
            Capabilities = [new(nameof(DiagnoseDocument)), new(nameof(CliCommand), IsSupported: false)],
        };

        Assert.IsTrue(manifest.Provides<DiagnoseDocument>());
        Assert.IsFalse(manifest.Provides<CliCommand>(), "declared, and not supported");
        Assert.IsFalse(manifest.Provides<DiagnoseProject>(), "not declared");
    }
}
