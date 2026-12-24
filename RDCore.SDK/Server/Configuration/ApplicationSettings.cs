using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using RDCore.SDK.Platform;

namespace RDCore.SDK.Server.Configuration;

/// <summary>
/// The configuration a platform application reads its settings from, with its layers in the order <see cref="AppHost{TApp}"/> has them.
/// </summary>
public static class ApplicationSettingsConfiguration
{
    /// <summary>
    /// Reads the configuration of this process as a platform application, for a process that has no <see cref="AppHost{TApp}"/>, such as a program that
    /// <c>rdc build</c> wrote.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A setting is the one of the last of these layers that says it:
    /// </para>
    /// <list type="number">
    /// <item><description>the environment variables that begin with <c>DOTNET_</c>, without that prefix;</description></item>
    /// <item><description>the platform's settings file (<see cref="IPlatformEnvironment.SettingsPath"/>);</description></item>
    /// <item><description><c>appsettings.json</c>, then <c>appsettings.&lt;environment&gt;.json</c>, in the folder of the application
    /// (<see cref="AppContext.BaseDirectory"/>). The environment is <c>DOTNET_ENVIRONMENT</c>'s, or <c>Production</c> when that is not
    /// set;</description></item>
    /// <item><description>the user's settings (<see cref="UserSettingsStore"/>);</description></item>
    /// <item><description><c>&lt;application&gt;.settings.json</c>, then <c>&lt;application&gt;.settings.&lt;environment&gt;.json</c>, in the same folder as
    /// <c>appsettings.json</c>. The application is <c>DOTNET_APPLICATIONNAME</c>'s, or the name of the process's entry assembly;</description></item>
    /// <item><description>the .NET user secrets of the application, when the environment is <c>Development</c>;</description></item>
    /// <item><description>the environment variables, such as <c>Configuration__Server__TraceLevel</c>;</description></item>
    /// <item><description>the platform's settings file again, for the settings only the platform sets (<see cref="SettingReach.Platform"/>): the file's
    /// value, or the setting's default.</description></item>
    /// </list>
    /// <para>
    /// The user's settings are an exception to that order: a value the user cannot set is not read from them, and their lists are added to the ones below
    /// (<see cref="UserSettingsConfiguration.AddUserSettings"/>).
    /// </para>
    /// <para>
    /// The command line and the settings of a workspace are not among them: a caller that has either adds it to a configuration of its own
    /// (<see cref="WorkspaceSettingsConfiguration.AddWorkspaceSettings"/>).
    /// </para>
    /// <para>
    /// The files are read when this is called, and are not watched. A file that is not there sets nothing, and neither does a user's file that cannot be read,
    /// or a platform's file that is refused, which <see cref="PlatformSettingsConfiguration.RefusalIn"/> says. Name the platform root first
    /// (<see cref="PlatformEnvironment.ApplyRoot"/>) in a process that is not given one.
    /// </para>
    /// </remarks>
    /// <param name="schema">The settings of the application: <see cref="SettingsSchema.Platform"/> for one with none of its own.</param>
    /// <returns>The configuration. The platform's settings are under <see cref="SettingsSchema.Root"/>.</returns>
    /// <exception cref="InvalidDataException">One of the application's files, or its user secrets, is not valid JSON: the message names the file.</exception>
    /// <exception cref="IOException">One of those files cannot be opened, for example because another process has it locked: the message names the file.</exception>
    /// <exception cref="UnauthorizedAccessException">The process is not allowed to read one of those files: the message names the file.</exception>
    /// <exception cref="PlatformRootNotGivenException">The process was given no platform root.</exception>
    public static IConfigurationRoot Read(SettingsSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);

        // the arguments are above the environment, which could otherwise turn the watching of the files back on.
        return CreateHostBuilder(schema, ["--hostBuilder:reloadConfigOnChange=false"]).Configuration;
    }

    // the generic host's builder with the layers of the platform and of the user added to its own: the one place that orders them, for AppHost, which builds a
    // host from it, and for Read, which takes only its configuration. The arguments are the generic host's own, never a platform application's command line.
    internal static HostApplicationBuilder CreateHostBuilder(SettingsSchema schema, string[]? hostArguments = null)
    {
        // the deployed files are the ones in the application's own folder, wherever the process was started from: the generic host's default is the working
        // directory. The builder has them already, and the environment above them. They are not added again: added after the environment, they would say what a
        // Configuration__ variable is meant to override.
        // the files that set no handler of their own, the application's and its user secrets, say in one line which of them cannot be loaded. The handler is
        // set before the builder is made, which loads them as it adds them.
        var configuration = new ConfigurationManager();
        configuration.SetFileLoadExceptionHandler(SettingsFileFailure.Refuse);
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = hostArguments,
            Configuration = configuration,
            ContentRootPath = AppContext.BaseDirectory,
        });

        // the platform's file goes below all of them, and above all of them for the settings only the platform sets; the user's, right after appsettings.
        builder.Configuration.AddPlatformSettings(PlatformEnvironment.Default.SettingsPath, schema);
        builder.Configuration.AddUserSettings(UserSettingsStore.PathIn(PlatformEnvironment.Default), schema);
        return builder;
    }
}
