using Microsoft.Extensions.Configuration;
using RDCore.SDK.Server.Configuration;
using System.Globalization;
using System.Text.Json.Nodes;

namespace RDCore.Tests.Server.Configuration;

/// <summary>
/// What an editor's extension contributes for the platform's settings: every setting a client can change and that takes effect at the latest the contribution
/// asks for is offered, under its section's category, with its schema's type, bounds and default, and is read back by a server under its own key; every text
/// the contribution refers to is given, in each language of the platform.
/// </summary>
[TestClass]
public sealed class EditorSettingsContributionTests
{
    private static readonly IReadOnlyDictionary<string, SettingsSchema> Described
        = SettingsSchema.Languages.ToDictionary(language => language, language => SettingsSchema.PlatformIn(CultureInfo.GetCultureInfo(language)));

    private static SettingsSchema First => Described[SettingsSchema.Languages[0]];

    // each property of the contribution, by its key, with the id of the category it is in.
    private static Dictionary<string, (string Category, JsonObject Property)> PropertiesOf(EditorSettingsContribution contribution)
        => contribution.Configuration.Cast<JsonObject>()
            .SelectMany(category => category["properties"]!.AsObject()
                .Select(property => (Category: (string)category["id"]!, property.Key, Property: property.Value!.AsObject())))
            .ToDictionary(entry => entry.Key, entry => (entry.Category, entry.Property));

    [TestMethod]
    [DataRow(SettingReach.Live)]
    [DataRow(SettingReach.NextStart)]
    public void TheSettingsOffered_AreTheOnesAClientCanChange_ThatTakeEffectByTheReachAskedFor(SettingReach reach)
    {
        var expected = First.Settings.Where(setting => setting.IsSettable && setting.Reach <= reach).Select(EditorSettingsContribution.KeyOf).ToArray();
        Assert.IsTrue(First.Settings.Any(setting => !setting.IsSettable), "the platform has settings a client cannot change");
        Assert.IsTrue(First.Settings.Any(setting => setting.IsSettable && setting.Reach == SettingReach.NextStart),
            "it has some that take effect at the next start");

        var offered = PropertiesOf(EditorSettingsContribution.Of(Described, reach)).Keys.ToArray();

        CollectionAssert.AreEquivalent(expected, offered);
    }

    [TestMethod]
    public void ASettingsKey_IsTheSectionTheServerAsksFor_AndTheSettingsKeyInCamelCase_UnderItsSectionsCategory()
    {
        var properties = PropertiesOf(EditorSettingsContribution.Of(Described));

        Assert.AreEqual("rdcore.inlayHints", properties["rdcore.inlayHints.arguments"].Category);
        Assert.AreEqual("rdcore.formatting", properties["rdcore.formatting.indentSpaces"].Category);
    }

    // what the editor answers for its section is what the server reads, whatever the case of the editor's keys: every key the contribution offers is read back
    // as the setting it was made of.
    [TestMethod]
    public void EveryOfferedKey_IsReadBackByTheServer_AsTheSettingItIsOf()
    {
        foreach (var setting in First.Settings.Where(setting => setting.IsSettable && setting.Reach == SettingReach.Live))
        {
            var answered = new ConfigurationBuilder()
                .AddInMemoryCollection([new(EditorSettingsContribution.KeyOf(setting).Replace('.', ':'), "x")])
                .Build();

            var read = LiveSettingsProtocol.Read(answered).Single().Key;

            Assert.AreSame(setting, First.Governing($"{SettingsSchema.Root}:{read}"), setting.Key);
        }
    }

    [TestMethod]
    public void EachOfferedSetting_HasItsSchemasTypeBoundsAndDefault()
    {
        var properties = PropertiesOf(EditorSettingsContribution.Of(Described));

        foreach (var setting in First.Settings.Where(setting => setting.IsSettable && setting.Reach == SettingReach.Live))
        {
            var property = properties[EditorSettingsContribution.KeyOf(setting)].Property;
            switch (setting.Kind)
            {
                case SettingValueKind.Boolean:
                    Assert.AreEqual("boolean", (string?)property["type"], setting.Key);
                    Assert.AreEqual(bool.Parse(setting.Default!), (bool)property["default"]!, setting.Key);
                    break;
                case SettingValueKind.Integer:
                    Assert.AreEqual("integer", (string?)property["type"], setting.Key);
                    Assert.AreEqual(long.Parse(setting.Default!, CultureInfo.InvariantCulture), (long)property["default"]!, setting.Key);
                    break;
                case SettingValueKind.Choice:
                    Assert.AreEqual("string", (string?)property["type"], setting.Key);
                    CollectionAssert.AreEqual(setting.Choices.ToArray(), property["enum"]!.AsArray().Select(choice => (string?)choice).ToArray(), setting.Key);
                    Assert.AreEqual(setting.Default, (string?)property["default"], setting.Key);
                    break;
                case SettingValueKind.TextList or SettingValueKind.DiagnosticCodeList:
                    Assert.AreEqual("array", (string?)property["type"], setting.Key);
                    Assert.IsNull(property["default"], setting.Key);
                    break;
                default:
                    Assert.AreEqual("string", (string?)property["type"], setting.Key);
                    Assert.AreEqual(setting.Default, (string?)property["default"], setting.Key);
                    break;
            }
        }
    }

