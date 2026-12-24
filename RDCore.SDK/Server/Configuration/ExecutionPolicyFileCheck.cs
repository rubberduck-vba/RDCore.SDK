using System.Text.Json;
using RDCore.SDK.Runtime;

namespace RDCore.SDK.Server.Configuration;

// refuses what a settings file says of the execution policy and the binder would drop or fail on, where a restriction may be lost with it: a section of the
// wrong shape, a key that is not a setting of the policy, a value that is none of its setting's, a section at the wrong level. A rule of a library or
// member, or a withdrawn trust, that the policy would do without is refused for the same reason. A key with nothing written in it is left
// out, and said.
internal static class ExecutionPolicyFileCheck
{
    private const string Configuration = SettingsSchema.Root;
    private const string Environment = nameof(SdkAppOptions.Environment);
    private const string ExecutionPolicySection = nameof(SdkEnvironmentOptions.ExecutionPolicy);
    private const string PolicyPath = $"{Configuration}:{Environment}:{ExecutionPolicySection}";
    private const string Rules = nameof(SdkExecutionRuleOptions.Rules);
    private const string Mode = nameof(SdkExecutionRuleOptions.Mode);
    private const string Audit = nameof(SdkExecutionRuleOptions.Audit);

    // the values of a switch as JSON writes them: the schema's own choices, True and False, are not JSON.
    public const string SwitchValues = "true, false";

    // the keys of the platform's settings, as the options declare them.
    private static readonly string[] SettingKeys = [.. SettingsSchema.Platform.Settings.Select(setting => setting.Key)];

    private static readonly HashSet<string> Categories = new(
        SettingKeys.Select(key => key.Split('.'))
            .Where(names => names is [Environment, ExecutionPolicySection, _, ..])
            .Select(names => names[2]),
        StringComparer.OrdinalIgnoreCase);

    // every name of the policy, and the path it is written at; null for a field of a rule, which goes in any category.
    private static readonly Dictionary<string, string?> Places = PlacesOfThePolicy();

    // the names that have one place in the whole file: the policy, and the switches that go with it.
    private static readonly HashSet<string> OnePlace = new(StringComparer.OrdinalIgnoreCase)
    {
        ExecutionPolicySection, nameof(SdkEnvironmentOptions.AllowDllImports), nameof(SdkEnvironmentOptions.AllowAutomation),
    };

    private enum Kind
    {
        // nothing of the policy: not checked.
        Other,
        Object,
        Mode,
        Audit,
        Switch,
        Names,
        Name,
        Unknown,
        UnknownInRule,
        WrongLevel,
    }

    // throws for what cannot be used and has something written in it. What is wrong and empty goes in leftOut: its path, and what is wrong with it.
    public static void Check(string path, JsonElement root, Dictionary<string, string> leftOut)
    {
        RefuseOutOfPlace(path, [], root, leftOut);
        Visit(path, [], root, leftOut);
    }

    // whether a path of the configuration is of the policy or one of its switches, where a mistake may lose a restriction.
    public static bool MayRestrict(string setting)
        => IsAt(setting, PolicyPath)
        || Same(setting, Places[nameof(SdkEnvironmentOptions.AllowDllImports)]!)
        || Same(setting, Places[nameof(SdkEnvironmentOptions.AllowAutomation)]!);

    private static bool IsAt(string setting, string path) => Same(setting, path) || setting.StartsWith(path + ":", StringComparison.OrdinalIgnoreCase);

    // nothing is written there: a null, or an object or a list with nothing in it, at any depth.
    private static bool SaysNothing(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => true,
        JsonValueKind.Object => value.EnumerateObject().All(property => SaysNothing(property.Value)),
        JsonValueKind.Array => value.EnumerateArray().All(SaysNothing),
        _ => false,
    };

