using Microsoft.Extensions.Configuration;
using RDCore.SDK.Server.Configuration;
using System.Globalization;
using System.Text.Json.Nodes;

namespace RDCore.Tests.Server.Configuration;

/// <summary>
/// What a VS Code extension contributes for the platform's settings: every setting whose change applies at once is offered, under its section's category, with
/// its schema's type, bounds and default, and is read back by a server under its own key; every text the contribution refers to is given, in each language of
/// the platform.
/// </summary>
[TestClass]
public sealed class VsCodeSettingsContributionTests
{
    private static readonly SettingsSchema First = SettingsSchema.PlatformIn(CultureInfo.GetCultureInfo(SettingsSchema.Languages[0]));

    private static readonly VsCodeSettingsContribution Platform = VsCodeSettingsContribution.Of(SettingsSchema.PlatformIn);

    // each property of the contribution, by its key, with the id of the category it is in.
    private static Dictionary<string, (string Category, JsonObject Property)> PropertiesOf(VsCodeSettingsContribution contribution)
        => contribution.Configuration.Cast<JsonObject>()
            .SelectMany(category => category["properties"]!.AsObject()
                .Select(property => (Category: (string)category["id"]!, property.Key, Property: property.Value!.AsObject())))
            .ToDictionary(entry => entry.Key, entry => (entry.Category, entry.Property));

    private static IEnumerable<SettingDescriptor> Live => First.Settings.Where(setting => setting.Reach == SettingReach.Live);

    [TestMethod]
    public void TheSettingsOffered_AreTheOnesWhoseChangeAppliesAtOnce()
    {
        Assert.IsTrue(First.Settings.Any(setting => setting.IsSettable && setting.Reach != SettingReach.Live),
            "the platform has settings a client can change that take effect later");

        var offered = PropertiesOf(Platform).Keys.ToArray();

        CollectionAssert.AreEquivalent(Live.Select(VsCodeSettingsContribution.KeyOf).ToArray(), offered);
    }

    [TestMethod]
    public void ASettingsKey_IsTheSectionTheServerAsksFor_AndTheSettingsKeyInCamelCase_UnderItsSectionsCategory()
    {
        var properties = PropertiesOf(Platform);

        Assert.AreEqual("rdcore.inlayHints", properties["rdcore.inlayHints.arguments"].Category);
        Assert.AreEqual("rdcore.formatting", properties["rdcore.formatting.indentSpaces"].Category);
    }

    // what VS Code answers for its section is what the server reads, whatever the case of VS Code's keys: every key the contribution offers is read back
    // as the setting it was made of.
    [TestMethod]
    public void EveryOfferedKey_IsReadBackByTheServer_AsTheSettingItIsOf()
    {
        Assert.IsTrue(Live.Any(), "the platform has settings whose change applies at once");

        foreach (var setting in Live)
        {
            var answered = new ConfigurationBuilder()
                .AddInMemoryCollection([new(VsCodeSettingsContribution.KeyOf(setting).Replace('.', ':'), "x")])
                .Build();

            var read = LiveSettingsProtocol.Read(answered).Single().Key;

            Assert.AreSame(setting, First.Governing($"{SettingsSchema.Root}:{read}"), setting.Key);
        }
    }

