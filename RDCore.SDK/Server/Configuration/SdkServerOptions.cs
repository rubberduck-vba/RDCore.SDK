using CommandLine;
using Microsoft.Extensions.Logging;
using RDCore.SDK.Client;
using RDCore.SDK.Logging;
using RDCore.SDK.Extensibility;
using RDCore.SDK.Model;
using RangeAttribute = System.ComponentModel.DataAnnotations.RangeAttribute;

namespace RDCore.SDK.Server.Configuration;

public enum ServerTransportLayerMode
{
    NamedPipe,
    //StdIO,
    //Sockets,
}

/// <summary>
/// Configuration settings overridden from command-line arguments.
/// </summary>
/// <remarks>
/// Regroups all command-line arguments in one place, <em>sorted by alias / short name</em>.
/// </remarks>
public record class SdkAppCommandLineArgs
{
    /// <summary>
    /// A <em>command-line argument</em> that overrides the <see cref="SdkServerOptions.ConnectTimeoutSeconds"/> setting.
    /// </summary>
    [Option('c', "connect-timeout")]
    public int? ConnectTimeoutSeconds { get; set; }
    /// <summary>
    /// A <em>command-line argument</em> that overrides the <see cref="SdkWorkspaceOptions.DefaultLocation"/> setting.
    /// </summary>
    [Option('d', "default-workspace")]
    public string? DefaultLocation { get; set; }
    /// <summary>
    /// A <em>command-line argument</em> that overrides the application startup sequence and outputs command-line arguments documentation instead.
    /// </summary>
    [Option('h', "help")]
    public bool? Help { get; set; }
    /// <summary>
    /// A <em>command-line argument</em> that overrides the <see cref="SdkServerOptions.HealthCheckIntervalSeconds"/> setting.
    /// </summary>
    [Option('k', "healthcheck-interval")]
    public int? HealthCheckIntervalSeconds { get; set; }
    /// <summary>
    /// A <em>command-line argument</em> that overrides the <see cref="TransportOptions.Type"/> setting.
    /// </summary>
    [Option('m', "transport-mode")]
    public ServerTransportLayerMode? Type { get; set; }
    /// <summary>
    /// A <em>command-line argument</em> that overrides the <see cref="NamedPipeTransportOptions.PipeName"/> setting.
    /// </summary>
    [Option('n', "pipe-name")]
    public string? PipeName { get; set; }
    /// <summary>
    /// A <em>command-line argument</em> that provides the <see cref="SdkServerOptions.ClientProcessId"/> owner process ID to a server app.
    /// </summary>
    /// <remarks>
    /// 👉 This argument is required for starting a server app.
    /// </remarks>
    [Option('p', "client-process-id")]
    public int? ClientProcessId { get; set; }
    /// <summary>
    /// A <em>command-line argument</em> that names the platform root (<see cref="Platform.IPlatformEnvironment.Root"/>), over what the
    /// <c>RDCORE_PLATFORM_ROOT</c> environment variable says (<see cref="SdkCommandLine.ApplyPlatformRoot(string[])"/>).
    /// </summary>
    /// <remarks>
    /// This argument has <strong>no alias</strong>. A relative path is read against the current directory.
    /// </remarks>
    [Option("platform-root")]
    public string? PlatformRoot { get; set; }
    /// <summary>
    /// A <em>command-line argument</em> that overrides the <see cref="SdkServerOptions.ShutdownTimeoutSeconds"/> setting.
    /// </summary>
    [Option('s', "shutdown-timeout")]
    public int? ShutdownTimeoutSeconds { get; set; }
    /// <summary>
    /// A <em>command-line argument</em> that overrides the <see cref="SdkServerOptions.TraceLevel"/> setting.
    /// </summary>
    [Option('t', "trace-level")]
    public LogLevel? TraceLevel { get; set; }
    /// <summary>
    /// A <em>command-line switch</em> that has a client app run programs unattended: it tells the language server that nobody is there to answer a program's
    /// dialogs (<see cref="Unattended"/>), and a program that opens one fails the run with the untrappable run-time error <c>VBR50001</c>.
    /// </summary>
    /// <remarks>
    /// 👉 For a run nobody watches - a CI job, a script piped into <c>rdc.exe</c> - which has to fail loudly rather than wait for an answer. A server app ignores it.
    /// It is a switch, given without a value: <c>--unattended --workspace C:\Work</c> is two options, and the second is not the first's value.
    /// </remarks>
    [Option("unattended")]
    public bool Unattended { get; set; }
    /// <summary>
    /// A <em>command-line switch</em> that overrides the <see cref="SdkServerOptions.UnsafeDevMode"/> setting.
    /// </summary>
    /// <remarks>
    /// 👉 This switch has <strong>no alias</strong> and does not appear in <em>help documentation</em>. Given without a value, like every switch.
    /// </remarks>
    [Option("unsafe-dev-mode", Hidden = true)]
    public bool UnsafeDevMode { get; set; }
    /// <summary>
    /// A <em>command-line switch</em> that overrides the <see cref="SdkServerOptions.Verbose"/> setting, given without a value.
    /// </summary>
    /// <remarks>
    /// 👉 A switch that is not given leaves the setting as the configuration has it; it cannot turn a setting off.
    /// </remarks>
    [Option('v', "verbose")]
    public bool Verbose { get; set; }
    /// <summary>
    /// A <em>command-line argument</em> that overrides the <see cref="SdkWorkspaceOptions.WorkspaceUri"/> setting.
    /// </summary>
    /// <remarks>
    /// 👉 A server that is given none, or an empty one, is started on a scratch workspace of its own (<see cref="Workspace.ScratchWorkspace"/>). A
    /// relative path is read against the current directory (<see cref="SdkCommandLine.Parse(string[])"/>).
    /// </remarks>
    [Option('w', "workspace")]
    public string? WorkspaceUri { get; set; }

    /// <summary>
    /// A <em>command-line argument</em> that overrides the <see cref="SdkWorkspaceOptions.Language"/> setting.
    /// </summary>
    [Option("language")]
    public string? Language { get; set; }