    // throws for the first issue that leaves a call allowed, or a function trusted, that the file restricts. The other issues leave the policy as strict
    // as the file or stricter: a rule that allows what the rule it is under refuses, two keys of one target (the stricter applies), a grant with no effect.
    public static void RefuseLoosened(string path, IEnumerable<ExecutionPolicyIssue> issues)
    {
        foreach (var issue in issues)
        {
            // what a rule that is ignored asks: a stricter mode than the rule that applies instead, or something the settings could not read.
            var isLost = issue is not { Rule: { } rule, Parent: { } parent } || rule.Mode > parent.Mode;
            var setting = $"{PolicyPath}:{issue.Category}:{issue.List ?? Rules}:{issue.Key}";
            var refusal = issue.Kind switch
            {
                ExecutionPolicyIssueKind.BadKey when isLost && issue.List is not nameof(SdkLibraryImportsRuleOptions.TrustedLibraries)
                    => PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_RuleNamesNothing), path, setting,
                        Same(issue.Category, nameof(SdkExecutionPolicyOptions.Automation)) ? "Excel.Application" : "kernel32!Beep"),
                ExecutionPolicyIssueKind.NoTargets when isLost
                    => PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_RuleWithoutTargets), path, setting, issue.Category),
                // stricter in its mode and looser in its audit: left out as a whole, its mode with it.
                ExecutionPolicyIssueKind.LessStrict when isLost
                    => PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_RuleLessAudited), path, setting, $"{issue.Parent?.Audit}"),
                _ => null,
            };
            if (refusal is not null)
            {
                throw refusal;
            }
        }
    }

    // refuses a name of OnePlace anywhere but at its own path, at any depth of the file. A name is split at '.' as well as at ':': the configuration reads
    // no level at a '.', so a name written with one is at no path of a setting.
    private static void RefuseOutOfPlace(string path, List<string> keys, JsonElement element, Dictionary<string, string> leftOut)
    {
        if (element.ValueKind is JsonValueKind.Array)
        {
            var index = 0;
            foreach (var item in element.EnumerateArray())
            {
                RefuseOutOfPlace(path, [.. keys, $"{index++}"], item, leftOut);
            }

            return;
        }

        if (element.ValueKind is not JsonValueKind.Object)
        {
            return;
        }

        // the key of a rule names a library or a member, not a setting.
        var ruleKeys = keys is [var first, var second, var third, .., var last]
            && Same(first, Configuration) && Same(second, Environment) && Same(third, ExecutionPolicySection) && Same(last, Rules);

        foreach (var property in element.EnumerateObject())
        {
            List<string> here = [.. keys];
            foreach (var segment in ruleKeys ? [property.Name] : property.Name.Split(':'))
            {
                here.Add(segment);
                if (!ruleKeys && segment.Split('.').FirstOrDefault(OnePlace.Contains) is { } name
                    && !(Same(segment, name) && here is [var root, var section, _] && Same(root, Configuration) && Same(section, Environment)))
                {
                    var setting = string.Join(':', here);
                    var refusal = PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_WrongLevel), path, setting, Places[name]!);
                    if (!SaysNothing(property.Value))
                    {
                        throw refusal;
                    }

                    leftOut.TryAdd(setting, refusal.Message);
                }
            }

            RefuseOutOfPlace(path, here, property.Value, leftOut);
        }
    }

    private static void Visit(string path, List<string> keys, JsonElement element, Dictionary<string, string> leftOut)
    {
        foreach (var property in element.EnumerateObject())
        {
            // a ':' in a name is a level of the configuration, in the key of a rule too: a key can't be the path of a file on a drive.
            var segments = property.Name.Split(':');
            List<string> here = [.. keys];
            var kind = Kind.Other;
            var isPassed = true;
            for (var index = 0; index < segments.Length && isPassed; index++)
            {
                here.Add(segments[index]);
                kind = KindOf(here);
                // a level a name passes through holds what follows it: it has to be one that takes an object, or a list given by its indexes.
                isPassed = index == segments.Length - 1 || kind is Kind.Other or Kind.Object or Kind.Names;
            }

            var value = property.Value;
            switch (kind)
            {
                case var _ when !isPassed:
                    RefuseOrLeaveOut(path, here, kind, value, leftOut);
                    break;
                case Kind.Other:
                    if (value.ValueKind is JsonValueKind.Object)
                    {
                        Visit(path, here, value, leftOut);
                    }

                    break;
                case Kind.Object when value.ValueKind is JsonValueKind.Object:
                    if (here is [.., var parent, _] && Same(parent, Rules) && !value.EnumerateObject().Any())
                    {
                        var rule = string.Join(':', here);
                        leftOut.TryAdd(rule, PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_RuleSetsNothing), path, rule).Message);
                    }

                    Visit(path, here, value, leftOut);
                    break;
                case Kind.Mode when IsNameOf<ExecutionPolicyMode>(value):
                case Kind.Audit when IsNameOf<ExecutionAuditLevel>(value):
                case Kind.Switch when value.ValueKind is JsonValueKind.True or JsonValueKind.False
                    || value.ValueKind is JsonValueKind.String && bool.TryParse(value.GetString(), out _):
                case Kind.Names when value.ValueKind is JsonValueKind.Array && value.EnumerateArray().All(item => item.ValueKind is JsonValueKind.String):
                case Kind.Name when value.ValueKind is JsonValueKind.String:
                    break;
                default:
                    RefuseOrLeaveOut(path, here, kind, value, leftOut);
                    break;
            }
        }
    }

    // what the setting at a path of the configuration takes.
    private static Kind KindOf(List<string> keys)
    {
        var levels = keys.Count - 1;
        var name = keys[^1];
        var above = keys.Take(levels).All(key => Same(key, Configuration) || Same(key, Environment));
        if (levels < 3 || !Same(keys[0], Configuration) || !Same(keys[1], Environment) || !Same(keys[2], ExecutionPolicySection))
        {
            if (keys is [var first] && Same(first, Configuration)
                || keys is [var root, var second] && Same(root, Configuration) && Same(second, Environment))
            {
                return Kind.Object;
            }

            if (keys is [var top, var section, _] && Same(top, Configuration) && Same(section, Environment))
            {
                if (Same(name, ExecutionPolicySection))
                {
                    return Kind.Object;
                }

                if (Same(name, nameof(SdkEnvironmentOptions.AllowDllImports)) || Same(name, nameof(SdkEnvironmentOptions.AllowAutomation)))
                {
                    return Kind.Switch;
                }
            }

            // Environment is a category's name and the settings section's: it is taken for the category only directly under the section, and elsewhere
            // what it holds is checked.
            var isSectionName = Same(name, Environment) && !(keys is [var head, var parent, _] && Same(head, Configuration) && Same(parent, Environment));
            return above && !isSectionName && Places.ContainsKey(name) && !IsSetting(keys) ? Kind.WrongLevel : Kind.Other;
        }

        // under the policy: a category, its fields, then any number of rules and their fields.
        if (levels == 3)
        {
            return Categories.Contains(name) ? Kind.Object : Kind.Unknown;
        }

        var libraryImports = Same(keys[3], nameof(SdkExecutionPolicyOptions.LibraryImports));
        var at = 4;
        var inRule = false;
        while (at < keys.Count)
        {
            var field = keys[at];
            // rules go one level under a category: a rule has none of its own.
            if (Same(field, Rules) && !inRule)
            {
                if (at == keys.Count - 1)
                {
                    return Kind.Object;
                }

                // the rule's key, then its fields.
                if (at + 1 == keys.Count - 1)
                {
                    return Kind.Object;
                }

                inRule = true;
                at += 2;
                continue;
            }

            if (at == keys.Count - 1)
            {
                if (Same(field, Mode))
                {
                    return Kind.Mode;
                }

                if (Same(field, Audit))
                {
                    return Kind.Audit;
                }

                if (!inRule && libraryImports && IsGrantList(field))
                {
                    return Kind.Names;
                }

                return inRule ? Kind.UnknownInRule : Kind.Unknown;
            }

            // an item of a list, written by its index.
            if (!inRule && libraryImports && IsGrantList(field) && at == keys.Count - 2 && int.TryParse(keys[^1], out _))
            {
                return Kind.Name;
            }

            return inRule ? Kind.UnknownInRule : Kind.Unknown;
        }

        return Kind.Unknown;
    }

    private static Dictionary<string, string?> PlacesOfThePolicy()
    {
        var places = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            [ExecutionPolicySection] = PolicyPath,
            [nameof(SdkEnvironmentOptions.AllowDllImports)] = $"{Configuration}:{Environment}:{nameof(SdkEnvironmentOptions.AllowDllImports)}",
            [nameof(SdkEnvironmentOptions.AllowAutomation)] = $"{Configuration}:{Environment}:{nameof(SdkEnvironmentOptions.AllowAutomation)}",
            [Rules] = null,
        };

        foreach (var key in SettingKeys)
        {
            if (key.Split('.') is [Environment, ExecutionPolicySection, var category, var field])
            {
                places[category] = $"{PolicyPath}:{category}";
                // a list of grants has one category; Mode and Audit are in every one.
                places[field] = IsGrantList(field) ? $"{PolicyPath}:{category}:{field}" : null;
            }
        }

        return places;
    }

    // whether a path is a setting of the platform, or a section of them.
    private static bool IsSetting(List<string> keys)
    {
        if (keys.Count < 2 || !Same(keys[0], Configuration))
        {
            return false;
        }

        var path = string.Join('.', keys.Skip(1));
        return SettingKeys.Any(key => Same(key, path) || key.StartsWith(path + ".", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsGrantList(string name)
        => Same(name, nameof(SdkLibraryImportsRuleOptions.TrustedLibraries)) || Same(name, nameof(SdkLibraryImportsRuleOptions.UntrustedFunctions));

    private static bool Same(string name, string other) => string.Equals(name, other, StringComparison.OrdinalIgnoreCase);

    // a name of the enumeration, which the binder also reads as a number: a number is refused.
    private static bool IsNameOf<TEnum>(JsonElement value) where TEnum : struct, Enum
        => value.ValueKind is JsonValueKind.String && Enum.GetNames<TEnum>().Contains(value.GetString(), StringComparer.OrdinalIgnoreCase);

    private static void RefuseOrLeaveOut(string path, List<string> keys, Kind kind, JsonElement value, Dictionary<string, string> leftOut)
    {
        var refusal = Refusal(path, keys, kind, value);
        var setting = string.Join(':', keys);
        // the sections the policy is in are not the policy: it is refused by its name wherever it is written in them.
        if (SaysNothing(value) || keys.Count < 3 && kind is Kind.Object)
        {
            leftOut.TryAdd(setting, refusal.Message);
        }
        else
        {
            throw refusal;
        }
    }

    private static InvalidDataException Refusal(string path, List<string> keys, Kind kind, JsonElement value)
    {
        // a name under a list of names, as in "TrustedLibraries:kernel32:Mode": the list is what is wrong, written as an object.
        if (kind is Kind.Unknown && keys is [.., var list, var item] && IsGrantList(list))
        {
            return PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_NotAList), path, string.Join(':', keys.SkipLast(1)), $"{{ \"{item}\": ... }}");
        }

        var setting = string.Join(':', keys);
        // the value as the file writes it, on one line.
        var written = string.Join(' ', value.GetRawText().Split('\n').Select(line => line.Trim()));
        return kind switch
        {
            Kind.Mode => PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_UnknownValue), path, setting, written,
                string.Join(", ", Enum.GetNames<ExecutionPolicyMode>())),
            Kind.Audit => PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_UnknownValue), path, setting, written,
                string.Join(", ", Enum.GetNames<ExecutionAuditLevel>())),
            Kind.Switch => PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_UnknownValue), path, setting, written, SwitchValues),
            Kind.Names or Kind.Name => PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_NotAList), path, setting, written),
            Kind.WrongLevel => Places[keys[^1]] is { } place
                ? PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_WrongLevel), path, setting, place)
                : PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_FieldWrongLevel), path, setting, PolicyPath),
            Kind.Unknown => PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_UnknownKey), path, setting),
            // what follows the drive of a path, or a folder: a library is named by its file.
            Kind.UnknownInRule when keys[^1].Contains('\\') || keys[^1].Contains('/')
                => PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_RuleNamesNothing), path, setting, "kernel32!Beep"),
            Kind.UnknownInRule => PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_UnknownRuleField), path, setting),
            _ => PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_NotAnObject), path, setting, written),
        };
    }
}
