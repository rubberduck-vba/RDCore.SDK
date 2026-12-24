using RDCore.SDK.Runtime.Abstract.Execution;
using System.Globalization;
using System.Text;

namespace RDCore.SDK.Runtime;

/// <summary>
/// An immutable description of the host environment an execution session runs in: the facts VBA semantics depend on that are neither in the source nor
/// derivable from it.
/// </summary>
/// <remarks>
/// Supplied by the environment host (from <c>appsettings.json</c>, overridable by the host). Design time and tests use <see cref="Default"/>.
/// </remarks>
/// <param name="Is64Bit">
/// Whether the environment is 64-bit: the bitness of the environment host's process. It decides the width of <c>LongPtr</c>, the
/// <c>Is64BitEnv</c> conditional-compilation constant, and <c>Win64</c> on the operating systems where it can be <c>1</c>.
/// </param>
/// <param name="Lcid">The environment LCID, which gives <see cref="Culture"/>; <c>0</c> for the invariant locale.</param>
/// <param name="AnsiCodePage">
/// The ANSI code page: what a character is as one or two bytes outside a <c>String</c>'s own data, in the text of a file and in the non-Unicode
/// behaviour of <c>Chr</c> and <c>Asc</c>. A <c>Byte()</c> let-coerced to or from a <c>String</c> takes its UTF-16 data as it is, with no code page
/// (<strong>MS-VBAL §5.5.1.2.6</strong>).
/// </param>
/// <param name="SupportsOptionCompareDatabase">Whether the host supports the <c>Option Compare Database</c> directive (Microsoft Access).</param>
/// <param name="DatabaseCompare">
/// The comparison mode <c>Option Compare Database</c> stands for, which MS-VBAL leaves unspecified (§5.2.1.1); <c>Text</c> unless said otherwise.
/// </param>
/// <param name="ErlLineNumbering">What <c>Erl</c> counts as the line a run-time error was raised at; the document line unless said otherwise.</param>
/// <param name="AllowDllImports">Whether a <c>Declare</c>'d library import may be called; <c>true</c> unless said otherwise.</param>
/// <param name="AllowAutomation">Whether a program may create and call the objects of a referenced library, a host application among them; <c>true</c> unless said otherwise.</param>
/// <param name="SourceLanguage">
/// The language the code is written in: what the environment is a dialect of, and so which symbols and statements exist; RD-VBA unless said otherwise
/// (<see cref="Language"/>).
/// </param>
/// <param name="LegacyRegistrySettings">
/// Whether the legacy settings members (<c>SaveSetting</c>, <c>GetSetting</c>, <c>GetAllSettings</c>, <c>DeleteSetting</c>) use the Windows Registry, as
/// MS-VBA does, rather than the workspace application settings; <c>false</c> unless said otherwise. Only Windows has a registry: elsewhere the workspace
/// application settings are used whatever this says (<strong>RD-VBAL §2.1.1</strong>).
/// </param>
/// <param name="RegionalSettings">The regional settings a number or a date is written by as a string, and a string read by as one; en-US (<see cref="Runtime.RegionalSettings.Default"/>) unless said otherwise.</param>
/// <param name="ExecutionEngine">What runs the code of a program; <see cref="Server.Configuration.SdkEnvironmentOptions.DefaultExecutionEngine"/> unless said otherwise.</param>
/// <param name="Configuration">
/// Whether a program is built to be debugged or to be run; a debug build unless said otherwise. It is the default of the built-in <c>DEBUG</c>
/// conditional-compilation constant, which a project <c>#Const</c> or a command-line define overrides.
/// </param>
/// <param name="ReleaseDropsDebugStatements">
/// Whether a release build leaves out every <c>Debug.Print</c> and <c>Debug.Assert</c>, their arguments unevaluated; <c>false</c> unless said otherwise.
/// A debug build keeps them whatever this says.
/// </param>
/// <param name="ErlAfterErrClear">What <c>Err.Clear</c> does to the line <c>Erl</c> reports; it resets it unless said otherwise.</param>
/// <param name="OperatingSystem">
/// The operating system the environment runs on; Windows unless said otherwise (<see cref="Running"/> is the one this process runs on). It decides the
/// built-in <c>Win32</c>, <c>Mac</c> and <c>Linux</c> conditional-compilation constants, and with <paramref name="Is64Bit"/>, <c>Win64</c>
/// (<see cref="PredefinedConditionalConstants.Of(RuntimeEnvironmentProfile)"/>).
/// </param>
/// <param name="Win64OnlySetOnWindows">
/// Whether <c>Win64</c> is <c>1</c> on 64-bit Windows only; <c>false</c> unless said otherwise, and then it is <c>1</c> on a 64-bit Mac too, as in Excel
/// for Mac. A condition on the bitness of the environment tests <c>Is64BitEnv</c>, which this does not change.
/// </param>
/// <param name="Policy">
/// The execution policy; <see cref="Runtime.ExecutionPolicy.Default"/> unless said otherwise. <paramref name="AllowDllImports"/> and
/// <paramref name="AllowAutomation"/> apply over it (<see cref="ExecutionPolicy"/>).
/// </param>
public sealed record class RuntimeEnvironmentProfile(
    bool Is64Bit,
    int Lcid,
    int AnsiCodePage,
    bool SupportsOptionCompareDatabase,
    Model.Symbols.OptionCompare DatabaseCompare = Model.Symbols.OptionCompare.Text,
    Abstract.Execution.VBErlLineNumbering ErlLineNumbering = Abstract.Execution.VBErlLineNumbering.DocumentLine,
    bool AllowDllImports = true,
    Workspace.SupportedLanguage? SourceLanguage = null,
    bool AllowAutomation = true,
    bool LegacyRegistrySettings = false,
    RegionalSettings? RegionalSettings = null,
    VBExecutionEngine ExecutionEngine = Server.Configuration.SdkEnvironmentOptions.DefaultExecutionEngine,
    VBBuildConfiguration Configuration = VBBuildConfiguration.Debug,
    bool ReleaseDropsDebugStatements = false,
    VBErlAfterErrClear ErlAfterErrClear = VBErlAfterErrClear.Reset,
    VBOperatingSystem OperatingSystem = VBOperatingSystem.Windows,
    bool Win64OnlySetOnWindows = false,
    ExecutionPolicy? Policy = null)
{
    // the two switches as they were given, which the policy applies; the properties of the same names read the policy.
    private readonly bool _allowDllImports = AllowDllImports;
    private readonly bool _allowAutomation = AllowAutomation;

    /// <summary>
    /// The ANSI code page of the text of a file and of <c>Chr</c> / <c>Asc</c>: one an encoding has (<see cref="CodePageEncoding"/>), or the profile is
    /// refused.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The code page is not one an encoding has; the message names it.</exception>
    public int AnsiCodePage
    {
        get;
        init
        {
            field = value;
            AnsiEncoding = CodePageEncoding.Of(value);
        }
    } = AnsiCodePage;

    /// <summary>
    /// The execution policy of the session: for each category of call that reaches outside the program, whether it is made, and whether the audit log
    /// records it. It never changes while the session runs.
    /// </summary>
    /// <remarks>
    /// <see cref="Policy"/>, or <see cref="Runtime.ExecutionPolicy.Default"/>, with the two switches applied (<see cref="Runtime.ExecutionPolicy.Allowing"/>):
    /// where <see cref="AllowDllImports"/> or <see cref="AllowAutomation"/> was given as <see langword="false"/>, the rule of its category is at least
    /// <see cref="ExecutionPolicyMode.Block"/>.
    /// </remarks>
    public ExecutionPolicy ExecutionPolicy => (Policy ?? ExecutionPolicy.Default).Allowing(_allowDllImports, _allowAutomation);

    /// <summary>
    /// Whether <see cref="ExecutionPolicy"/> makes the call of a library import: <see langword="false"/> when its rule of
    /// <see cref="ExecutionCategory.LibraryImports"/> blocks or halts it. Given as <see langword="false"/>, it makes that rule at least
    /// <see cref="ExecutionPolicyMode.Block"/>; given as <see langword="true"/>, it leaves the rule as it is.
    /// </summary>
    [Obsolete("Read ExecutionPolicy.LibraryImports, which says whether a call is blocked or halted and whether it is audited.")]
    public bool AllowDllImports
    {
        get => ExecutionPolicy.LibraryImports.Mode == ExecutionPolicyMode.Allow;
        init => _allowDllImports = value;
    }

    /// <summary>
    /// Whether <see cref="ExecutionPolicy"/> makes the calls of an automation server's objects: <see langword="false"/> when its rule of
    /// <see cref="ExecutionCategory.Automation"/> blocks or halts it. Given as <see langword="false"/>, it makes that rule at least
    /// <see cref="ExecutionPolicyMode.Block"/>; given as <see langword="true"/>, it leaves the rule as it is.
    /// </summary>
    [Obsolete("Read ExecutionPolicy.Automation, which says whether a call is blocked or halted and whether it is audited.")]
    public bool AllowAutomation
    {
        get => ExecutionPolicy.Automation.Mode == ExecutionPolicyMode.Allow;
        init => _allowAutomation = value;
    }

    /// <summary>
    /// The operating system this process runs on: what the environment host's profile says (<see cref="From"/>).
    /// </summary>
    public static VBOperatingSystem Running { get; } =
        global::System.OperatingSystem.IsWindows() ? VBOperatingSystem.Windows
        : global::System.OperatingSystem.IsMacOS() || global::System.OperatingSystem.IsMacCatalyst() ? VBOperatingSystem.MacOS
        : global::System.OperatingSystem.IsLinux() ? VBOperatingSystem.Linux
        : VBOperatingSystem.Other;

    /// <summary>
    /// The regional settings of Let-coercion to and from <c>String</c> (<strong>MS-VBAL §5.5.1.2.4</strong>): a number or a date is written by them, and a
    /// <c>String</c> read by them as a number or a date. The decimal, digit grouping and currency symbols, the Short Date and Long Time formats, and the
    /// window of two-digit years are in; en-US unless the platform's configuration says otherwise.
    /// </summary>
    /// <remarks>
    /// One source for both directions, as MS-VBA's is the machine's regional settings: a value written as text reads back as the same value.
    /// </remarks>
    public RegionalSettings Regional => RegionalSettings ?? Runtime.RegionalSettings.Default;

    /// <summary>
    /// The language the code is written in: what the environment is a dialect of, and so which symbols and statements exist; RD-VBA unless
    /// <see cref="SourceLanguage"/> says otherwise. It is not derivable from the source, which is why it is a fact of the environment.
    /// </summary>
    public Workspace.SupportedLanguage Language => SourceLanguage ?? Workspace.SupportedLanguages.RDVBA;

    /// <summary>
    /// A 64-bit Windows, en-US, Windows-1252, no-<c>Option Compare Database</c> profile for
    /// design-time and tests, whatever the operating system they run on.
    /// </summary>
    public static RuntimeEnvironmentProfile Default { get; } = new RuntimeEnvironmentProfile(
        Is64Bit: true,
        Lcid: Server.Configuration.SdkEnvironmentOptions.DefaultLcid,
        AnsiCodePage: 1252,
        SupportsOptionCompareDatabase: false);

    /// <summary>
    /// Builds a profile from a component's settings as they stand: its <c>Environment</c> settings, for code written in <paramref name="language"/>, or else
    /// in the language its workspace is written in (<see cref="Server.Configuration.SdkWorkspaceOptions.SupportedLanguage"/>), on the operating system this
    /// process runs on (<see cref="Running"/>).
    /// </summary>
    /// <param name="options">The component's settings.</param>
    /// <param name="language">The language the code is written in; the workspace's when <see langword="null"/>.</param>
    /// <remarks>
    /// A workspace's settings file can set the <c>Environment</c> settings and the language, and a component takes the settings of the folder its client
    /// opens when that is not the one it was started on. A profile built when the component starts is that of the folder it was started on; one built when
    /// its client has named the workspace is that workspace's.
    /// </remarks>
    public static RuntimeEnvironmentProfile Of(Server.Configuration.SdkAppOptions options, Workspace.SupportedLanguage? language = null)
        => Of(options, language, out _);

    // the profile of a component's settings, and what is wrong with the rules of the execution policy's settings, which AppHost logs once for the process.
    internal static RuntimeEnvironmentProfile Of(
        Server.Configuration.SdkAppOptions options, Workspace.SupportedLanguage? language, out IReadOnlyList<ExecutionPolicyIssue> issues)
        => From(options.Environment, language ?? options.Workspace.SupportedLanguage, out issues);

    /// <summary>
    /// Builds a profile from bound <c>appsettings.json</c> options, for code written in <paramref name="language"/>, on the operating system this process
    /// runs on (<see cref="Running"/>).
    /// </summary>
    /// <param name="options">The <c>Environment</c> settings of the platform.</param>
    /// <param name="language">The language the code is written in; RD-VBA when <see langword="null"/>.</param>
    public static RuntimeEnvironmentProfile From(Server.Configuration.SdkEnvironmentOptions options, Workspace.SupportedLanguage? language = null)
        => From(options, language, out _);

    // the profile, and what is wrong with the rules of the execution policy's settings, which AppHost logs once for the process.
    internal static RuntimeEnvironmentProfile From(
        Server.Configuration.SdkEnvironmentOptions options, Workspace.SupportedLanguage? language, out IReadOnlyList<ExecutionPolicyIssue> issues)
        => new(options.Is64Bit, options.Lcid, options.AnsiCodePage, options.SupportsOptionCompareDatabase, options.DatabaseCompare,
            options.ErlLineNumbering, options.AllowDllImports, language, options.AllowAutomation,
            options.LegacyRegistrySettings, options.Regional.ToSettings(), options.ExecutionEngine, options.Configuration,
            options.ReleaseDropsDebugStatements, options.ErlAfterErrClear, Running, options.Win64OnlySetOnWindows,
            options.ExecutionPolicy.ToPolicy(out issues));

    /// <summary>
    /// The <see cref="CultureInfo"/> of <see cref="Lcid"/>: what <c>Option Compare Text</c>, <c>Like</c>, case conversion and <c>Format$</c> given a format
    /// go by.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Not how a value is Let-coerced to or from a <c>String</c>: a number or a date is written and read by <see cref="Regional"/>, which is the
    /// platform's and not the culture's, so that what <c>CStr</c> writes, <c>CDbl</c> and <c>CDate</c> read back.
    /// </para>
    /// <para>
    /// The culture is found on the first read and held: the profile's <see cref="Lcid"/> never changes, so every read gives the culture of that
    /// <see cref="Lcid"/>, and <see cref="CultureInfo.InvariantCulture"/> for <c>0</c>. A copy made with another <see cref="Lcid"/> (a <c>with</c>
    /// expression) holds its own. An <see cref="Lcid"/> that names no culture throws on each read, as <see cref="CultureInfo.GetCultureInfo(int)"/>
    /// does, and nothing is held for it. What is held takes no part in the record's equality.
    /// </para>
    /// </remarks>
    public CultureInfo Culture => _culture.Of(Lcid);

    // the culture of the profile's Lcid, held from the first read. A copy of the record (with) shares the holder, which is why it is keyed by the Lcid.
    private readonly HeldCulture _culture = new();

    private sealed class HeldCulture
    {
        private Held? _held;

        public CultureInfo Of(int lcid)
        {
            var held = _held;
            if (held is null || held.Lcid != lcid)
            {
                held = new Held(lcid, lcid == 0 ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(lcid));
                _held = held;
            }

            return held.Culture;
        }

        // the culture follows from the Lcid, which the record compares: every profile has a holder, and holders are equal whatever they hold.
        public override bool Equals(object? obj) => obj is HeldCulture;

        public override int GetHashCode() => 0;

        private sealed record Held(int Lcid, CultureInfo Culture);
    }

    /// <summary>
    /// The <see cref="Encoding"/> of <see cref="AnsiCodePage"/>: the one encoding the session's files and the standard library's character codes share, so
    /// that the two cannot disagree about what a byte is.
    /// </summary>
    /// <remarks>The encoding <see cref="CodePageEncoding.Of"/> has for <see cref="AnsiCodePage"/>.</remarks>
    public Encoding AnsiEncoding { get; private set; } = CodePageEncoding.Of(AnsiCodePage);
}
