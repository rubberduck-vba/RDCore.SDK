using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.FileProviders;
using RDCore.SDK.Runtime;
using System.IO.Abstractions;

namespace RDCore.SDK.Server.Configuration;

/// <summary>
/// Adds the platform's own settings file, <c>platform-settings.json</c> at the platform root (<see cref="Platform.IPlatformEnvironment.SettingsPath"/>), to
/// the configuration of a platform application: what every component of one platform is deployed with.
/// </summary>
/// <remarks>
/// <para>
/// The file has the shape of an application's <c>appsettings.json</c>: its settings are under <see cref="SettingsSchema.Root"/>, at the same paths. It is read
/// twice, at two places of the configuration:
/// </para>
/// <list type="bullet">
/// <item><description>first, below every other source: its settings are the defaults every component shares, which a component's own
/// <c>appsettings.json</c>, a user's settings, a workspace's, the environment and the command line set otherwise;</description></item>
/// <item><description>last, above every other source: a setting only the platform sets (<see cref="SettingReach.Platform"/>) is the file's, or its default
/// when the file does not say it, whatever any other source says of it.</description></item>
/// </list>
/// <para>
/// A file that is not there sets nothing: every setting only the platform sets is then its default. A process started from a build folder has no platform
/// root, and so no file. A file that is there and can't be read, or whose execution policy can't be used, is refused as a whole, for the reasons
/// <see cref="SdkExecutionPolicyOptions.ReadFrom"/> refuses one: it sets nothing either, <see cref="RefusalIn"/> says why, and no code runs
/// (<see cref="Runtime.ExecutionPolicy.RefusedSettings"/>). Any other setting whose value can't be used keeps its default, is logged as a warning, and the
/// rest of the file applies.
/// </para>
/// <para>
/// A component reads the file when it starts, and not again: a change takes effect the next time each component starts. Configuration sources that are
/// loaded again (<see cref="IConfigurationRoot.Reload"/>) keep what was read then, whatever became of the file.
/// </para>
/// </remarks>
public static class PlatformSettingsConfiguration
{
    /// <summary>
    /// Adds the platform's settings file to a configuration: below its other sources, and above them for the settings only the platform sets.
    /// </summary>
    /// <remarks>
    /// Add it after the sources whose values it is to override: a source added to the end of the configuration after it is above it, for the settings only
    /// the platform sets as well. The user's settings (<see cref="UserSettingsConfiguration.AddUserSettings"/>), wherever they are
    /// added, never set a setting only the platform sets (<see cref="SettingDescriptor.IsSettable"/>).
    /// </remarks>
    /// <param name="builder">The configuration.</param>
    /// <param name="path">The path of the file (<see cref="Platform.IPlatformEnvironment.SettingsPath"/>). A relative path is resolved from the base path of
    /// the configuration, which is the application's base folder unless it was set.</param>
    /// <param name="schema">The settings of the application.</param>
    public static IConfigurationBuilder AddPlatformSettings(this IConfigurationBuilder builder, string path, SettingsSchema schema)
        => builder.AddPlatformSettingsFile(path, schema, new FileSystem(), Thread.Sleep,
            Path.IsPathRooted(path) ? null : (builder.GetFileProvider() as PhysicalFileProvider)?.Root);

    // the same, for a file system, and for what passes the time between two tries of a file that can't be read (PlatformSettingsFile.Read). A relative path
    // is resolved from basePath, or from the application's base folder where there is none.
    internal static IConfigurationBuilder AddPlatformSettingsFile(
        this IConfigurationBuilder builder, string path, SettingsSchema schema, IFileSystem fileSystem, Action<TimeSpan> wait, string? basePath = null)
    {
        if (basePath is not null && !fileSystem.Path.IsPathRooted(path))
        {
            path = fileSystem.Path.Combine(basePath, path);
        }

        // read here, once: a configuration that loads its sources again has what the file said, or its refusal, when the component started.
        IReadOnlyDictionary<string, string?> values = new Dictionary<string, string?>();
        IReadOnlyList<ExecutionPolicyIssue> leftOut = [];
        PlatformSettingsRefusal? refusal = null;
        try
        {
            if (PlatformSettingsFile.Read(path, fileSystem, schema, wait) is { } file)
            {
                (values, leftOut) = (file.Values, file.LeftOut);
            }
        }
        catch (InvalidDataException exception) when (PlatformSettingsRefusal.In(exception) is { } refused)
        {
            refusal = refused;
        }

        // below the application's own appsettings.json, the first source a value of a setting is read from.
        var deployed = builder.Sources
            .Select((candidate, index) => (Source: candidate, Index: index))
            .FirstOrDefault(candidate => candidate.Source is JsonConfigurationSource { Path: { } json }
                && json.StartsWith("appsettings", StringComparison.OrdinalIgnoreCase));
        builder.Sources.Insert(deployed.Source is null ? 0 : deployed.Index, new PlatformSettingsSource(values));
        builder.Add(new PlatformSettingsLockSource(values, leftOut, refusal, schema));
        return builder;
    }

