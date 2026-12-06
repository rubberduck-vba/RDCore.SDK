using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RDCore.SDK.Server.Configuration;

/// <summary>
/// What a VS Code extension contributes to VS Code's settings, so that a user changes the platform's settings there: the <c>contributes.configuration</c> of
/// its <c>package.json</c>, and the texts of its <c>package.nls.json</c> files, one for each language of the platform.
/// </summary>
/// <remarks>
/// <para>
/// A setting's key in VS Code is the section a server asks its client for (<see cref="LiveSettingsProtocol.Section"/>) followed by the setting's key, each
/// part in camel case: <c>rdcore.inlayHints.arguments</c> for <c>InlayHints.Arguments</c>. A server reads the client's answer back without regard to case, so
/// the key needs no translation on the way back.
/// </para>
/// <para>
/// The settings offered are the ones whose change applies at once (<see cref="SettingReach.Live"/>), grouped by the section their key begins with, in the
/// order the schema has them: a category each, headed with the title the platform gives the section, or with its name where the platform
/// gives it none. Each setting is offered with its type, its values, its bounds, its default (<see cref="SettingDescriptor.Default"/>) and its description.
/// A setting that decides what a program may do to the machine it runs on (<see cref="SettingDescriptor.IsTrustSensitive"/>) is the machine's alone: VS Code
/// reads it from the user's settings only, never from a workspace's.
/// </para>
/// </remarks>
public sealed record class VsCodeSettingsContribution
{
    /// <summary>
    /// The categories of settings, as <c>contributes.configuration</c> has them: each with its <c>id</c>, its <c>title</c>, its <c>order</c> and its
    /// <c>properties</c>. A title and a description are a placeholder (<c>%rdcore.inlayHints.arguments.description%</c>) for a text of <see cref="Texts"/>.
    /// </summary>
    public JsonArray Configuration { get; init; } = [];

    /// <summary>
    /// The texts of the placeholders, by language (<see cref="SettingsSchema.Languages"/>): the first language's is <c>package.nls.json</c>, another's is
    /// <c>package.nls.&lt;language&gt;.json</c>. Where a language has no text for a placeholder, VS Code shows the first language's.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Texts { get; init; }
        = new Dictionary<string, IReadOnlyDictionary<string, string>>();

    /// <summary>
    /// The key of a setting in VS Code: <c>rdcore.inlayHints.arguments</c>.
    /// </summary>
    /// <param name="setting">The setting.</param>
    public static string KeyOf(SettingDescriptor setting) => KeyOf(setting.Key);

    /// <summary>
    /// What a VS Code extension contributes for the settings of a schema, described in each language of the platform (<see cref="SettingsSchema.Languages"/>).
    /// </summary>
    /// <param name="describedIn">
    /// The schema, described in a language: <see cref="SettingsSchema.PlatformIn"/>, or a composition of it. The first language's gives the settings, their
    /// order and their defaults.
    /// </param>
    public static VsCodeSettingsContribution Of(Func<CultureInfo, SettingsSchema> describedIn)
    {
        var languages = SettingsSchema.Languages.Select(language => (Name: language, Culture: CultureInfo.GetCultureInfo(language))).ToList();
        var schema = describedIn(languages[0].Culture);
        var offered = schema.Settings.Where(setting => setting.Reach == SettingReach.Live).ToList();
        var categories = offered.GroupBy(setting => SectionOf(setting.Key), StringComparer.OrdinalIgnoreCase).ToList();

        var configuration = new JsonArray();
        foreach (var (category, order) in categories.Select((category, order) => (category, order)))
        {
            var properties = new JsonObject();
            foreach (var (setting, position) in category.Select((setting, position) => (setting, position)))
            {
                properties[KeyOf(setting)] = PropertyOf(setting, position);
            }

            configuration.Add(new JsonObject
            {
                ["id"] = KeyOf(category.Key),
                ["title"] = $"%{TitleKeyOf(category.Key)}%",
                ["order"] = order,
                ["properties"] = properties,
            });
        }

        var texts = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (language, index) in languages.Select((language, index) => (language, index)))
        {
            var inLanguage = index == 0 ? schema : describedIn(language.Culture);
            var text = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var category in categories)
            {
                if ((SettingsSchema.TitleOf(category.Key, language.Culture) ?? (index == 0 ? category.Key : null)) is { } title)
                {
                    text[TitleKeyOf(category.Key)] = title;
                }
            }

            foreach (var setting in offered)
            {
                if (DescriptionOf(inLanguage, setting) is { } description)
                {
                    text[DescriptionKeyOf(setting)] = description;
                }
            }

            texts[language.Name] = text;
        }

        return new VsCodeSettingsContribution { Configuration = configuration, Texts = texts };
    }

    private static string KeyOf(string key)
        => string.Join('.', [LiveSettingsProtocol.Section, .. key.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName)]);

    private static string SectionOf(string key) => key.Split('.')[0];

    private static string TitleKeyOf(string section) => $"{KeyOf(section)}.title";

    private static string DescriptionKeyOf(SettingDescriptor setting) => $"{KeyOf(setting)}.description";

    private static string? DescriptionOf(SettingsSchema schema, SettingDescriptor setting)
        => schema.TryFind(setting.Key, out var described) ? described.Description : null;

    private static JsonObject PropertyOf(SettingDescriptor setting, int order)
    {
        var property = new JsonObject();
        switch (setting.Kind)
        {
            case SettingValueKind.Boolean:
                property["type"] = "boolean";
                if (setting.Default is { } flag)
                {
                    property["default"] = bool.Parse(flag);
                }

                break;
            case SettingValueKind.Integer:
                property["type"] = "integer";
                if (setting.Default is { } number)
                {
                    property["default"] = long.Parse(number, NumberStyles.Integer, CultureInfo.InvariantCulture);
                }

                // a bound that is the limit of the number's own type is not written: the setting declares none.
                if (setting.Minimum is { } least && least is not (int.MinValue or long.MinValue))
                {
                    property["minimum"] = least;
                }

                if (setting.Maximum is { } greatest && greatest is not (int.MaxValue or long.MaxValue))
                {
                    property["maximum"] = greatest;
                }

                break;
            case SettingValueKind.Choice:
                property["type"] = "string";
                property["enum"] = new JsonArray([.. setting.Choices.Select(choice => (JsonNode?)choice)]);
                if (setting.Default is { } chosen)
                {
                    property["default"] = chosen;
                }

                break;
            case SettingValueKind.TextList:
            case SettingValueKind.DiagnosticCodeList:
                property["type"] = "array";
                property["items"] = new JsonObject { ["type"] = "string" };
                // a list has no default a descriptor says (SettingDescriptor.Default): none is written rather than a wrong one.
                break;
            default:
                property["type"] = "string";
                if (setting.Default is { } text)
                {
                    property["default"] = text;
                }

                break;
        }

        property["scope"] = setting.IsTrustSensitive ? "machine" : "resource";
        property["order"] = order;
        if (setting.Description is not null)
        {
            property["description"] = $"%{DescriptionKeyOf(setting)}%";
        }

        return property;
    }
}