    /// <summary>
    /// A <em>command-line switch</em> that turns the <see cref="SdkWorkspaceOptions.FileLevelStatements"/> setting on; without it, the setting is what the
    /// configuration says.
    /// </summary>
    [Option("file-level-statements")]
    public bool FileLevelStatements { get; set; }

    /// <summary>
    /// <em>Command-line argument</em> defining or overriding project-level precompiler constants, each in <c>NAME=VALUE</c> form, after the one switch
    /// (e.g. <c>--define RDDEBUG=1 TRACE=0</c>). Overrides the <c>.rdproj</c> and the built-in host constants.
    /// </summary>
    /// <remarks>
    /// The constants are the configuration's <see cref="SdkWorkspaceOptions.Defines"/> (<see cref="ToConfigurationOverrides"/>), which a client passes
    /// on to the servers it starts.
    /// </remarks>
    [Option('D', "define")]
    public IEnumerable<string>? Define { get; set; }

    /// <summary>
    /// The <c>--define</c> arguments parsed into a <c>NAME → VALUE</c> map (case-insensitive; the last
    /// value wins). Malformed entries are ignored.
    /// </summary>
    public IReadOnlyDictionary<string, string> PrecompilerConstantOverrides()
    {
        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in Define ?? [])
        {
            var separator = entry.IndexOf('=');
            if (separator > 0)
            {
                overrides[entry[..separator].Trim()] = entry[(separator + 1)..].Trim();
            }
        }
        return overrides;
    }

    /// <summary>
    /// Projects the supplied arguments onto <c>IConfiguration</c> keys.
    /// </summary>
    /// <remarks>
    /// Options that were not supplied are omitted, so <c>appsettings.json</c> values are preserved.
    /// </remarks>
    public IEnumerable<KeyValuePair<string, string?>> ToConfigurationOverrides()
    {
        if (ClientProcessId is int clientProcessId) yield return new("Configuration:Server:ClientProcessId", clientProcessId.ToString());
        if (TraceLevel is LogLevel traceLevel) yield return new("Configuration:Server:TraceLevel", traceLevel.ToString());
        if (Verbose) yield return new("Configuration:Server:Verbose", bool.TrueString);
        if (ConnectTimeoutSeconds is int connectTimeout) yield return new("Configuration:Server:ConnectTimeoutSeconds", connectTimeout.ToString());
        if (HealthCheckIntervalSeconds is int healthCheckInterval) yield return new("Configuration:Server:HealthCheckIntervalSeconds", healthCheckInterval.ToString());
        if (ShutdownTimeoutSeconds is int shutdownTimeout) yield return new("Configuration:Server:ShutdownTimeoutSeconds", shutdownTimeout.ToString());
        if (UnsafeDevMode) yield return new("Configuration:Server:UnsafeDevMode", bool.TrueString);
        if (WorkspaceUri is string workspaceUri) yield return new("Configuration:Workspace:WorkspaceUri", workspaceUri);
        if (DefaultLocation is string defaultLocation) yield return new("Configuration:Workspace:DefaultLocation", defaultLocation);
        if (Language is string language) yield return new("Configuration:Workspace:Language", language);
        if (FileLevelStatements) yield return new("Configuration:Workspace:FileLevelStatements", bool.TrueString);
        foreach (var (name, value) in PrecompilerConstantOverrides())
        {
            yield return new($"Configuration:Workspace:Defines:{name}", value);
        }

        if (Type is ServerTransportLayerMode transportType) yield return new("Configuration:Platform:Transport:Type", transportType.ToString());
        if (PipeName is string pipeName) yield return new("Configuration:Platform:Transport:PipeConfig:PipeName", pipeName);
    }
}

/// <summary>
/// Configuration settings, bound from <c>appsettings.json</c> or overridden from command-line arguments.
/// </summary>
public record class SdkAppOptions
{
    /// <summary>
    /// ServerApp options.
    /// </summary>
    /// <remarks>
    /// Configures a platform server application within the RDCore platform.
    /// </remarks>
    [Setting(SettingReach.Deployment)]
    public SdkServerAppOptions ServerApp { get; set; } = new();
    /// <summary>
    /// LSP Server options.
    /// </summary>
    /// <remarks>
    /// Most of these settings may be overridden through command-line arguments.
    /// </remarks>
    public SdkServerOptions Server { get; set; } = new();
    /// <summary>
    /// Workspace options.
    /// </summary>
    [Setting(SettingReach.NextStart)]
    public SdkWorkspaceOptions Workspace { get; set; } = new();
    /// <summary>
    /// Platform options.
    /// </summary>
    public SdkPlatformOptions Platform { get; set; } = new();
    /// <summary>
    /// Runtime environment profile options — the host facts VBA semantics depend on.
    /// </summary>
    /// <remarks>
    /// A session's environment profile is made when the session starts: a change is the next session's.
    /// </remarks>
    [Setting(SettingReach.NextStart)]
    public SdkEnvironmentOptions Environment { get; set; } = new();
    /// <summary>
    /// Code formatting options: the indenter settings Rubberduck has, and what formats and completes code as it is typed.
    /// </summary>
    /// <remarks>
    /// These settings take effect with the formatter, which reads them each time it formats; until the formatter is part of the platform they are kept and passed to it,
    /// and change nothing in a document.
    /// </remarks>
    public SdkFormattingOptions Formatting { get; set; } = new();
    /// <summary>
    /// Code analysis options: what the analyzers of the platform and of its extensions report.
    /// </summary>
    /// <remarks>
    /// A change takes effect with the next analysis of a document, while the platform runs.
    /// </remarks>
    public SdkAnalysisOptions Analysis { get; set; } = new();
    /// <summary>
    /// Inlay hint options: the places an editor shows what the code means without saying it, each on or off.
    /// </summary>
    /// <remarks>
    /// A change takes effect with the next hints a client asks for, while the platform runs.
    /// </remarks>
    public SdkInlayHintOptions InlayHints { get; set; } = new();

