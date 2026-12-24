using System.Globalization;
using System.Text.Json.Serialization;

namespace RDCore.SDK.Server.Configuration;

/// <summary>
/// Why the platform's settings file (<see cref="Platform.IPlatformEnvironment.SettingsPath"/>) was refused: it is there, and it can't be opened, is not JSON,
/// or says something of the execution policy that can't be used. No part of a refused file is applied, and no code runs
/// (<see cref="Runtime.ExecutionPolicy.RefusedSettings"/>).
/// </summary>
/// <remarks>
/// A component reads the file once, when it starts: it stays refused, or read, until the component ends, whatever becomes of the file.
/// </remarks>
public sealed record class PlatformSettingsRefusal
{
    private const string Marker = "RDCore.PlatformSettings";

    [JsonConstructor]
    private PlatformSettingsRefusal()
    {
    }

    // the resource of the reason, and what is written in it: the text is made when it is asked for, in the language the component has then.
    [JsonInclude]
    internal string Reason { get; init; } = nameof(Exceptions.SettingsFile_NotLoaded);

    [JsonInclude]
    internal string[] Arguments { get; init; } = [string.Empty];

    /// <summary>
    /// The text for the user, in the language of the user interface (<see cref="CultureInfo.CurrentUICulture"/>): the file, what is wrong with it, and that no
    /// code runs until it is corrected.
    /// </summary>
    [JsonIgnore]
    public string Message => string.Format(Exceptions.SettingsFile_NoCodeRuns, Text);

    /// <summary>
    /// The text of <see cref="Message"/>.
    /// </summary>
    public override string ToString() => Message;

    private string Text => string.Format(Exceptions.ResourceManager.GetString(Reason, Exceptions.Culture)!, (object[])Arguments);

    // the exception a reader of the file throws for a reason, which says what is wrong and not what follows from it: that is its caller's to say.
    internal static InvalidDataException Of(string reason, params string[] arguments) => Of(null, reason, arguments);

    internal static InvalidDataException Of(Exception? inner, string reason, params string[] arguments)
    {
        var refusal = new PlatformSettingsRefusal { Reason = reason, Arguments = arguments };
        return new(refusal.Text, inner) { Data = { [Marker] = refusal } };
    }

    // the refusal an exception carries; null for an exception that is not one of a settings file refused.
    internal static PlatformSettingsRefusal? In(Exception exception) => exception.Data[Marker] as PlatformSettingsRefusal;
}
