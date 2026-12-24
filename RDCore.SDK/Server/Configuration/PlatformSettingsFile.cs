using System.Globalization;
using System.IO.Abstractions;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using RDCore.SDK.Runtime;

namespace RDCore.SDK.Server.Configuration;

// the platform's settings file, read strictly. A file that can't be opened or is not JSON is refused with its name and what is wrong
// (PlatformSettingsRefusal), and so is one that says something of the execution policy that would be lost with a restriction in it. Any other setting that
// can't be used is left out, and said (Content.LeftOut). The one reader of the file, for every component (AddPlatformSettings) and for a program that runs
// without one (SdkExecutionPolicyOptions.ReadFrom).
internal static class PlatformSettingsFile
{
    // how often a file that can't be read is tried, and how long it is left between two tries: 0.4 s at most, for a program that is saving it to be done.
    public const int Attempts = 5;
    public static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);

    // what the file says: its values by their path in the configuration, its execution policy, the settings that were left out of both, and what is wrong
    // with the rules of the policy that makes it no less strict.
    public sealed record class Content(
        IReadOnlyDictionary<string, string?> Values, ExecutionPolicy Policy, IReadOnlyList<ExecutionPolicyIssue> LeftOut,
        IReadOnlyList<ExecutionPolicyIssue> Issues);

    // null for a file that is not there. A relative path is resolved from the application's base folder. wait is what passes the time between two tries.
    public static Content? Read(string path, IFileSystem fileSystem, SettingsSchema schema, Action<TimeSpan> wait)
    {
        path = fileSystem.Path.IsPathRooted(path) ? path : fileSystem.Path.Combine(AppContext.BaseDirectory, path);
        using var document = Open(path, fileSystem, wait);
        if (document is null)
        {
            return null;
        }

        // what is wrong with each setting that is left out, by its path.
        var leftOut = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        ExecutionPolicyFileCheck.Check(path, document.RootElement, leftOut);

        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var twice = new List<string>();
        Flatten(document.RootElement, null, values, twice);
        LeaveOutDuplicates(path, twice, schema, leftOut);
        LeaveOutWrongKinds(path, values, schema, leftOut);
        foreach (var setting in leftOut.Keys)
        {
            Remove(values, setting, schema);
        }

        var environment = new ConfigurationBuilder().AddInMemoryCollection(values).Build().GetSection($"{SettingsSchema.Root}:Environment");
        var options = new SdkExecutionPolicyOptions();
        environment.GetSection(nameof(SdkEnvironmentOptions.ExecutionPolicy)).Bind(options);
        var policy = options.ToPolicy(out var issues).Allowing(
            environment.GetValue(nameof(SdkEnvironmentOptions.AllowDllImports), true),
            environment.GetValue(nameof(SdkEnvironmentOptions.AllowAutomation), true));
        ExecutionPolicyFileCheck.RefuseLoosened(path, issues);
        return new(values, policy, [.. leftOut.Select(setting => ExecutionPolicyIssue.OfSetting(setting.Key, setting.Value))], issues);
    }

    // the file's document. A program that saves the file may hold it, or have written none or half of it, for a moment: what can't be read is tried again.
    private static JsonDocument? Open(string path, IFileSystem fileSystem, Action<TimeSpan> wait)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return Parse(path, BytesOf(path, fileSystem));
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                // one that was there a moment ago may be being replaced.
                if (attempt is 1 or Attempts)
                {
                    return null;
                }
            }
            catch (InvalidDataException) when (attempt < Attempts)
            {
            }

            wait(Pause);
        }
    }

    // opened and not asked about first: File.Exists is false for a file in a folder that may not be read, too. Shared with a program that writes it, as the
    // configuration's own file sources open theirs.
    private static byte[] BytesOf(string path, IFileSystem fileSystem)
    {
        try
        {
            using var stream = fileSystem.FileStream.New(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var content = new MemoryStream();
            stream.CopyTo(content);
            return content.ToArray();
        }
        catch (Exception exception) when (exception is not (FileNotFoundException or DirectoryNotFoundException))
        {
            throw PlatformSettingsRefusal.Of(exception, nameof(Exceptions.SettingsFile_CannotOpen), path);
        }
    }

    // the options the JSON configuration provider parses a file with: what it loads, this loads.
    private static readonly JsonDocumentOptions Options = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    // the document of the file's content; path names the file in what is thrown.
    private static JsonDocument Parse(string path, byte[] content)
    {
        // the encoding the provider reads the file in: UTF-8, or what a byte order mark says.
        using var reader = new StreamReader(new MemoryStream(content, writable: false));
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(reader.ReadToEnd(), Options);
        }
        catch (JsonException exception)
        {
            throw exception.LineNumber is { } line
                ? PlatformSettingsRefusal.Of(exception, nameof(Exceptions.SettingsFile_NotJsonAtLine), path, $"{line + 1}")
                : PlatformSettingsRefusal.Of(exception, nameof(Exceptions.SettingsFile_NotJson), path);
        }

        if (document.RootElement.ValueKind is not JsonValueKind.Object)
        {
            document.Dispose();
            throw PlatformSettingsRefusal.Of(nameof(Exceptions.SettingsFile_NotAnObject), path);
        }

        return document;
    }

    // the values by the path the configuration gives them (their keys joined by ':', without regard to case), as its JSON provider has them: a number and a
    // switch as their text, an empty object as null and an empty list as an empty text. The provider loads nothing of a file that has two values at one
    // path; here the first is kept, and the path is said. Something empty doesn't count as one of the two: the other value is taken.
    private static void Flatten(JsonElement element, string? key, Dictionary<string, string?> values, List<string> twice)
    {
        var isEmpty = true;
        if (element.ValueKind is JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                isEmpty = false;
                Flatten(property.Value, key is null ? property.Name : $"{key}:{property.Name}", values, twice);
            }
        }
        else if (element.ValueKind is JsonValueKind.Array)
        {
            var index = 0;
            foreach (var item in element.EnumerateArray())
            {
                isEmpty = false;
                Flatten(item, $"{key}:{index++}", values, twice);
            }
        }

        if (!isEmpty || key is null)
        {
            return;
        }

        var text = element.ValueKind switch
        {
            JsonValueKind.Object or JsonValueKind.Null => null,
            JsonValueKind.Array => string.Empty,
            _ => element.ToString(),
        };
        if (string.IsNullOrEmpty(values.GetValueOrDefault(key)))
        {
            values[key] = text;
        }
        else if (!string.IsNullOrEmpty(text))
        {
            twice.Add(key);
        }
    }

    // a setting written twice: which of the two its author means can't be told, so that one that may restrict something refuses the file.
    private static void LeaveOutDuplicates(string path, List<string> twice, SettingsSchema schema, Dictionary<string, string> leftOut)
    {
        foreach (var key in twice)
        {
            var refusal = PlatformSettingsRefusal.Of(nameof(Exceptions.SettingsFile_DuplicateKey), path, key);
            if (ExecutionPolicyFileCheck.MayRestrict(key))
            {
                throw refusal;
            }

            leftOut.TryAdd(schema.Governing(key) is { } setting ? SettingsSchema.ConfigurationPathOf(setting) : key, refusal.Message);
        }
    }

    // a value the settings types could not be bound with, which would keep a component from starting, or a section or list written as a value, which would
    // be dropped with nothing said. A null sets nothing. A setting the schema does not have is another component's to check, and one of the execution
    // policy was checked before.
    private static void LeaveOutWrongKinds(
        string path, IReadOnlyDictionary<string, string?> values, SettingsSchema schema, Dictionary<string, string> leftOut)
    {
        foreach (var (key, value) in values)
        {
            if (ExecutionPolicyFileCheck.MayRestrict(key))
            {
                continue;
            }

            if (schema.Governing(key) is not { } setting)
            {
                if (!string.IsNullOrEmpty(value)
                    && schema.Settings.Any(other => SettingsSchema.ConfigurationPathOf(other).StartsWith(key + ":", StringComparison.OrdinalIgnoreCase)))
                {
                    leftOut.TryAdd(key, PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_NotAnObject), path, key, $"\"{value}\"").Message);
                }

                continue;
            }

            var settingPath = SettingsSchema.ConfigurationPathOf(setting);
            var isUnder = key.Length > settingPath.Length;
            var written = isUnder ? "{ ... }" : $"\"{value}\"";
            var isWrong = setting.Kind switch
            {
                // an empty list has an empty value.
                SettingValueKind.TextList or SettingValueKind.DiagnosticCodeList => !isUnder && !string.IsNullOrEmpty(value),
                SettingValueKind.Text => isUnder,
                _ => isUnder || value is not null && !IsOfItsKind(setting, value),
            };
            if (isWrong)
            {
                leftOut.TryAdd(settingPath, (setting.Kind switch
                {
                    SettingValueKind.TextList or SettingValueKind.DiagnosticCodeList
                        => PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_NotAList), path, settingPath, written),
                    SettingValueKind.Text => PlatformSettingsRefusal.Of(nameof(Exceptions.SettingsFile_NotAText), path, settingPath),
                    SettingValueKind.Integer => PlatformSettingsRefusal.Of(nameof(Exceptions.SettingsFile_NotANumber), path, settingPath, written),
                    SettingValueKind.Boolean => PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_UnknownValue), path, settingPath, written,
                        ExecutionPolicyFileCheck.SwitchValues),
                    _ => PlatformSettingsRefusal.Of(nameof(Exceptions.PolicyFile_UnknownValue), path, settingPath, written, string.Join(", ", setting.Choices)),
                }).Message);
            }
        }
    }

    // a number outside what the setting is documented to take is still a number, and so is a choice written as one: both can be bound.
    private static bool IsOfItsKind(SettingDescriptor setting, string value)
        => SettingsSchema.TryParse(setting, value, out _)
        || setting.Kind is SettingValueKind.Integer or SettingValueKind.Choice
            && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);

    // takes a setting that is left out from the values, all of it, so that its default applies. Of one that may restrict something, and of a section, only
    // what is empty goes: the rest is written beside it, and applies.
    private static void Remove(Dictionary<string, string?> values, string setting, SettingsSchema schema)
    {
        var mayRestrict = ExecutionPolicyFileCheck.MayRestrict(setting);
        var isWhole = !mayRestrict && schema.Governing(setting) is not null;
        foreach (var (key, value) in values.ToList())
        {
            var isIt = key.Equals(setting, StringComparison.OrdinalIgnoreCase);
            if ((isIt || key.StartsWith(setting + ":", StringComparison.OrdinalIgnoreCase))
                && (isWhole || isIt && !mayRestrict || string.IsNullOrEmpty(value)))
            {
                values.Remove(key);
            }
        }
    }
}