    /// <summary>
    /// The audit log: what it records of a call's arguments, and where its entries go (<see cref="Auditing.IAuditLog"/>).
    /// </summary>
    /// <remarks>
    /// Only the platform's settings file sets it (<see cref="SettingReach.Platform"/>): where the audit goes, and what it records, is the administrator's
    /// alone. Which calls it records, the execution policy says (<see cref="SdkEnvironmentOptions.ExecutionPolicy"/>).
    /// </remarks>
    [Setting(SettingReach.Platform)]
    public SdkAuditOptions Audit { get; set; } = new();
}

/// <summary>
/// Runtime environment settings, bound from <c>appsettings.json</c>. These become the session's
/// <c>RuntimeEnvironmentProfile</c>.
/// </summary>
public record class SdkEnvironmentOptions
{
    /// <summary>
    /// The engine a program runs with when its configuration names none: the default of <see cref="ExecutionEngine"/>, and of a
    /// <see cref="Runtime.RuntimeEnvironmentProfile"/> made without one.
    /// </summary>
    /// <remarks>
    /// <see cref="Runtime.Abstract.Execution.VBExecutionEngine.Compiled"/>: a procedure that compiled code cannot run is interpreted, so a program runs in either
    /// engine alike. The <c>ExecutionEngine</c> of the platform's <c>RDCore.CLI/appsettings.json</c> holds the same value, and a test holds the two to it: a
    /// change of the default changes both.
    /// </remarks>
    public const Runtime.Abstract.Execution.VBExecutionEngine DefaultExecutionEngine = Runtime.Abstract.Execution.VBExecutionEngine.Compiled;

    /// <summary>
    /// The locale identifier of an environment whose settings set none: <c>1033</c> (en-US), the locale of the default regional settings
    /// (<see cref="Runtime.RegionalSettings.Default"/>).
    /// </summary>
    public const int DefaultLcid = 1033;

    /// <summary>
    /// <c>true</c> for a 64-bit environment (<c>LongPtr</c> width, the <c>Is64BitEnv</c> conditional-compilation constant, and <c>Win64</c> on Windows and
    /// on a Mac).
    /// </summary>
    public bool Is64Bit { get; set; } = true;
    /// <summary>
    /// <c>true</c> when the <c>Win64</c> conditional-compilation constant is <c>1</c> on 64-bit Windows only. <c>false</c> by default: it is <c>1</c> on a
    /// 64-bit Mac too, as in Excel for Mac, and a hint says so of each <c>Win64</c> a directive reads.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A condition on the bitness of the environment tests <c>Is64BitEnv</c>, which this does not change
    /// (<see cref="Runtime.RuntimeEnvironmentProfile.Win64OnlySetOnWindows"/>).
    /// </para>
    /// <para>
    /// One value for the whole installation: only the deployed configuration of the environment host sets it (<see cref="SettingReach.Deployment"/>), and
    /// neither a user's settings nor a workspace's do. The host states the value its sessions are composed with for each module
    /// (<see cref="Semantics.ModuleSemanticModel.Win64OnlySetOnWindows"/>), and an analyzer reads it there.
    /// </para>
    /// </remarks>
    [Setting(SettingReach.Deployment)]
    public bool Win64OnlySetOnWindows { get; set; }
    /// <summary>
    /// The environment locale identifier: <see cref="DefaultLcid"/> (en-US) unless said otherwise. <c>0</c> means the invariant locale.
    /// </summary>
    public int Lcid { get; set; } = DefaultLcid;
    /// <summary>
    /// The ANSI code page of the text of a file, of non-Unicode <c>Chr</c> / <c>Asc</c> and of <c>StrConv</c>, and the one a module file without a byte
    /// order mark that is not UTF-8 is read and written in (<see cref="RDCore.SDK.Workspace.ModuleFileText"/>). It is a code page an encoding has
    /// (<see cref="RDCore.SDK.Runtime.CodePageEncoding"/>): an environment configured with another is refused.
    /// </summary>
    public int AnsiCodePage { get; set; } = 1252;
    /// <summary>
    /// <c>true</c> when the host supports the <c>Option Compare Database</c> directive (Microsoft Access).
    /// </summary>
    public bool SupportsOptionCompareDatabase { get; set; }
    /// <summary>
    /// The comparison mode <c>Option Compare Database</c> stands for on this platform: <see cref="Model.Symbols.OptionCompare.Text"/>
    /// or <see cref="Model.Symbols.OptionCompare.Binary"/>. Microsoft Access compares by the sort order of the database, which is not
    /// case-sensitive; that is the default.
    /// </summary>
    public Model.Symbols.OptionCompare DatabaseCompare { get; set; } = Model.Symbols.OptionCompare.Text;

    /// <summary>
    /// 🎯 What <c>Erl</c> counts as the line a run-time error was raised at: <c>DocumentLine</c> (the
    /// default - the line the faulting statement is really on) or <c>LineLabel</c> (the last line-number
    /// label before it, bug for bug with MS-VBA).
    /// </summary>
    public Runtime.Abstract.Execution.VBErlLineNumbering ErlLineNumbering { get; set; }

    /// <summary>
    /// What <c>Err.Clear</c> does to the line <c>Erl</c> reports: <c>Reset</c> (the default: <c>0</c>, as
    /// there is no error any more) or <c>Kept</c> (the line of the error it cleared, as MS-VBA does).
    /// </summary>
    public Runtime.Abstract.Execution.VBErlAfterErrClear ErlAfterErrClear { get; set; }

    /// <summary>
    /// 🎯 Whether a <c>Declare</c>'d library import may actually be called. <c>true</c> by default; set it
    /// <c>false</c> to refuse every one of them.
    /// </summary>
    /// <remarks>
    /// The blunt instrument, and deliberately platform-wide: a VBA environment that can call into native
    /// libraries is a way to run arbitrary code, and this is the switch an administrator has that needs no
    /// extension installed to work. Finer-grained answers - per library, per entry point, per caller - are an
    /// <c>IExternalCallInterceptor</c>'s job, and this is the one policy the platform ships with so that the
    /// refusal path is exercised whether or not anybody wrote one.
    /// </remarks>
    [TrustSensitiveSetting]
    public bool AllowDllImports { get; set; } = true;