    /// <summary>
    /// Why the platform's settings file was refused when it was added to a configuration (<see cref="AddPlatformSettings"/>).
    /// </summary>
    /// <param name="configuration">The configuration, and not a section of it.</param>
    /// <returns>The refusal; <see langword="null"/> when the file was read, is not there, or was not added.</returns>
    public static PlatformSettingsRefusal? RefusalIn(IConfiguration configuration)
        => (configuration as IConfigurationRoot)?.Providers.OfType<PlatformSettingsLockProvider>()
            .Select(provider => provider.Refusal)
            .FirstOrDefault(refusal => refusal is not null);

    // the settings of the file that were left out when it was added to a configuration, each with what is wrong with it: for the component's log.
    internal static IReadOnlyList<ExecutionPolicyIssue> LeftOutIn(IConfiguration configuration)
        => [.. (configuration as IConfigurationRoot)?.Providers.OfType<PlatformSettingsLockProvider>().SelectMany(provider => provider.LeftOut) ?? []];

    private sealed class PlatformSettingsSource(IReadOnlyDictionary<string, string?> values) : IConfigurationSource
    {
        public IConfigurationProvider Build(IConfigurationBuilder builder) => new PlatformSettingsProvider(values);
    }

    private sealed class PlatformSettingsProvider(IReadOnlyDictionary<string, string?> values) : ConfigurationProvider
    {
        public override void Load() => Data = new Dictionary<string, string?>(values, StringComparer.OrdinalIgnoreCase);
    }

    private sealed class PlatformSettingsLockSource(
        IReadOnlyDictionary<string, string?> values, IReadOnlyList<ExecutionPolicyIssue> leftOut, PlatformSettingsRefusal? refusal, SettingsSchema schema)
        : IConfigurationSource
    {
        public IConfigurationProvider Build(IConfigurationBuilder builder) => new PlatformSettingsLockProvider(values, leftOut, refusal, schema);
    }

    // answers for every path of a setting only the platform sets, and for nothing else: the file's value, or else the setting's default. A configuration that
    // answers no value at all binds the setting to none, which is not its default.
    private sealed class PlatformSettingsLockProvider(
        IReadOnlyDictionary<string, string?> values, IReadOnlyList<ExecutionPolicyIssue> leftOut, PlatformSettingsRefusal? refusal, SettingsSchema schema)
        : ConfigurationProvider
    {
        public PlatformSettingsRefusal? Refusal { get; } = refusal;

        public IReadOnlyList<ExecutionPolicyIssue> LeftOut { get; } = leftOut;

        private readonly Dictionary<string, string?> _defaults = schema.Settings
            .Where(setting => setting.Reach == SettingReach.Platform)
            .ToDictionary(SettingsSchema.ConfigurationPathOf, setting => setting.Default, StringComparer.OrdinalIgnoreCase);

        public override void Load()
            => Data = values.Where(pair => IsLocked(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);

        public override bool TryGet(string key, out string? value)
        {
            if (!IsLocked(key))
            {
                value = null;
                return false;
            }

            if (!Data.TryGetValue(key, out value))
            {
                _defaults.TryGetValue(key, out value);
            }

            return true;
        }

        // the items of a list only the platform sets are the file's: an item another source adds is not one of them.
        public override IEnumerable<string> GetChildKeys(IEnumerable<string> earlierKeys, string? parentPath)
            => base.GetChildKeys(parentPath is not null && IsLocked(parentPath) ? [] : earlierKeys, parentPath);

        private bool IsLocked(string path)
            => _defaults.Keys.Any(locked => path.Equals(locked, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(locked + ConfigurationPath.KeyDelimiter, StringComparison.OrdinalIgnoreCase));
    }
}