    // the bounds a setting declares are the editor's too; the bounds of the number's own type are none.
    [TestMethod]
    public void ANumberWithDeclaredBounds_IsBoundedInTheEditor_AsInTheSchema()
    {
        Assert.IsTrue(First.TryFind("Formatting.IndentSpaces", out var setting));
        Assert.IsTrue(setting.Maximum < int.MaxValue, "the setting declares its bounds");

        var property = PropertiesOf(EditorSettingsContribution.Of(Described))[EditorSettingsContribution.KeyOf(setting)].Property;

        Assert.AreEqual(setting.Minimum, (long?)property["minimum"]);
        Assert.AreEqual(setting.Maximum, (long?)property["maximum"]);
    }

    // a setting that decides what a program may do to the machine is the machine's, and an untrusted workspace does not set it; any other is a folder's.
    [TestMethod]
    public void ATrustSensitiveSetting_IsTheMachines_AndRestricted_AndNoOtherIs()
    {
        var offered = First.Settings.Where(setting => setting.IsSettable && setting.Reach <= SettingReach.NextStart).ToList();
        Assert.IsTrue(offered.Any(setting => setting.IsTrustSensitive), "the platform has trust-sensitive settings a client can change");

        var contribution = EditorSettingsContribution.Of(Described, SettingReach.NextStart);
        var properties = PropertiesOf(contribution);

        foreach (var setting in offered)
        {
            var scope = (string?)properties[EditorSettingsContribution.KeyOf(setting)].Property["scope"];
            Assert.AreEqual(setting.IsTrustSensitive ? "machine" : "resource", scope, setting.Key);
        }

        CollectionAssert.AreEquivalent(
            offered.Where(setting => setting.IsTrustSensitive).Select(EditorSettingsContribution.KeyOf).ToArray(), contribution.RestrictedKeys.ToArray());
    }

    // every placeholder of the contribution has a text in the first language, which the editor shows where another has none; each other language has a text of
    // its own for each, its translation.
    [TestMethod]
    public void EveryTextTheContributionRefersTo_IsGiven_InEachLanguage()
    {
        var contribution = EditorSettingsContribution.Of(Described);
        var placeholders = contribution.Configuration.Cast<JsonObject>()
            .SelectMany(category => new[] { (string?)category["title"] }
                .Concat(category["properties"]!.AsObject().Select(property => (string?)property.Value!["description"])))
            .Select(placeholder => placeholder!.Trim('%'))
            .ToArray();
        Assert.IsNotEmpty(placeholders);

        foreach (var language in SettingsSchema.Languages)
        {
            var missing = placeholders.Where(key => !contribution.Texts[language].ContainsKey(key)).ToArray();
            CollectionAssert.AreEqual(Array.Empty<string>(), missing, $"no text in {language}: {string.Join(", ", missing)}");
        }

        foreach (var language in SettingsSchema.Languages.Skip(1))
        {
            var untranslated = placeholders.Where(key => contribution.Texts[language][key] == contribution.Texts[SettingsSchema.Languages[0]][key]).ToArray();
            CollectionAssert.AreEqual(Array.Empty<string>(), untranslated, $"not translated to {language}: {string.Join(", ", untranslated)}");
        }
    }

    // a section nothing gives a title is headed with its name, which the first language's text says.
    [TestMethod]
    public void ASectionWithNoTitle_IsHeadedWithItsName()
    {
        var schema = SettingsSchema.From([new SettingDescriptor { Key = "Widgets.Enabled", Kind = SettingValueKind.Boolean, Default = bool.TrueString }]);

        var contribution = EditorSettingsContribution.Of(new Dictionary<string, SettingsSchema> { [SettingsSchema.Languages[0]] = schema });

        Assert.AreEqual("Widgets", contribution.Texts[SettingsSchema.Languages[0]]["rdcore.widgets.title"]);
    }

    [TestMethod]
    public void AContributionOfSettingsNotDescribedInThePlatformsFirstLanguage_IsRefused()
        => Assert.Throws<ArgumentException>(() => EditorSettingsContribution.Of(new Dictionary<string, SettingsSchema> { ["fr"] = SettingsSchema.Platform }));
}