    /// <summary>
    /// 🎯 Whether a program may create and call the objects of a referenced library, a host application's object model among them. <c>true</c> by default;
    /// set it <c>false</c> to refuse every such call.
    /// </summary>
    /// <remarks>
    /// Its own switch, apart from <see cref="AllowDllImports"/>: automating a spreadsheet and calling an arbitrary export are not the same risk.
    /// Finer-grained answers - per library, per member, per caller - are an <c>IExternalCallInterceptor</c>'s job.
    /// </remarks>
    [TrustSensitiveSetting]
    public bool AllowAutomation { get; set; } = true;

    /// <summary>
    /// The execution policy: for each category of call that reaches outside the program, whether it is made, refused with an error a handler can trap, or
    /// refused with the program stopped, and which of the calls the audit log records (<see cref="Runtime.ExecutionPolicy"/>). Every call is made and none is
    /// recorded by default.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Only the platform's settings file sets it (<see cref="SettingReach.Platform"/>): neither a component's own configuration, a user's settings, a
    /// workspace's, an environment variable nor the command line changes it.
    /// </para>
    /// <para>
    /// Where <see cref="AllowDllImports"/> or <see cref="AllowAutomation"/> is <c>false</c>, the rule of its category is at least
    /// <c>Block</c> (<see cref="Runtime.ExecutionPolicy.Allowing"/>).
    /// </para>
    /// </remarks>
    [Setting(SettingReach.Platform)]
    public SdkExecutionPolicyOptions ExecutionPolicy { get; set; } = new();

    /// <summary>
    /// 🎯 Whether <c>SaveSetting</c>, <c>GetSetting</c>, <c>GetAllSettings</c> and <c>DeleteSetting</c> use the <em>Windows Registry</em>
    /// (<c>HKEY_CURRENT_USER\Software\VB and VBA Program Settings</c>), as MS-VBA does. <c>false</c> by default: they use the <em>workspace application
    /// settings</em> (the workspace's <c>appsettings.json</c>), like <c>GetJsonSetting</c>.
    /// </summary>
    /// <remarks>
    /// Only Windows has a registry: elsewhere this is ignored, and the workspace application settings are used either way.
    /// </remarks>
    [TrustSensitiveSetting]
    public bool LegacyRegistrySettings { get; set; }

    /// <summary>
    /// 🎯 The regional settings a number or a date is written by as a <c>String</c>, and a <c>String</c> read by as one
    /// (<see cref="Runtime.RegionalSettings"/>): en-US unless said otherwise, whatever the machine's are.
    /// </summary>
    public SdkRegionalOptions Regional { get; set; } = new();

    /// <summary>
    /// 🎯 What runs the code of a program: <c>Interpreter</c> or <c>Compiled</c> (IL where every instruction of a procedure can be compiled, the interpreter
    /// elsewhere); <see cref="DefaultExecutionEngine"/> unless said otherwise.
    /// </summary>
    public Runtime.Abstract.Execution.VBExecutionEngine ExecutionEngine { get; set; } = DefaultExecutionEngine;

    /// <summary>
    /// 🎯 Whether a program is built to be debugged or to be run: <c>Debug</c> (the default) or <c>Release</c>, in which a <c>Stop</c> statement ends the
    /// program as <c>End</c> does. It is the default of the built-in <c>DEBUG</c> constant, which a project <c>#Const</c> still overrides.
    /// </summary>
    public Runtime.Abstract.Execution.VBBuildConfiguration Configuration { get; set; }

    /// <summary>
    /// 🎯 Whether a release build leaves out every <c>Debug.Print</c> and <c>Debug.Assert</c>, their arguments unevaluated: <c>false</c> (the default) keeps
    /// them, and they run as in a debug build. A debug build keeps them either way.
    /// </summary>
    public bool ReleaseDropsDebugStatements { get; set; }
}

/// <summary>
/// The regional settings of the platform, bound from <c>appsettings.json</c> (<see cref="SdkEnvironmentOptions.Regional"/>); en-US unless said otherwise.
/// </summary>
public record class SdkRegionalOptions
{
    /// <summary>
    /// The language of the platform's user interface, as a culture name (<c>en</c>, <c>fr</c>, <c>fr-CA</c>): empty by default, for the machine's.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It is the language of every message of every component: the client's, the language server's and those of the components it starts. It is only the
    /// language: how a number or a date is written and read stays with the other regional settings, and the session's <see cref="SdkEnvironmentOptions.Lcid"/>
    /// still decides how text compares and what <c>Format</c> writes. It is applied when a component starts (<see cref="UserInterfaceLanguage"/>), and is
    /// never a part of <see cref="ToSettings"/>.
    /// </para>
    /// <para>
    /// A name that is no culture the platform knows leaves the machine's language, with a warning. The platform's messages are in English and French: a
    /// culture of another language (<c>de</c>) is shown in English, by .NET's resource fallback, and says so once.
    /// </para>
    /// </remarks>
    public string Language { get; set; } = string.Empty;

    /// <summary>
    /// What separates the whole part of a number from its fraction: <c>.</c> by default.
    /// </summary>
    public string DecimalSymbol { get; set; } = Runtime.RegionalSettings.Default.DecimalSymbol;

    /// <summary>
    /// What groups the digits of a number: <c>,</c> by default.
    /// </summary>
    public string DigitGroupingSymbol { get; set; } = Runtime.RegionalSettings.Default.DigitGroupingSymbol;

    /// <summary>
    /// What a number may be written with, as an amount of money: <c>$</c> by default.
    /// </summary>
    public string CurrencySymbol { get; set; } = Runtime.RegionalSettings.Default.CurrencySymbol;