    [TestMethod]
    public void EachOfferedSetting_HasItsSchemasTypeValuesAndDefault()
    {
        Assert.IsTrue(Live.Any(), "the platform has settings whose change applies at once");
        var properties = PropertiesOf(Platform);

        foreach (var setting in Live)
        {
            var property = properties[VsCodeSettingsContribution.KeyOf(setting)].Property;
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

    // the bounds a setting declares are VS Code's too; a bound that is the limit of the number's own type is not written.
    [TestMethod]
    public void ANumberWithDeclaredBounds_IsBoundedInVSCode_AsInTheSchema()
    {
        Assert.IsTrue(First.TryFind("Formatting.IndentSpaces", out var setting));
        Assert.IsTrue(setting.Maximum < int.MaxValue, "the setting declares its bounds");

        var property = PropertiesOf(Platform)[VsCodeSettingsContribution.KeyOf(setting)].Property;

        Assert.AreEqual(setting.Minimum, (long?)property["minimum"]);
        Assert.AreEqual(setting.Maximum, (long?)property["maximum"]);
    }

    // a setting that decides what a program may do to the machine is the machine's, which VS Code never reads from a workspace; any other is a folder's.
    [TestMethod]
    public void ATrustSensitiveSetting_IsTheMachines_AndNoOtherIs()
    {
        var schema = SettingsSchema.From(
        [
            new SettingDescriptor { Key = "Widgets.Allowed", Kind = SettingValueKind.Boolean, Default = bool.FalseString, IsTrustSensitive = true },
            new SettingDescriptor { Key = "Widgets.Shown", Kind = SettingValueKind.Boolean, Default = bool.TrueString },
        ]);

        var properties = PropertiesOf(VsCodeSettingsContribution.Of(_ => schema));

        Assert.AreEqual("machine", (string?)properties["rdcore.widgets.allowed"].Property["scope"]);
        Assert.AreEqual("resource", (string?)properties["rdcore.widgets.shown"].Property["scope"]);
    }

    // every placeholder of the contribution has a text in the first language, which VS Code shows where another has none; each other language has a text of
    // its own for each, its translation.
    [TestMethod]
    public void EveryTextTheContributionRefersTo_IsGiven_InEachLanguage()
    {
        var placeholders = Platform.Configuration.Cast<JsonObject>()
            .SelectMany(category => new[] { (string?)category["title"] }
                .Concat(category["properties"]!.AsObject().Select(property => (string?)property.Value!["description"])))
            .Select(placeholder => placeholder!.Trim('%'))
            .ToArray();
        Assert.IsNotEmpty(placeholders);
        CollectionAssert.AreEquivalent(SettingsSchema.Languages.ToArray(), Platform.Texts.Keys.ToArray());

        foreach (var language in SettingsSchema.Languages)
        {
            var missing = placeholders.Where(key => !Platform.Texts[language].ContainsKey(key)).ToArray();
            CollectionAssert.AreEqual(Array.Empty<string>(), missing, $"no text in {language}: {string.Join(", ", missing)}");
        }

        foreach (var language in SettingsSchema.Languages.Skip(1))
        {
            var untranslated = placeholders.Where(key => Platform.Texts[language][key] == Platform.Texts[SettingsSchema.Languages[0]][key]).ToArray();
            CollectionAssert.AreEqual(Array.Empty<string>(), untranslated, $"not translated to {language}: {string.Join(", ", untranslated)}");
        }
    }

    // a section's title is the platform's, however the schema was composed: one read back from its descriptors (as a composition of the platform's, an
    // application's and its extensions' settings is) has the same titles.
    [TestMethod]
    public void ASectionsTitle_IsThePlatforms_HoweverTheSchemaWasComposed()
    {
        var composed = VsCodeSettingsContribution.Of(culture => SettingsSchema.From(SettingsSchema.PlatformIn(culture).Settings));

        foreach (var language in SettingsSchema.Languages)
        {
            var titles = Platform.Texts[language].Where(text => text.Key.EndsWith(".title", StringComparison.Ordinal)).ToArray();
            Assert.IsTrue(titles.Any(title => !title.Key.Equals($"rdcore.{title.Value}.title", StringComparison.OrdinalIgnoreCase)),
                "some section has a title other than its name");
            CollectionAssert.IsSubsetOf(titles, composed.Texts[language].ToArray(), language);
        }
    }

    // a section the platform gives no title is headed with its name, which the first language's text says.
    [TestMethod]
    public void ASectionWithNoTitle_IsHeadedWithItsName()
    {
        var schema = SettingsSchema.From([new SettingDescriptor { Key = "Widgets.Enabled", Kind = SettingValueKind.Boolean, Default = bool.TrueString }]);

        var contribution = VsCodeSettingsContribution.Of(_ => schema);

        Assert.AreEqual("Widgets", contribution.Texts[SettingsSchema.Languages[0]]["rdcore.widgets.title"]);
    }
}
