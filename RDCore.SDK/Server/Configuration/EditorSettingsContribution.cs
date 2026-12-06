using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RDCore.SDK.Server.Configuration;

/// <summary>
/// What an editor's extension contributes to the editor's settings, so that a user changes the platform's settings there: the <c>contributes.configuration</c>
/// of a VS Code extension's <c>package.json</c>, and the texts of its <c>package.nls.json</c> files, one for each language of the platform.
/// </summary>
/// <remarks>
/// <para>
/// A setting's key in the editor is the section a server asks its client for (<see cref="LiveSettingsProtocol.Section"/>) followed by the setting's key, each
/// part in camel case: <c>rdcore.inlayHints.arguments</c> for <c>InlayHints.Arguments</c>. A server reads the client's answer back without regard to case, so
/// the key needs no translation on the way back.
/// </para>
/// <para>
/// The settings are grouped by the section their key begins with, in the order the schema has them: a category each, headed with the section's title
/// (<see cref="SettingsSchema.TitleOf"/>), or with its name where nothing gives it one. Each setting is offered with its type, its values, its bounds, its
/// default (<see cref="SettingDescriptor.Default"/>) and its description. A setting that decides what a program may do to the machine it runs on
/// (<see cref="SettingDescriptor.IsTrustSensitive"/>) is the machine's alone, never a workspace's, and an untrusted workspace does not set it
/// (<see cref="RestrictedKeys"/>).
/// </para>
/// </remarks>
public sealed record class EditorSettingsContribution
{
    /// <summary>
    /// The categories of settings, as <c>contributes.configuration</c> has them: each with its <c>id</c>, its <c>title</c>, its <c>order</c> and its
    /// <c>properties</c>. A title and a description are a placeholder (<c>%rdcore.inlayHints.arguments.description%</c>) for a text of <see cref="Texts"/>.
    /// </summary>
    public JsonArray Configuration { get; init; } = [];

    /// <summary>
    /// The texts of the placeholders, by language (<see cref="SettingsSchema.Languages"/>): the first language's is <c>package.nls.json</c>, another's is
    /// <c>package.nls.&lt;language&gt;.json</c>. A text a language has none of is the first language's in the editor.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Texts { get; init; }
        = new Dictionary<string, IReadOnlyDictionary<string, string>>();

    /// <summary>
    /// The keys of the settings an untrusted workspace does not set: <c>capabilities.untrustedWorkspaces.restrictedConfigurations</c>.
    /// </summary>
    public IReadOnlyList<string> RestrictedKeys { get; init; } = [];

    /// <summary>
    /// The key of a setting in the editor: <c>rdcore.inlayHints.arguments</c>.
    /// </summary>
    /// <param name="setting">The setting.</param>
    public static string KeyOf(SettingDescriptor setting) => KeyOf(setting.Key);

    /// <summary>
    /// What an editor's extension contributes for the settings of a schema, described in each language of the platform.
    /// </summary>
    /// <param name="described">
    /// The schema in each language it is described in, by the language's two-letter name; the first language of the platform's
    /// (<see cref="SettingsSchema.Languages"/>) is required, and gives the settings, their order and their defaults.
    /// </param>
    /// <param name="reach">
    /// When a change of an offered setting takes effect, at the latest: <see cref="SettingReach.Live"/> offers only the settings a change of applies at once. A
    /// setting a client cannot change (<see cref="SettingDescriptor.IsSettable"/>) is never offered.
    /// </param>
    /// <exception cref="ArgumentException">The schema is not given in the platform's first language.</exception>
    public static EditorSettingsContribution Of(IReadOnlyDictionary<string, SettingsSchema> described, SettingReach reach = SettingReach.Live)
    {
        var first = SettingsSchema.Languages[0];
        if (!described.TryGetValue(first, out var schema))
        {
            throw new ArgumentException($"The settings are not described in '{first}', the platform's first language.", nameof(described));
        }

        var offered = schema.Settings.Where(setting => setting.IsSettable && setting.Reach <= reach).ToList();
        var categories = offered.GroupBy(setting => SectionOf(setting.Key), StringComparer.OrdinalIgnoreCase).ToList();

        var configuration = new JsonArray();
        foreach (var (category, order) in categories.Select((category, order) => (category, order)))
        {
            var properties = new JsonObject();
            foreach (var (setting, position) in category.Select((setting, position) => (setting, position)))
            {
                properties[KeyOf(setting)] = PropertyOf(setting, position, setting.Description is not null);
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
        foreach (var (language, inLanguage) in described)
        {
            var text = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var category in categories)
            {
                if ((inLanguage.TitleOf(category.Key) ?? (language == first ? category.Key : null)) is { } title)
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

            texts[language] = text;
        }

        return new EditorSettingsContribution
        {
            Configuration = configuration,
            Texts = texts,
            RestrictedKeys = [.. offered.Where(setting => setting.IsTrustSensitive).Select(KeyOf)],
        };
    }

    private static string KeyOf(string key)
        => string.Join('.', [LiveSettingsProtocol.Section, .. key.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName)]);

    private static string SectionOf(string key) => key.Split('.')[0];

    private static string TitleKeyOf(string section) => $"{KeyOf(section)}.title";

    private static string DescriptionKeyOf(SettingDescriptor setting) => $"{KeyOf(setting)}.description";

    private static string? DescriptionOf(SettingsSchema schema, SettingDescriptor setting)
        => schema.TryFind(setting.Key, out var described) ? described.Description : null;

    private static JsonObject PropertyOf(SettingDescriptor setting, int order, bool isDescribed)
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

                // the bounds of the number's own type are no bounds of the setting's.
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
        if (isDescribed)
        {
            property["description"] = $"%{DescriptionKeyOf(setting)}%";
        }

        return property;
    }
}