    /// <summary>
    /// The last year a year written with one or two digits can be: <c>2049</c> by default.
    /// </summary>
    public int TwoDigitYearMax { get; set; } = Runtime.RegionalSettings.Default.TwoDigitYearMax;

    /// <summary>
    /// The Short Date format a date is written in: <c>M/d/yyyy</c> by default.
    /// </summary>
    public string ShortDatePattern { get; set; } = Runtime.RegionalSettings.Default.ShortDatePattern;

    /// <summary>
    /// The Long Time format a time is written in: <c>h:mm:ss tt</c> by default.
    /// </summary>
    public string LongTimePattern { get; set; } = Runtime.RegionalSettings.Default.LongTimePattern;

    /// <summary>
    /// What a time before noon is written with: <c>AM</c> by default.
    /// </summary>
    public string AMDesignator { get; set; } = Runtime.RegionalSettings.Default.AMDesignator;

    /// <summary>
    /// What a time from noon on is written with: <c>PM</c> by default.
    /// </summary>
    public string PMDesignator { get; set; } = Runtime.RegionalSettings.Default.PMDesignator;

    /// <summary>
    /// The settings these options say.
    /// </summary>
    public Runtime.RegionalSettings ToSettings() => new(DecimalSymbol, DigitGroupingSymbol, CurrencySymbol, TwoDigitYearMax)
    {
        ShortDatePattern = ShortDatePattern,
        LongTimePattern = LongTimePattern,
        AMDesignator = AMDesignator,
        PMDesignator = PMDesignator,
    };
}

public record class SdkServerAppOptions
{
    /// <summary>
    /// The platform server component type for this application.
    /// </summary>
    public CoreServerComponent Component { get; set; } = CoreServerComponent.Extension;
}

/// <summary>
/// Server-level configuration settings, bound from <c>appsettings.json</c> or overridden from command-line arguments.
/// </summary>
public record class SdkServerOptions
{
    /// <summary>
    /// The process ID of the client process that starts a LSP server process.
    /// </summary>
    /// <remarks>
    /// 🧩 For an extension, the <c>ClientProcessID</c> is the process ID of the <em>language server</em> application.
    /// </remarks>
    [Setting(SettingReach.Deployment)]
    public int ClientProcessId { get; set; }
    /// <summary>
    /// The minimum Microsoft.Extensions.Logging.LogLevel of a trace message that makes it through to the trace output.
    /// </summary>
    public LogLevel TraceLevel { get; set; }
    /// <summary>
    /// Whether verbose messages are generated or not.<br/>
    /// 🧩 Applications may configure the content of their verbose messages in more details.
    /// </summary>
    /// <remarks>
    /// ⚠️ Verbose messages may contain <strong>relatively sensitive information</strong> such as document locations, symbol names, and execution stack traces.<br/>
    /// ⚠️ Verbose messages are <strong>NEVER</strong> to be transmitted via any kind of telemetry.
    /// </remarks>
    public bool Verbose { get; set; }
    /// <summary>
    /// How a source-file path in error / stack-trace detail is rewritten before that text is
    /// packaged into a DTO and sent to another process. Defaults to
    /// <see cref="SourcePathScrubMode.RepoRelative"/>.
    /// </summary>
    /// <remarks>
    /// A PDB build (the dev platform is <c>Debug</c>; a <c>Release</c> publish still emits portable
    /// PDBs) puts the build machine's directory layout and user name into a caught exception's text.
    /// A defensive net — it does not affect the unredacted copy written to the process log.
    /// </remarks>
    public SourcePathScrubMode WireErrorDetail { get; set; } = SourcePathScrubMode.RepoRelative;
    /// <summary>
    /// The <strong>number of seconds</strong> a client will await a server connection before a connection is aborted.
    /// </summary>
    [Setting(SettingReach.NextStart), Range(0, int.MaxValue)]
    public int ConnectTimeoutSeconds { get; set; }
    /// <summary>
    /// The <strong>number of seconds</strong> a server that a client started may take to answer <c>initialize</c> before the client gives up and shuts
    /// it down; <see cref="RDCore.SDK.Client.Connection.ChildConnection.DefaultInitializeTimeoutSeconds"/> (120) when it is <c>0</c>, the default.
    /// </summary>
    /// <remarks>
    /// 👉 The time the client spends answering what the server asks it meanwhile does not count
    /// (<see cref="RDCore.SDK.Client.Connection.ChildConnectionRequest.InitializeTimeoutSeconds"/>).
    /// </remarks>
    [Setting(SettingReach.NextStart), Range(0, int.MaxValue)]
    public int InitializeTimeoutSeconds { get; set; }
    /// <summary>
    /// The <strong>number of seconds</strong> between health check pings.
    /// </summary>
    /// <remarks>
    /// 👉 Determines how long the server process remains orphaned before initiating a shutdown when the client process that owns it fails to respond, for example if it crashes or is otherwise abruptly terminated.
    /// </remarks>
    [Setting(SettingReach.NextStart), Range(0, int.MaxValue)]
    public int HealthCheckIntervalSeconds { get; set; }
    /// <summary>
    /// The <strong>number of seconds</strong> the server waits for an <c>Exit</c> notification from the client after it receives a <c>Shutdown</c> request:
    /// <c>5</c> by default, the time a client waits for its child to exit
    /// (<see cref="RDCore.SDK.Client.Connection.ChildConnectionRequest.ShutdownTimeoutSeconds"/>).
    /// </summary>
    /// <remarks>
    /// 👉 The server process <em>exit code</em> depends on whether the <c>Exit</c> notification was received after processing a <c>Shutdown</c> request.
    /// A timeout under a second is a second: the server waits as long for its own hosted services to stop.
    /// </remarks>
    [Setting(SettingReach.NextStart), Range(0, int.MaxValue)]
    public int ShutdownTimeoutSeconds { get; set; } = 5;

    // what the server waits for an Exit after a Shutdown, and for its own stopping: a second at the least, so that a timeout of 0 still lets an Exit that
    // follows at once come in.
    internal TimeSpan ShutdownTimeout => TimeSpan.FromSeconds(Math.Max(1, ShutdownTimeoutSeconds));

