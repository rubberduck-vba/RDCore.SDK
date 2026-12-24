using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using RDCore.SDK.Client;
using RDCore.SDK.Client.Connection;
using RDCore.SDK.Extensibility;
using RDCore.SDK.Logging;
using RDCore.SDK.Platform;
using RDCore.SDK.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Server.Auditing;
using RDCore.SDK.Server.Configuration;
using RDCore.SDK.Server.Logging;
using RDCore.SDK.Server.Services;
using RDCore.SDK.Server.Services.States;
using RDCore.SDK.Workspace;
using System.IO.Abstractions;
using System.Reflection;
using System.Text;

namespace RDCore.SDK.Server;

/// <summary>
/// A <c>RDCore.SDK</c> application host.
/// </summary>
/// <remarks>
/// 👉 This class is inherited by both <see cref="RDCorePlatformServerHost{TApp}"/> and <see cref="RDCoreLanguageClientHost{TApp}"/>
/// to encapsulate a common interface to simplify implementing any kind of SDK application.<br/>
/// </remarks>
/// <typeparam name="TApp">The type of <see cref="IRDCoreApp"/> being hosted.</typeparam>
public abstract class AppHost<TApp>() : IDisposable
    where TApp : class, IRDCoreApp
{
    private bool _disposed;
    private IHost? _host;
    private Task? _hostTask;
    private TApp? _app;

    // the workspace this host made for itself when it was given none; deleted when the host is disposed of.
    private ScratchWorkspace? _scratch;
    // set when BuildAndRunAsync's own catch swallows a fault (e.g. a startup failure before the
    // server state ever leaves Starting) - without it, RunAsync's own ExitCode is state-derived and
    // a hard fault mid-Starting is indistinguishable from "client exited before ever initializing",
    // both reading the benign StartingServerState.ExitCode of 0. A server that never started must
    // never report the same exit code as a clean shutdown.
    private Exception? _unhandledFault;
    // what the setting of the language of the user interface came to, when the configuration was read.
    private UserInterfaceLanguageSetting? _language;
    // the root folder of the workspace whose settings are a layer of the configuration; none when the command line names no folder.
    private string? _workspaceFolder;

    private static readonly Lazy<AssemblyName> _info = new(() => Assembly.GetEntryAssembly()?.GetName()!, LazyThreadSafetyMode.PublicationOnly);

    protected readonly CancellationTokenSource ProcessTokenSource = new();

    /// <summary>
    /// The built host's service provider, or <c>null</c> before <see cref="BuildAndRunAsync"/> has built the host.
    /// </summary>
    protected IServiceProvider? HostServices => _host?.Services;

    /// <summary>
    /// Gets the <see cref="AssemblyName"/> of this application.
    /// </summary>
    /// <remarks>
    /// 👉 Its numeric <c>Version</c> is the one workspace (<c>.rdproj</c>) versions are stamped with and that the language
    /// server's <c>WorkspaceService.LoadAsync</c> compares them against; the loader re-stamps a loaded project with it
    /// (see the <see cref="ProjectFile"/> copy constructor), so that check currently compares the running version with itself.<br/>
    /// 👉 The version reported in <see cref="ServerInfo"/> and <see cref="ClientInfo"/> is <see cref="AssemblyDisplayVersion"/>'s.
    /// </remarks>
    public static AssemblyName Info => _info.Value;

    public void LogIfEnabled(LogLevel logLevel, string message)
        => _app?.LogIfEnabled(logLevel, message);

    /// <summary>
    /// Gets the application's exit code.
    /// </summary>
    public virtual int ExitCode => 0;

    /// <summary>
    /// Whether the application writes to its console: its log, and what it says as it fails.
    /// </summary>
    /// <remarks>
    /// 🧩 The base implementation is <see langword="true"/>: a client's console is the user's. A server's is no one's to read. A server talks to its client
    /// over a pipe and keeps its log in a file, and the process that starts it may redirect its standard output and never read it. A pipe nobody reads
    /// fills, and a console logger then blocks every thread that logs. A server answers <see langword="false"/>: it logs nothing to its console, and
    /// what it has to say as it fails goes to its standard error.
    /// </remarks>
    protected virtual bool WritesToConsole => true;

    /// <summary>
    /// The name of the file the application logs to, in the platform's logs directory (<see cref="PlatformEnvironment.LogsDirectory"/>), at every level the
    /// live log level lets through; <see langword="null"/> for no file.
    /// </summary>
    /// <remarks>
    /// 🧩 The base implementation is <see langword="null"/>: a client logs where its user sees it. A server's log is its file, which the server host gives
    /// every server role by default, so that no role is left without one.
    /// </remarks>
    protected virtual string? LogFileName => null;

    /// <summary>
    /// 🧩 A method that runs after configuration but before the application is resolved and actually started.<br/>
    /// Base implementation returns a <see cref="Task.CompletedTask"/>
    /// </summary>
    /// <param name="provider">The constructed service provider.</param>
    protected virtual Task BeforeAppStartAsync(IServiceProvider provider) => Task.CompletedTask;

    /// <summary>
    /// 🧩 Shows the application's splash as it starts. Override it to show a splash of your own, or none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>When it runs.</strong> Once per run of the application: after <see cref="BeforeAppStartAsync"/>, so that what the application set up there
    /// (its theme, its console) is ready to draw with, and before the application runs, so that the splash comes before anything the application writes. It
    /// does not run for a command line the application answers without starting (<see cref="TryAnswerCommandLine"/>: <c>--help</c>, <c>--version</c>), nor
    /// when the application fails before it is built.
    /// </para>
    /// <para>
    /// <strong>What the base implementation draws.</strong> The platform's splash (<see cref="PlatformSplash"/>): the logo, the slogan, the version line and
    /// the copyright notice, in the language of the user interface, as plain text (<see cref="PlatformSplash.WriteTo"/>). It writes it to the standard output
    /// of an application that writes to its console (<see cref="WritesToConsole"/>), and only when that output is a console: output redirected to a file or a
    /// pipe is a program's, and gets no splash in it. A server never shows one.
    /// </para>
    /// <para>
    /// <strong>Your own splash.</strong> An override replaces the base implementation: what it draws is the one splash the application shows, and the
    /// platform's plain one is not drawn as well. To draw with:
    /// </para>
    /// <list type="bullet">
    /// <item><description><paramref name="provider"/>: the application's services, the ones its console and its theme are among.</description></item>
    /// <item><description><see cref="PlatformSplash.Lines"/>: the platform's splash, line by line, each line with the part of the splash it is of
    /// (<see cref="SplashPart"/>), to style as your console does.</description></item>
    /// <item><description><see cref="SplashTitle"/>: a title of your own, which <see cref="PlatformSplash.Lines"/> puts between the logo and the slogan and
    /// centres the slogan under.</description></item>
    /// <item><description><see cref="PlatformSplash.WriteTo"/>: the same lines, written as plain text.</description></item>
    /// <item><description><paramref name="args"/>: the command line, for a splash that depends on what the application was asked to do.</description></item>
    /// </list>
    /// <para>
    /// <strong>No splash.</strong> An override that draws nothing shows no splash at all. It can also draw nothing for some command lines only, and call the
    /// base implementation for the others: for a command whose output is the splash itself, say.
    /// </para>
    /// </remarks>
    /// <example>
    /// <para>The platform's splash with a title of the application's own, in plain text:</para>
    /// <code>
    /// protected override void ShowSplash(IServiceProvider provider, IReadOnlyList&lt;string&gt; args)
    ///     =&gt; PlatformSplash.WriteTo(Console.Out, title: new SplashTitle(["M Y   A P P"], LogoIndent: 0));
    /// </code>
    /// <para>Each line styled by its part, as a console with colours draws it:</para>
    /// <code>
    /// protected override void ShowSplash(IServiceProvider provider, IReadOnlyList&lt;string&gt; args)
    /// {
    ///     foreach (var line in PlatformSplash.Lines(title: new SplashTitle(["M Y   A P P"], LogoIndent: 0)))
    ///     {
    ///         Console.ForegroundColor = line.Part == SplashPart.Title ? ConsoleColor.White : ConsoleColor.Yellow;
    ///         Console.WriteLine(line.Text);
    ///     }
    ///     Console.ResetColor();
    /// }
    /// </code>
    /// <para>No splash:</para>
    /// <code>
    /// protected override void ShowSplash(IServiceProvider provider, IReadOnlyList&lt;string&gt; args) { }
    /// </code>
    /// </example>
    /// <param name="provider">The application's services, as <see cref="BeforeAppStartAsync"/> left them.</param>
    /// <param name="args">The command line the application was started with.</param>
    protected virtual void ShowSplash(IServiceProvider provider, IReadOnlyList<string> args)
    {
        if (WritesToConsole && !Console.IsOutputRedirected)
        {
            PlatformSplash.WriteTo(Console.Out);
        }
    }

    /// <summary>
    /// 🧩 A method that runs after <see cref="IRDCoreApp.RunAsync"/> returns, but before the host is stopped.<br/>
    /// Base implementation returns a <see cref="Task.CompletedTask"/>.
    /// </summary>
    /// <remarks>
    /// 👉 A <strong>server</strong> app blocks inside <c>RunAsync</c> until its LSP server exits, so the base no-op is correct for it.<br/>
    /// 👉 A <strong>standalone LSP client</strong> process (e.g. <c>rdc.exe</c>) returns from <c>RunAsync</c> as soon as the
    /// JSON-RPC connection is established; it <c>override</c>s this method to keep the process alive for the lifetime of that connection.
    /// </remarks>
    /// <param name="provider">The constructed service provider.</param>
    protected virtual Task AfterAppRunAsync(IServiceProvider provider) => Task.CompletedTask;

    /// <summary>
    /// Builds the host, resolves and runs the <c>TApp</c> application.
    /// </summary>
    /// <remarks>
    /// Overrides should invoke the base implementation to run the base protocol.
    /// </remarks>
    protected virtual async Task BuildAndRunAsync(HostApplicationBuilder builder, string[] args)
    {
        StartupTimeline.Mark("host: building");
        _host = builder.Build();
        StartupTimeline.Mark("host: built");
        _app = _host.Services.GetRequiredService<TApp>();
        StartupTimeline.Mark("host: app resolved");
        FollowLiveLogLevel(_host.Services);
        LogIfEnabled(LogLevel.Information, "Application resolved successfully. Starting application host...");

        // what came of the language of the user interface is said once, as the application starts.
        if (_language is { Message: { } language } setting)
        {
            LogIfEnabled(setting.Level, language);
        }

        // and so is a settings file of the platform that was refused, in the log of a server: a client says it to its user itself.
        if (!WritesToConsole && PlatformSettingsConfiguration.RefusalIn(builder.Configuration) is { } refusal)
        {
            LogIfEnabled(LogLevel.Error, $"❌ {refusal.Message}");
        }

        // and so are the settings of that file that can't be used, which keep their defaults.
        foreach (var leftOut in PlatformSettingsConfiguration.LeftOutIn(builder.Configuration))
        {
            LogIfEnabled(LogLevel.Warning, $"⚠️ {leftOut}");
        }

        await BeforeAppStartAsync(_host.Services);
        ShowSplash(_host.Services, args);

        try
        {
            _hostTask = _host.StartAsync(ProcessTokenSource.Token);
            LogIfEnabled(LogLevel.Information, "Host started; starting application...");

            StartupTimeline.Mark("host: app running");
            await _app.RunAsync(_host.Services, args);
            await AfterAppRunAsync(_host.Services);
            await _hostTask;
        }
        catch (OperationCanceledException)
        {
            LogIfEnabled(LogLevel.Information, "Operation was cancelled.");
        }
        catch (Exception exception)
        {
            _unhandledFault = exception;
            LogIfEnabled(LogLevel.Error, exception.ToString());
        }
        finally
        {
            // bounded: a wedged hosted service (e.g. the OmniSharp Rx pipeline) must not hang process exit.
            try
            {
                await _host.StopAsync(TimeSpan.FromSeconds(5));
            }
            catch (Exception exception)
            {
                LogIfEnabled(LogLevel.Warning, $"Host did not stop cleanly: {exception.Message}");
            }
        }
    }

    // the log level follows the live settings: what the client says it is, or what the component started with.
    private static void FollowLiveLogLevel(IServiceProvider services)
    {
        if (services.GetService<LiveLogLevel>() is not { } level || services.GetService<ILiveSettings>() is not { } settings)
        {
            return;
        }

        var started = level.Minimum;
        settings.Changed += (_, _) => level.Minimum =
            settings.Current.TryGetValue("Server:TraceLevel", out var text) && Enum.TryParse<LogLevel>(text, ignoreCase: true, out var traceLevel) ? traceLevel : started;
    }

    /// <summary>
    /// 🧩 Answers a command line that is not to be run with, before any of the host exists.
    /// </summary>
    /// <remarks>
    /// The base implementation reads <paramref name="args"/> as the <em>platform's</em> command line
    /// (<see cref="SdkAppCommandLineArgs"/>), which is what a client or a server application is started with, and
    /// answers a request for help or version text and a command line it cannot make sense of.
    /// <para>
    /// 👉 An application whose arguments are not the platform's (a command-line tool that takes a verb and the
    /// verb's own options) overrides this and answers <see langword="false"/>: every option of the verb is one the
    /// platform's parser has never heard of, and would be rejected as a mistake before the verb was ever reached.
    /// What is wrong with such a command line is for the verb to say.
    /// </para>
    /// <para>
    /// An override that answers a command line builds and starts nothing.
    /// </para>
    /// <para>
    /// <see cref="RunAsync"/> calls this first, and so may an entry point that answers a command line before it builds anything.
    /// </para>
    /// </remarks>
    /// <param name="args">The command-line arguments as received.</param>
    /// <param name="exitCode">The process exit code, when this returns <see langword="true"/>. The base implementation answers <c>0</c> for a help or version request, and <c>-1</c> for a command line that cannot be parsed.</param>
    /// <returns>
    /// <see langword="true"/> if the command line has been answered: the caller does not run the host, and <see cref="RunAsync"/> returns
    /// <paramref name="exitCode"/>. <see langword="false"/> if the caller goes on to run it.
    /// </returns>
    public virtual bool TryAnswerCommandLine(string[] args, out int exitCode)
        => SdkCommandLine.TryAnswer(args, out exitCode);

    /// <summary>
    /// The settings the application is configured with: what the settings a user set are checked against before the application reads them
    /// (<see cref="UserSettingsConfiguration.AddUserSettings"/>).
    /// </summary>
    /// <remarks>
    /// 🧩 The base implementation is the platform's settings (<see cref="SettingsSchema.Platform"/>); an application that binds settings of its own combines its
    /// schema with them.
    /// </remarks>
    protected virtual SettingsSchema Settings => SettingsSchema.Platform;

    /// <summary>
    /// Runs the <c>RDCore.SDK</c> client/server application.
    /// </summary>
    /// <remarks>
    /// It returns once the application has exited. A server's entry point returns <see cref="RunMainAsync(string[])"/>, which runs it, arms the
    /// <see cref="ProcessWatchdog"/> and disposes of the host.
    /// </remarks>
    /// <param name="args">The process's command-line arguments.</param>
    /// <returns>
    /// The exit code: the application's (<see cref="ExitCode"/>), at least 1 when it faulted, 2 when one of the application's own settings files,
    /// or its user secrets, cannot be loaded, or -1 when it could not otherwise be configured or started. A cancellation is its normal exit.
    /// </returns>
    public async Task<int> RunAsync(string[] args)
    {
        StartupTimeline.Mark("host: run");
        // UTF-8 for console output: correct for a terminal and for a redirected pipe alike
        // (UTF-16 corrupts both). Guarded because setting it can throw on some redirected handles.
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch (IOException)
        {
        }

        // the platform root the command line names is this process's before anything reads one: the platform settings below are under it.
        SdkCommandLine.ApplyPlatformRoot(args);

        // the builder has every layer of the configuration but the command line's and the workspace's, which are added below.
        HostApplicationBuilder? builder = null;
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? unreadable = null;
        try
        {
            builder = ApplicationSettingsConfiguration.CreateHostBuilder(Settings);

            // the language of the user interface comes first: everything the application writes is in it, the help a command line asks for included.
            _language = UserInterfaceLanguage.Apply(builder.Configuration);
            StartupTimeline.Mark("host: builder created");
        }
        catch (Exception exception)
        {
            // a configuration that cannot be read keeps the application from starting, and not from answering a question about its command line.
            unreadable = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception);
        }

        // a command line that asked a question (--help, --version) or that the parser could not make
        // sense of is answered here, before any of the host is built: nothing configured, nothing started. Both
        // used to fall through into configuration, where the parser's default instance failed the
        // client's "a client cannot start without a workspace" guard - so `rdc --help` printed a
        // NullReferenceException stack trace underneath the help it had just been asked for.
        if (TryAnswerCommandLine(args, out var answeredExitCode))
        {
            return answeredExitCode;
        }

        try
        {
            unreadable?.Throw();
            var configuration = builder!.Configuration;
            Configure(configuration, builder.Services, args);

            // what the workspace sets for itself goes above what the user set and below what the process is started with; which workspace it is, the command
            // line says, and Configure has just put it in the configuration.
            if (configuration[$"{SettingsSchema.Root}:Workspace:WorkspaceUri"] is { Length: > 0 } workspace && WorkspaceSettingsStore.FolderOf(workspace) is { } folder)
            {
                _workspaceFolder = folder;
                configuration.AddWorkspaceSettings(folder, Settings);
            }

            // bound the generic host's shutdown so a wedged background task cannot hang the process
            // (this also bounds ConsoleLifetime's ProcessExit wait).
            builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(5));

            ConfigureExternalServices(builder.Services, configuration);
            ConfigureAdditionalExternalServices(builder.Services, configuration);
            StartupTimeline.Mark("host: services configured");

            await BuildAndRunAsync(builder, args);
        }
        catch (OperationCanceledException)
        {
            // normal exit
        }
        catch (Exception exception) when (SettingsFileFailure.Is(exception))
        {
            await (WritesToConsole ? Console.Out : Console.Error).WriteLineAsync(exception.Message);
            return SettingsFileFailure.ExitCode;
        }
        catch (Exception exception)
        {
            // something went wrong:
            await (WritesToConsole ? Console.Out : Console.Error).WriteLineAsync(exception.ToString());
            return -1;
        }

        return _unhandledFault is null ? ExitCode : Math.Max(ExitCode, 1);
    }

    /// <summary>
    /// Runs the application as the whole of a process's <c>Main</c>, and disposes of this host: what a server's entry point returns.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An exception <see cref="RunAsync"/> lets through is written to the standard error, and the exit code is -1: a server's standard output is its
    /// client's.
    /// </para>
    /// <para>
    /// Once the application has run, <see cref="ProcessWatchdog"/> is armed with the exit code before this host is disposed: if a background thread that
    /// does not stop (a logger's, a connection's) keeps the process alive 10 seconds later, the watchdog ends it with that code. An exception the disposal
    /// throws is written to the standard error, and the exit code stays the run's.
    /// </para>
    /// </remarks>
    /// <param name="args">The process's command-line arguments.</param>
    /// <returns>The exit code of the process: <see cref="RunAsync"/>'s, or -1 when it throws.</returns>
    public Task<int> RunMainAsync(string[] args) => RunMainAsync(args, code => ProcessWatchdog.Arm(code));

    // armWatchdog is ProcessWatchdog.Arm outside the tests, which have to stay alive past it.
    internal async Task<int> RunMainAsync(string[] args, Action<int> armWatchdog)
    {
        int code;
        try
        {
            code = await RunAsync(args);
        }
        catch (Exception exception)
        {
            await Console.Error.WriteLineAsync(exception.ToString());
            code = -1;
        }

        armWatchdog(code);
        try
        {
            Dispose();
        }
        catch (Exception exception)
        {
            await Console.Error.WriteLineAsync(exception.ToString());
        }

        return code;
    }

    /// <summary>
    /// Override to supply application-specific <c>IConfiguration</c> configuration.
    /// </summary>
    /// <param name="configuration">An <see cref="IConfigurationBuilder"/> to configure application settings.</param>
    /// <param name="services">The services of the application host being built, to register the application's own services in.</param>
    /// <param name="args">Any command-line arguments that were supplied to the application, parsed into <see cref="SdkAppOptions"/>.</param>
    /// <remarks>
    /// 🧩 The base implementation binds and configures <c>appsettings.json</c> options, with command-line arguments as overrides.
    /// </remarks>
    /// <returns>The effective <see cref="SdkAppOptions"/> configuration.</returns>
    protected abstract void Configure(IConfigurationBuilder configuration, IServiceCollection services, string[] args);

    /// <summary>
    /// Configures only the services needed to resolve the <see cref="IRDCoreApp"/> instance.
    /// </summary>
    /// <param name="services">The service provider of the application host being configured.</param>
    /// <param name="configuration">The current application configuration.</param>
    /// <remarks>
    /// 🧩 If you don't intend to <strong>overwrite the core service registrations</strong>, 
    /// you probably want to <c>override</c> <see cref="ConfigureAdditionalExternalServices"/> instead.
    /// </remarks>
    protected virtual void ConfigureExternalServices(IServiceCollection services, IConfiguration configuration)
    {
        var config = configuration.GetSection("Configuration");
        services.Configure<SdkAppOptions>(config);
        services.Configure<SdkServerOptions>(config.GetSection("Server"));
        // set after everything the configuration says, and no value of it: no layer gives it or takes it away.
        if (PlatformSettingsConfiguration.RefusalIn(configuration) is { } refusal)
        {
            services.PostConfigure<SdkAppOptions>(options => options.Environment.ExecutionPolicy.RefusedSettings = refusal);
        }

        // the settings that take effect while the component runs are set on the objects it reads its settings off: both of the platform's.
        services
            .AddLiveSettings<SdkAppOptions>(SettingsSchema.Platform, string.Empty)
            .AddLiveSettings<SdkServerOptions>(SettingsSchema.Platform, "Server")
            .AddSingleton<ILiveSettings>(sp => new LiveSettings(sp.GetServices<LiveSettingsTarget>(), Settings, sp.GetRequiredService<IPlatformEnvironment>(), sp.GetService<ILogger<LiveSettings>>())
            {
                Workspace = _workspaceFolder is null ? new Dictionary<string, string>() : sp.GetRequiredService<WorkspaceSettingsStore>().Values(_workspaceFolder),
            })
            // the settings a workspace keeps for itself, in the same file the configuration reads them from.
            .AddSingleton(sp => new WorkspaceSettingsStore(sp.GetRequiredService<IFileSystem>(), Settings))
            .AddSingleton<IWorkspaceSettings>(sp => sp.GetRequiredService<WorkspaceSettingsStore>())
            // and the folder they are read from, which the component moves to the workspace its client opened when that is another (WorkspaceRootChoice).
            .AddSingleton(sp => new WorkspaceSettingsFolder(configuration, Settings, _workspaceFolder, sp.GetRequiredService<ILiveSettings>() as LiveSettings,
                sp.GetRequiredService<WorkspaceSettingsStore>()));

        services
            .AddSingleton<RuntimeEnvironmentProfile>(sp =>
            {
                var profile = RuntimeEnvironmentProfile.Of(sp.GetRequiredService<IOptions<SdkAppOptions>>().Value, language: null, out var issues);
                // a rule of the execution policy the settings give that is ignored: once for the process, where the profile is first asked for.
                if (issues.Count > 0 && sp.GetService<ILogger<ExecutionPolicy>>() is { } logger)
                {
                    foreach (var issue in issues)
                    {
                        logger.LogWarning("⚠️ {Issue}", issue);
                    }
                }

                return profile;
            })
            .AddSingleton<TApp>()
            // stateful: owns the lifecycle state and the process/shutdown token sources. The server app,
            // the LSP lifecycle handlers, and the health check must all observe the same instance.
            .AddSingleton<IServerStateProvider, ServerStateProvider>()
            .AddTransient<IRDCoreServerProcess, RDCoreServerProcess>()
            .AddTransient<IHealthCheckService<TApp>, HealthCheckService<TApp>>()
            .AddTransient<ILanguageServerProtocolTransportLayer, RDCorePlatformDefaultTransportLayer>()
            .AddSingleton<IChildConnectionFactory, ChildConnectionFactory>()
            .AddSingleton<IFileSystem, FileSystem>()
            // the code page of a project file is the workspace's, read when the file is: the component may have moved to the folder its client opened.
            .AddSingleton<IProjectFileLoader>(provider => new ProjectFileLoader(provider.GetRequiredService<IFileSystem>(),
                provider.GetRequiredService<RDCore.SDK.Runtime.Libraries.ILibrarySource>(),
                () => provider.GetRequiredService<IOptions<SdkAppOptions>>().Value.Environment.AnsiCodePage))
            .AddSingleton<IProjectFileWriter, ProjectFileWriter>()
            .AddSingleton<IPlatformEnvironment, PlatformEnvironment>()
            // the calls the execution policy decides are recorded where the platform's Audit settings say, from every component alike.
            .AddAuditLog()
            // the descriptions of the libraries a project can reference ship with the platform, in its Symbols folder, with its extensions after it, and
            // with what the application adds.
            .AddSingleton<Extensibility.Libraries.ExtensionLibraries>()
            .AddSingleton(provider => LibrarySource(provider, new RDCore.SDK.Runtime.Libraries.CompositeLibrarySource(
                new RDCore.SDK.Runtime.Libraries.DirectoryLibrarySource(
                    provider.GetRequiredService<IFileSystem>(),
                    provider.GetRequiredService<IPlatformEnvironment>().Resolve(PlatformEnvironment.SymbolsDirectory)),
                provider.GetRequiredService<Extensibility.Libraries.ExtensionLibraries>())))
            .AddSingleton<IPlatformCompositionService, PlatformCompositionService>()
            .AddSingleton<IExtensionsProvider, ExtensionsClient>()
            .AddSingleton<IExtensionManifestValidationService, ExtensionManifestValidationService>()
            .AddLogging(builder =>
            {
                if (LogFileName is { } file)
                {
                    builder.AddFile(Path.Combine(PlatformEnvironment.Default.LogsDirectory, file), LogLevel.Trace);
                }

                ConfigureExternalLogging(services, builder, configuration);

                // after what the application configures, and not in what it overrides: an application that does not write to its console has no console
                // logger, whether or not its override calls the base.
                if (!WritesToConsole)
                {
                    RemoveDefaultLogger(services, typeof(Microsoft.Extensions.Logging.Console.ConsoleLoggerProvider));
                }

                // a component logs to its file. The generic host also writes every warning and error to the Windows Application event log, which one
                // session fills with dozens of entries, and back-to-back sessions overwrite in an hour.
                RemoveDefaultLogger(services, typeof(Microsoft.Extensions.Logging.EventLog.EventLogLoggerProvider));

                // the language server's container logs through this logging too.
                builder.WithoutDeferredOutputWarnings();
            });
    }

    // a logger the generic host adds by default.
    private static void RemoveDefaultLogger(IServiceCollection services, Type provider)
    {
        foreach (var registered in services.Where(descriptor => descriptor.ServiceType == typeof(ILoggerProvider)
            && descriptor.ImplementationType == provider).ToList())
        {
            _ = services.Remove(registered);
        }
    }

    /// <summary>
    /// Configures any additional services that must be injected in the application constructor.<br/>
    /// 🧩 The base implementation does nothing.
    /// </summary>
    /// <remarks>
    /// 👉 The purpose of <strong>external services</strong> is to bootstrap the application and support functionality at the <em>entry point</em> level by
    /// registering the services that must be injected in the <see cref="IRDCoreApp"/> application.
    /// </remarks>
    /// <param name="services">The service provider of the application host being configured.</param>
    /// <param name="configuration">The current application configuration.</param>
    protected virtual void ConfigureAdditionalExternalServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    /// <summary>
    /// The descriptions of the libraries a project of the application can reference: the <see cref="RDCore.SDK.Runtime.Libraries.ILibrarySource"/> the
    /// external services give every service that asks for one.
    /// </summary>
    /// <remarks>
    /// The base implementation returns <paramref name="symbols"/>. An application that ships a package describing libraries of its own puts that package's
    /// source ahead of <paramref name="symbols"/>, with a <see cref="RDCore.SDK.Runtime.Libraries.CompositeLibrarySource"/>.
    /// </remarks>
    /// <param name="provider">The external services, to resolve what the source needs.</param>
    /// <param name="symbols">
    /// The descriptions in the platform's <see cref="PlatformEnvironment.SymbolsDirectory"/> folder, then those of the libraries the platform's extensions
    /// provide (<see cref="Extensibility.Libraries.ExtensionLibraries"/>), so that a core library is never shadowed.
    /// </param>
    /// <returns>The source the external services register.</returns>
    protected virtual RDCore.SDK.Runtime.Libraries.ILibrarySource LibrarySource(IServiceProvider provider, RDCore.SDK.Runtime.Libraries.ILibrarySource symbols) => symbols;

    /// <summary>
    /// Configures the <em>external service provider</em> logging targets for a <c>RDCore.SDK</c> client/server application.
    /// </summary>
    /// <param name="services">The service provider of the application host being configured.</param>
    /// <param name="builder">The <see cref="ILoggingBuilder"/> to configure logging providers.</param>
    /// <param name="configuration">The current application configuration.</param>
    /// <remarks>
    /// 👉 The <strong>external services</strong> are not registered with the <c>OmniSharp</c> language server host.
    /// <br/>Their purpose is to bootstrap the application and support functionality at the <em>entry point</em> level by
    /// registering the services that must be injected in the <see cref="IRDCoreApp"/> application.
    /// <br/><br/>🧩 The default/base implementation:
    /// <list type="bullet">
    /// <item>Sets the effective <em>minimum log level</em> as per the supplied <see cref="SdkServerOptions.TraceLevel"/>.</item>
    /// <item>Adds a <c>Debug</c> logger in debug builds.</item>
    /// </list>
    /// Whatever an override does, the application's file log (<see cref="LogFileName"/>) is added before it, and an application that does not write to its
    /// console (<see cref="WritesToConsole"/>) has the generic host's console logger removed after it.
    /// </remarks>
    protected virtual void ConfigureExternalLogging(IServiceCollection services, ILoggingBuilder builder, IConfiguration configuration)
    {
        // the level is a live setting: every provider writes what the level is now, which the filter reads for each message.
        var level = new LiveLogLevel(ResolveTraceLevel(configuration));
        services.AddSingleton(level);
        builder.SetMinimumLevel(LogLevel.Trace);
        builder.AddFilter((_, _, messageLevel) => level.IsEnabled(messageLevel));

        // Server:JsonRpcTrace flips OmniSharp's protocol logging on without turning the whole log to Debug.
        if (configuration.GetValue("Configuration:Server:JsonRpcTrace", false))
        {
            builder.AddFilter("OmniSharp", LogLevel.Trace);
        }

        builder.AddDebug();
    }

    /// <summary>
    /// The minimum log level a component starts with — <see cref="SdkServerOptions.TraceLevel"/> from configuration,
    /// or <see cref="LogLevel.Information"/> when it is unset or invalid. It is a live setting (<see cref="LiveLogLevel"/>): a provider added in a
    /// <see cref="ConfigureExternalLogging"/> override is added with <see cref="LogLevel.Trace"/> - the bare <c>AddFile(path)</c> pins the file at
    /// <see cref="LogLevel.Information"/> and hides JSON-RPC protocol tracing - and the base implementation's filter decides.
    /// </summary>
    protected static LogLevel ResolveTraceLevel(IConfiguration configuration)
        => Enum.TryParse<LogLevel>(configuration["Configuration:Server:TraceLevel"], out var level) ? level : LogLevel.Information;

    /// <summary>
    /// The workspace a host starts on: the one it was given, or, when it was given none, a scratch workspace of its own (<see cref="ScratchWorkspace"/>), made
    /// once, which the host deletes when it is disposed of, however its application ended (<see cref="RunMainAsync(string[])"/>). An IDE that opens no folder
    /// starts a language server, or a debug adapter, with no workspace.
    /// </summary>
    /// <param name="workspace">The workspace the host was given (<c>--workspace</c>): <see langword="null"/> or empty when it was given none.</param>
    /// <returns><paramref name="workspace"/>, or the root of the host's scratch workspace.</returns>
    protected string WorkspaceOrScratch(string? workspace)
        => string.IsNullOrEmpty(workspace) ? (_scratch ??= ScratchWorkspace.Create(new FileSystem())).Root : workspace;

    /// <summary>
    /// The standard .NET <em>Dispose Pattern</em>. Override to cleanly dispose of any instance-level <see cref="IDisposable"/> references.
    /// </summary>
    /// <remarks>
    /// ⚠️ Overrides <strong>MUST</strong> invoke the <c>base.Dispose(bool)</c> base implementation.
    /// </remarks>
    protected virtual void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            if (disposing)
            {
                // the host owns the TApp singleton's lifetime and disposes it; disposing _app here
                // as well ran RDCoreClientApp/RDCoreServerApp.Dispose() twice.
                _host?.Dispose();
                ProcessTokenSource.Dispose();
                _scratch?.Dispose();
                _scratch = null;
            }

            _disposed = true;
        }
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}
