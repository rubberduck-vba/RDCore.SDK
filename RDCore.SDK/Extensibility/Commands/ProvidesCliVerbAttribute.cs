using System.Globalization;
using System.Reflection;
using System.Resources;

namespace RDCore.SDK.Extensibility.Commands;

/// <summary>
/// Where the platform that runs an extension's verb gets its workspace from.
/// </summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<CliVerbWorkspace>))]
public enum CliVerbWorkspace
{
    /// <summary>
    /// The workspace is the folder <c>rdc</c> runs in: the platform is brought up with it loaded, and the verb is given its arguments as they are written.
    /// </summary>
    CurrentFolder,

    /// <summary>
    /// The verb's first argument is the path of the workspace it acts on: <c>rdc test &lt;workspace&gt;</c>. The platform is brought up with that workspace
    /// loaded, and the verb is given every argument, the workspace's included.
    /// </summary>
    FirstArgument,
}

/// <summary>
/// A verb an extension contributes to <c>rdc</c>, as its assembly declares it (<see cref="ProvidesCliVerbAttribute{TVerb}"/>).
/// </summary>
public interface IProvidedCliVerb
{
    /// <summary>
    /// The verb, as it is written on the command line: <c>test</c>.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// The other spellings of the verb.
    /// </summary>
    string[] Aliases { get; }

    /// <summary>
    /// The base name of the resources of <see cref="VerbType"/>'s assembly that hold the verb's summary, under the verb's <see cref="Name"/>, in each
    /// language of the platform: <c>RDCore.UnitTesting.Resources.Verbs</c>.
    /// </summary>
    string Summaries { get; }

    /// <summary>
    /// Where the platform that runs the verb gets its workspace from.
    /// </summary>
    CliVerbWorkspace Workspace { get; }

    /// <summary>
    /// The type that runs the verb in the extension's process: an <see cref="ICliVerb"/>.
    /// </summary>
    Type VerbType { get; }
}

/// <summary>
/// Declares a verb the extension contributes to <c>rdc</c>, which <typeparamref name="TVerb"/> runs in the extension's process:
/// <c>[assembly: ProvidesCliVerb&lt;TestVerb&gt;("test", "RDCore.UnitTesting.Resources.Verbs", Workspace = CliVerbWorkspace.FirstArgument)]</c>.
/// </summary>
/// <remarks>
/// <para>
/// <c>rdc describe-ext</c> writes the verbs an assembly declares into its extension's manifest (<see cref="ExtensionInfo.Verbs"/>), and <c>rdc</c> offers
/// them beside its own: <c>rdc test &lt;workspace&gt;</c> brings the platform up, has the language server ask the extension to run the verb
/// (<see cref="Platform.Commands.CliVerbRequests.Execute"/>), writes what the verb writes, and ends with the verb's exit code. A verb of <c>rdc</c>'s own
/// of the same name is the one that runs.
/// </para>
/// <para>
/// An extension that declares a verb also declares the <c>CliCommand</c> platform capability.
/// </para>
/// </remarks>
/// <typeparam name="TVerb">The type that runs the verb, made in the extension's process with the services of its connection.</typeparam>
/// <param name="name">The verb, as it is written on the command line.</param>
/// <param name="summaries">The base name of the resources that hold the verb's summary, under <paramref name="name"/>.</param>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class ProvidesCliVerbAttribute<TVerb>(string name, string summaries) : Attribute, IProvidedCliVerb
    where TVerb : class, ICliVerb
{
    /// <inheritdoc/>
    public string Name { get; } = name;

    /// <inheritdoc/>
    public string[] Aliases { get; init; } = [];

    /// <inheritdoc/>
    public string Summaries { get; } = summaries;

    /// <inheritdoc/>
    public CliVerbWorkspace Workspace { get; init; }

    /// <inheritdoc/>
    public Type VerbType => typeof(TVerb);
}

/// <summary>
/// The verbs an extension's assembly declares (<see cref="ProvidesCliVerbAttribute{TVerb}"/>).
/// </summary>
public static class ProvidedCliVerbs
{
    /// <summary>
    /// The verbs <paramref name="assembly"/> declares, as its manifest describes them: each with its summary in every language of the platform, as its
    /// resources give it in that language.
    /// </summary>
    /// <param name="assembly">The extension's assembly.</param>
    /// <returns>The verbs, in the order they are declared.</returns>
    /// <exception cref="InvalidOperationException">
    /// Two verbs of the assembly have the same name or alias, which a command line could not tell apart.
    /// </exception>
    /// <exception cref="MissingManifestResourceException">
    /// The assembly of a verb's type has no resources of its <see cref="IProvidedCliVerb.Summaries"/>.
    /// </exception>
    public static IReadOnlyList<ExtensionVerb> Reflect(Assembly assembly)
    {
        var verbs = new List<ExtensionVerb>();
        foreach (var provided in Of(assembly))
        {
            if (provided.Aliases.Prepend(provided.Name).FirstOrDefault(spelling => verbs.Any(verb => verb.IsCalled(spelling))) is { } twice)
            {
                throw new InvalidOperationException($"The verb '{twice}' is provided twice.");
            }

            var resources = new ResourceManager(provided.Summaries, provided.VerbType.Assembly);
            verbs.Add(new ExtensionVerb
            {
                Name = provided.Name,
                Aliases = provided.Aliases,
                Workspace = provided.Workspace,
                Summaries = Server.Configuration.SettingsSchema.Languages
                    .Select(language => (Language: language, Text: resources.GetString(provided.Name, CultureInfo.GetCultureInfo(language))))
                    .Where(summary => summary.Text is not null)
                    .ToDictionary(summary => summary.Language, summary => summary.Text!),
            });
        }

        return verbs;
    }

    /// <summary>
    /// The declarations of the verbs <paramref name="assembly"/> provides, with the types that run them: what an extension's process registers.
    /// </summary>
    /// <param name="assembly">The extension's assembly.</param>
    /// <returns>The declarations, in the order they are declared.</returns>
    public static IReadOnlyList<IProvidedCliVerb> Of(Assembly assembly) => [.. assembly.GetCustomAttributes().OfType<IProvidedCliVerb>()];
}