    /// <summary>
    /// How many times a supervised child connection is restarted after it fails unexpectedly, before the failure is escalated.
    /// </summary>
    [Setting(SettingReach.NextStart), Range(0, int.MaxValue)]
    public int MaxRestartAttempts { get; set; } = 3;
    /// <summary>
    /// The base delay, in milliseconds, before the first restart attempt. Doubles per attempt, capped at <see cref="RestartBackoffMaxMs"/>.
    /// </summary>
    [Setting(SettingReach.NextStart), Range(0, int.MaxValue)]
    public int RestartBackoffBaseMs { get; set; } = 500;
    /// <summary>
    /// The maximum delay, in milliseconds, between restart attempts.
    /// </summary>
    [Setting(SettingReach.NextStart), Range(0, int.MaxValue)]
    public int RestartBackoffMaxMs { get; set; } = 10_000;
    /// <summary>
    /// ⚠️ Allows the server platform to load <strong>unsigned plug-ins</strong>.
    /// </summary>
    /// <remarks>
    /// 🧩 This is useful for developing plug-ins with a private fork.<br/>
    /// This setting is <strong>read-only</strong> and must be explicitly overridden via a command-line argument.
    /// </remarks>
    [Setting(SettingReach.Deployment)]
    public bool UnsafeDevMode { get; set; }
    /// <summary>
    /// Whether the standard streams of the child processes this server starts are its own to read, instead of the ones it was started with.
    /// </summary>
    /// <remarks>
    /// A child process normally shares the console of the process that starts it. A server whose own standard output carries a protocol (a debug adapter, speaking
    /// <strong>DAP</strong> over <c>stdio</c>) cannot let anything else write to it - one stray line is a corrupt message - nor let anything else read from its input. When
    /// this is set, a child's input is closed, and what it writes is logged at <see cref="LogLevel.Trace"/> and goes nowhere else.
    /// </remarks>
    [Setting(SettingReach.Deployment)]
    public bool CaptureChildOutput { get; set; }
}

/// <summary>
/// Workspace-level configuration settings, bound from <c>appsettings.json</c> or overridden from command-line arguments.
/// </summary>
public record class SdkWorkspaceOptions
{
    private const string _defaultLocation = "%USERAPPDATA%/RDCore/Workspaces";
    private const string _defaultWorkspaceUri = "/Project1";

    /// <summary>
    /// The default location of RDCore workspaces (source files) on disk.
    /// </summary>
    /// <remarks>
    /// 👉 This location is used as a root when the <c>WorkspaceUri</c> is <strong>relative</strong>.
    /// </remarks>
    public string DefaultLocation { get; set; } = _defaultLocation;
    /// <summary>
    /// The location of the workspace to work with if none is supplied.
    /// </summary>
    /// <remarks>
    /// This setting is for <strong>client applications</strong>. The workspace location a LSP server application should work with should be supplied by a command-line argument <em>or</em> as a parameter in the <c>Initialize</c> request.<br/>
    /// 👉 A server that is given none, or an empty one, is started on a scratch workspace of its own (<see cref="Workspace.ScratchWorkspace"/>).
    /// </remarks>
    public string WorkspaceUri { get; set; } = _defaultWorkspaceUri;

    /// <summary>
    /// The identifier of the language the workspace is written in (<see cref="Workspace.SupportedLanguage.Id"/>): <c>vba</c> (RD-VBA, the
    /// default), <c>vb6</c>, <c>basic</c> or <c>vbscript</c>.
    /// </summary>
    /// <remarks>
    /// The language is what the platform's components agree on about the dialect, so a client says it of the servers it starts - and of the
    /// server it connects to, in the <c>initializationOptions</c> of its <c>initialize</c> request
    /// (<see cref="Platform.Protocol.RDCoreInitializationOptions"/>). A client names it there only when it is set; when it is not, the project file's
    /// language is taken (a project imported from a <c>.vbp</c> is Visual Basic 6.0), and this default only when the project names none.
    /// It decides what is built from the workspace: where the variable an undeclared name declares lives
    /// (<see cref="Workspace.SupportedLanguage.ImplicitDeclarationScope"/>), and which statements exist.
    /// The standard library is not one of them: it is <c>VBA</c> whatever the language (<see cref="Runtime.StdLib.StandardLibrary.LibraryName"/>).
    /// </remarks>
    public string Language { get; set; } = Workspace.SupportedLanguages.RDVBA.Id;

    /// <summary>
    /// Whether the language server watches the workspace's files itself, for a client that does not: when <see langword="false"/>, it never does.
    /// </summary>
    /// <remarks>
    /// The client owns the file system. A client that says it watches files (<c>workspace.didChangeWatchedFiles</c>, <strong>LSP 3.17</strong>) tells the
    /// server what changed outside the editor, and the server watches nothing. Only for a client that does not say so does the server watch the workspace's
    /// source files and its <c>.rdproj</c>, and make the workspace what they are when one changes outside the editor. This setting turns that off - a client
    /// that keeps the file system to itself, a share where watching is costly - and a file changed outside the editor is then read when the server next starts.
    /// The setting is read when the workspace is loaded.
    /// </remarks>
    [Setting(SettingReach.NextStart)]
    public bool EnableFileSystemWatchers { get; set; } = true;

    /// <summary>
    /// Whether a file of the workspace may have statements outside its procedures (file-level statements), which run in the order they are written, as a
    /// script's do. A run's entry point is then that code (<see cref="Workspace.ProgramEntryPoint.ScriptName"/>), and not a <c>Sub Main</c>.
    /// </summary>
    /// <remarks>
    /// Off by default: in VBA and VB6 such a statement is a syntax error (<strong>MS-VBAL §5.1</strong>). A language whose files always have them has them
    /// whatever this says (<see cref="Workspace.SupportedLanguage.HasFileLevelStatements"/>), and so does a document of such a language in a workspace of
    /// another (a <c>.vbs</c>): <see cref="AllowsFileLevelStatements"/> says which documents do, and <see cref="AlwaysHasFileLevelStatements"/> which
    /// have them whatever this says.
    /// </remarks>
    [Setting(SettingReach.NextStart)]
    public bool FileLevelStatements { get; set; }

