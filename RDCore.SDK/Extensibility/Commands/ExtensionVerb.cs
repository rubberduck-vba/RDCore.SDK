using RDCore.SDK.Platform.Commands;
using System.Globalization;

namespace RDCore.SDK.Extensibility.Commands;

/// <summary>
/// A verb an extension contributes to <c>rdc</c>, as its manifest describes it (<see cref="ExtensionInfo.Verbs"/>): what <c>rdc</c> needs to offer it, and
/// to bring the platform up to run it, without loading the extension.
/// </summary>
public sealed record class ExtensionVerb
{
    /// <summary>
    /// The verb, as it is written on the command line: <c>test</c>.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// The other spellings of the verb.
    /// </summary>
    public string[] Aliases { get; init; } = [];

    /// <summary>
    /// What the verb does, in a sentence, by language (<c>en</c>, <c>fr</c>): each language the extension's resources describe it in.
    /// </summary>
    public Dictionary<string, string> Summaries { get; init; } = [];

    /// <summary>
    /// Where the platform that runs the verb gets its workspace from.
    /// </summary>
    public CliVerbWorkspace Workspace { get; init; }

    /// <summary>
    /// Whether the verb is written <paramref name="spelling"/>: its name, or one of its aliases, in any case.
    /// </summary>
    /// <param name="spelling">The verb as it is written.</param>
    /// <returns><see langword="true"/> when the spelling is the verb's.</returns>
    public bool IsCalled(string spelling)
        => string.Equals(Name, spelling, StringComparison.OrdinalIgnoreCase) || Aliases.Contains(spelling, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The verb as a platform application describes its verbs, with its summary in the language of <paramref name="culture"/>: in its parent language when
    /// the manifest has none in its own, then in English, then none.
    /// </summary>
    /// <param name="culture">The language of the summary.</param>
    /// <returns>The verb's descriptor; it has no forms, since <c>rdc</c> passes the verb's arguments as they are written.</returns>
    public VerbDescriptor Describe(CultureInfo culture)
    {
        var summary = LanguagesOf(culture).Select(language => Summaries.GetValueOrDefault(language)).FirstOrDefault(found => found is not null);
        return new VerbDescriptor { Name = Name, Aliases = Aliases, Summary = summary ?? string.Empty };

        static IEnumerable<string> LanguagesOf(CultureInfo culture)
        {
            for (var language = culture; !language.Equals(CultureInfo.InvariantCulture); language = language.Parent)
            {
                yield return language.Name;
            }

            yield return "en";
        }
    }
}

/// <summary>
/// Runs a verb an extension contributes to <c>rdc</c> (<see cref="ProvidesCliVerbAttribute{TVerb}"/>), in the extension's process: made with the services of
/// the extension's connection to the language server, so that it can ask the platform what it needs (a run session, <c>rdcore/run/open</c>).
/// </summary>
public interface ICliVerb
{
    /// <summary>
    /// Runs the verb.
    /// </summary>
    /// <param name="run">The verb's arguments, and where it writes.</param>
    /// <param name="token">Cancelled when the command line that runs the verb is interrupted: the verb stops, and its exit code is not read.</param>
    /// <returns>The verb's exit code, which <c>rdc</c> ends with: <c>0</c> for a verb that did what it was asked.</returns>
    Task<int> ExecuteAsync(CliVerbRun run, CancellationToken token);
}

/// <summary>
/// One run of an extension's verb: its arguments, and the writers of what it says, which <c>rdc</c> writes to its standard output and error as they come.
/// </summary>
/// <remarks>
/// The modules of the workspace are the language server's: a verb asks for them (<see cref="WorkspaceModulesParams"/>).
/// </remarks>
/// <param name="Arguments">The arguments after the verb, as they were written on the command line.</param>
/// <param name="Out">What the verb writes to standard output.</param>
/// <param name="Error">What the verb writes to standard error.</param>
public sealed record class CliVerbRun(IReadOnlyList<string> Arguments, TextWriter Out, TextWriter Error)
{
    /// <summary>
    /// The full path of the workspace folder the platform was brought up with.
    /// </summary>
    public string Workspace { get; init; } = string.Empty;

    /// <summary>
    /// The full path of the folder <c>rdc</c> was run in, which a relative path among <see cref="Arguments"/> is relative to.
    /// </summary>
    public string WorkingFolder { get; init; } = string.Empty;
}