    /// <summary>
    /// Whether a document may have statements outside its procedures: the workspace allows them (<see cref="FileLevelStatements"/>), its language always
    /// has them, or the document is written in a language that always has them (<see cref="Workspace.SupportedLanguage.HasFileLevelStatements"/>), as
    /// <see cref="AlwaysHasFileLevelStatements"/> says. A module that a block of a file declares (<see cref="Workspace.RDCoreDocument.BlockUri"/>) has none:
    /// they are the file's own module's.
    /// </summary>
    /// <param name="document">The document's URI, or its path.</param>
    /// <param name="languageId">
    /// The language the client says the document is written in (the <c>languageId</c> of <c>textDocument/didOpen</c>, <strong>LSP 3.17</strong>
    /// §TextDocumentItem), or <see langword="null"/> when none is known. It decides only for a document that is the source file of no language.
    /// </param>
    /// <returns><see langword="true"/> when its statements outside procedures are the module's own code.</returns>
    /// <exception cref="InvalidOperationException"><see cref="Language"/> is not the identifier of a language the platform serves.</exception>
    public bool AllowsFileLevelStatements(string document, string? languageId = null)
        => FileLevelStatements ? Workspace.RDCoreDocument.FileOf(document).Length == document.Length : AlwaysHasFileLevelStatements(document, languageId);

    /// <summary>
    /// Whether a document has statements outside its procedures whatever <see cref="FileLevelStatements"/> says: its language always has them, or the
    /// document is written in a language that always has them (<see cref="Workspace.SupportedLanguage.HasFileLevelStatements"/>). Such a document is a
    /// script even when it writes no such statement. A module that a block of a file declares (<see cref="Workspace.RDCoreDocument.BlockUri"/>) has none.
    /// </summary>
    /// <remarks>
    /// A document is written in the language its file's extension says, as a <c>.vbs</c> is a script in a workspace of any language. A document that is the
    /// source file of no language, as an <c>untitled:</c> buffer is, is written in the language its client says (<paramref name="languageId"/>).
    /// </remarks>
    /// <param name="document">The document's URI, or its path.</param>
    /// <param name="languageId">
    /// The language the client says the document is written in (the <c>languageId</c> of <c>textDocument/didOpen</c>, <strong>LSP 3.17</strong>
    /// §TextDocumentItem), or <see langword="null"/> when none is known. It decides only for a document that is the source file of no language.
    /// </param>
    /// <returns><see langword="true"/> when the document has them in a workspace with the setting off.</returns>
    /// <exception cref="InvalidOperationException"><see cref="Language"/> is not the identifier of a language the platform serves.</exception>
    public bool AlwaysHasFileLevelStatements(string document, string? languageId = null)
        => Workspace.RDCoreDocument.FileOf(document).Length == document.Length
            && (SupportedLanguage.HasFileLevelStatements
                || (Workspace.SupportedLanguages.All.Any(language => language.IsSourceFile(document))
                    ? Workspace.SupportedLanguages.All.Any(language => language.HasFileLevelStatements && language.IsSourceFile(document))
                    : Workspace.SupportedLanguages.TryGet(languageId, out var said) && said.HasFileLevelStatements));

    /// <summary>
    /// The conditional-compilation constants that the <c>--define</c> arguments define (<see cref="SdkAppCommandLineArgs.Define"/>), by name: each value
    /// is the source text of a constant expression, as a <c>.rdproj</c> <c>#Const</c> writes it (<see cref="Workspace.RDCoreProject.PrecompilerConstants"/>).
    /// </summary>
    /// <remarks>
    /// A constant here wins over the project's of the same name, and either wins over a predefined one. The command line is what sets these: a client passes
    /// them on to each server it starts (<see cref="Client.RDCoreServerProcess"/>), and nothing writes them to the project file.
    /// </remarks>
    [Setting(SettingReach.Deployment)]
    public Dictionary<string, string> Defines { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// A project as the platform's components compose it: its own conditional-compilation constants (a <c>.rdproj</c> <c>#Const</c>), with those of the
    /// command line over them (<see cref="Defines"/>). Nothing is written: the project file keeps its own.
    /// </summary>
    /// <param name="project">The project, as its file says.</param>
    /// <returns><paramref name="project"/> itself when the command line defines nothing; otherwise a copy of it with both sets of constants.</returns>
    public Workspace.RDCoreProject WithDefines(Workspace.RDCoreProject project)
    {
        if (Defines.Count == 0)
        {
            return project;
        }

        var constants = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in project.PrecompilerConstants.Concat(Defines))
        {
            constants[name] = value;
        }

        return project with { PrecompilerConstants = constants };
    }

    /// <summary>
    /// The language <see cref="Language"/> names.
    /// </summary>
    /// <exception cref="InvalidOperationException"><see cref="Language"/> is not the identifier of a language the platform serves.</exception>
    public Workspace.SupportedLanguage SupportedLanguage => Workspace.SupportedLanguages.Get(Language);
}

/// <summary>
/// Platform-level configuration settings, bound from <c>appsettings.json</c>.
/// </summary>
public record class SdkPlatformOptions
{
    private const string _defaultBaseUrl = "https://rubberduckvba.ca";
    private const string _defaultApiEndpoint = "/api";
    private const string _defaultServerExecutable = "../RDCore.LanguageServer/RDCore.LanguageServer.exe";
    private const string _defaultParserExecutable = "../RDCore.Parsing/RDCore.ParseServer.exe";

    /// <summary>
    /// The base URL for the platform's cloud and online services.
    /// </summary>
    [Setting(SettingReach.Deployment)]
    public string BaseWebUrl { get; set; } = _defaultBaseUrl;
    /// <summary>
    /// The URL (relative to the <c>BaseWebUrl</c>) of the backend API.
    /// </summary>
    [Setting(SettingReach.Deployment)]
    public string ApiEndpoint { get; set; } = _defaultApiEndpoint;
    /// <summary>
    /// The location of the RDCore LSP language server executable.
    /// </summary>
    /// <remarks>
    /// 👉 This setting is used by <strong>client applications</strong> to locate the RDCore LSP language server executable.<br/>
    /// </remarks>
    [Setting(SettingReach.Deployment)]
    public string ServerExecutable { get; set; } = _defaultServerExecutable;
    /// <summary>
    /// The location of the RDCore LSP parsing server executable.
    /// </summary>
    /// <remarks>
    /// 👉 This setting is used by the <strong>language server</strong> to locate the RDCore LSP parser executable.<br/>
    /// </remarks>
    [Setting(SettingReach.Deployment)]
    public string ParserExecutable { get; set; } = _defaultParserExecutable;
    /// <summary>
    /// Configures platform-wide transport layer settings.
    /// </summary>
    [Setting(SettingReach.Deployment)]
    public TransportOptions Transport { get; set; } = new();
    /// <summary>
    /// Configures extension settings.
    /// </summary>
    /// <remarks>
    /// ⚠️ An extension runs code of its own, with the platform's rights: which extensions are loaded is a decision about trust.
    /// </remarks>
    [Setting(SettingReach.NextStart), TrustSensitiveSetting]
    public ExtensionsOptions Extensions { get; set; } = new();
}
/// <summary>
/// Platform-level extension settings, bound from <c>appsettings.json</c>.
/// </summary>
public record class ExtensionsOptions
{
    private const string _defaultExtensionsLocation = "Extensions";
    private const string _defaultExtensionManifestName = "extension.manifest.json";

    /// <summary>
    /// The location RDCore extensions are discovered from. Plugins/extensions are identified by a folder containing a RDCore extension manifest.<br/>
    /// </summary>
    [Setting(SettingReach.Deployment)]
    public string Path { get; set; } = _defaultExtensionsLocation;
    /// <summary>
    /// The name of the RDCore extension manifest file.
    /// </summary>
    /// <remarks>
    /// ⚠️ This value is constant.
    /// </remarks>
    public string Manifest { get; } = _defaultExtensionManifestName;
    /// <summary>
    /// A list of allowed extension titles.
    /// </summary>
    /// <remarks>
    /// 👉 RDCore will only load extensions present in this list.
    /// </remarks>
    public List<string> Allowed { get; set; } = ["RDCore.Diagnostics"];
    /// <summary>
    /// A list of blocked extension titles.
    /// </summary>
    /// <remarks>
    /// 👉 RDCore may block a repeatedly problematic extension from being loaded automatically.
    /// </remarks>
    public List<BlockedExtensionOption> Blocked { get; set; } = [];
}

public record class BlockedExtensionOption
{
    public string Title { get; set; } = default!;
    public ExtensionValidationFlags Flags { get; set; }
}

/// <summary>
/// Transport-level configuration. RDCore uses <see cref="ServerTransportLayerMode.NamedPipe"/> by default.
/// </summary>
public record class TransportOptions
{
    private const ServerTransportLayerMode _defaultTranportType = ServerTransportLayerMode.NamedPipe;
    /// <summary>
    /// The type of transport layer (platform-wide).
    /// </summary>
    /// <remarks>
    /// 👉 Only <see cref="ServerTransportLayerMode.NamedPipe"/> is supported for now, but <c>StdIO</c> and <c>Sockets</c> could technically be made to work as well.
    /// </remarks>
    public ServerTransportLayerMode Type { get; set; } = _defaultTranportType;
    /// <summary>
    /// Configuration settings for <em>named pipe</em>-enabled transport.
    /// </summary>
    public NamedPipeTransportOptions PipeConfig { get; set; } = new();
    /// <summary>
    /// Configration settings for <em>socket</em>-enabled transport.
    /// </summary>
    public SocketTransportOptions SocketConfig { get; set; } = new();
}

/// <summary>
/// Configures <em>named pipe</em> transport layer settings.
/// </summary>
/// <remarks>
/// 👉 <strong>Named pipes are inherently local</strong> and the preferred way to establish a communication channel between the platform processes.
/// </remarks>
public record class NamedPipeTransportOptions
{
    private const string _defaultPipeName = "RDCore.SDK.Server.Pipe";
    private const int _defaultMaximumInstances = 1;

    /// <summary>
    /// The base name of the <em>named pipe</em> transport.
    /// </summary>
    /// <remarks>
    /// 🧩 This setting is required in <strong>both <em>client</em> and <em>server</em> applications</strong> and <strong>MUST</strong> be different for each loaded SDK application.
    /// </remarks>
    public string PipeName { get; set; } = null!;
    /// <summary>
    /// The maximum number of pipe instances that can run concurrently.
    /// </summary>
    /// <remarks>
    /// ⚠️ Changing this setting without proper support for it could <strong>corrupt client/server communications</strong>.
    /// Each server instance should append a random suffix to the pipe name to prevent this,
    /// otherwise there needs to be a mechanism (mutex) to prevent multiple instances of the server application from being started.
    /// </remarks>
    //[Option('i', "instances", Group = "pipe", Default = _defaultMaximumInstances)]
    public int MaximumInstances { get; set; } = _defaultMaximumInstances;
}
/// <summary>
/// Configures <em>socket</em> transport layer options.
/// </summary>
/// <remarks>
/// ⚠️ Sockets are NOT inherently local and therefore <strong>may be blocked by policy and/or firewalls</strong>. They do open up some interesting possibilities though.
/// </remarks>
public record class SocketTransportOptions
{
    private const int _defaultPort = 56789;
    /// <summary>
    /// The port to use for cross-process JSON-RPC LSP communications.
    /// </summary>
    /// <remarks>
    /// 👉 Recommended range would be <c>49152-65535</c> for ephemeral sockets (dev), or <c>1024-49151</c> for registered sockets (prod).
    /// </remarks>
    public int Port { get; set; } = _defaultPort;
}
