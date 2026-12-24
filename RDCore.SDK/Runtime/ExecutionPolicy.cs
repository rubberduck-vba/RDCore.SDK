using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace RDCore.SDK.Runtime;

/// <summary>
/// What a call reaches outside the program: the category of a member, which the platform's execution policy decides by (<see cref="ExecutionPolicy"/>).
/// </summary>
/// <remarks>
/// Every call has exactly one category: a member's, or, for a member whose calls differ by their arguments (an <c>Open</c> for reading or for writing),
/// the call's own. A member that nobody marks is <see cref="Workspace"/>, the default value.
/// </remarks>
public enum ExecutionCategory
{
    /// <summary>
    /// The workspace's own code, and every member that reaches nothing outside the session (<c>Mid$</c>, <c>ChDir</c>, <c>MacScript</c>): never subject to
    /// the policy, never audited, and not in its settings.
    /// </summary>
    Workspace = 0,

    /// <summary>
    /// A call of a procedure a <c>Declare</c> statement imports from a native library.
    /// </summary>
    LibraryImports,

    /// <summary>
    /// The creation of an object of a library an automation server holds (<c>New Excel.Application</c>, <c>CreateObject</c>, <c>GetObject</c>), and any call on
    /// one. A library the platform implements itself is not automation.
    /// </summary>
    Automation,

    /// <summary>
    /// The start of another program: <c>Shell</c>.
    /// </summary>
    ProcessLaunch,

    /// <summary>
    /// What reaches the window of another application: <c>SendKeys</c>, <c>AppActivate</c>.
    /// </summary>
    Keystrokes,

    /// <summary>
    /// A change to the file system: <c>Kill</c>, <c>FileCopy</c>, <c>MkDir</c>, <c>RmDir</c>, <c>SetAttr</c>, <c>Name</c>, an <c>Open</c> for writing, and
    /// the members of the platform's libraries that do the same.
    /// </summary>
    FileSystemWrite,

    /// <summary>
    /// A read of the file system: <c>Dir</c>, <c>FileLen</c>, <c>FileDateTime</c>, <c>GetAttr</c>, an <c>Open</c> for <c>Input</c>, and the members of the
    /// platform's libraries that do the same.
    /// </summary>
    FileSystemRead,

    /// <summary>
    /// The Windows Registry: the settings members (<c>SaveSetting</c>, <c>GetSetting</c>, <c>GetAllSettings</c>, <c>DeleteSetting</c>) where
    /// <see cref="RuntimeEnvironmentProfile.LegacyRegistrySettings"/> puts them in it.
    /// </summary>
    Registry,

    /// <summary>
    /// The environment variables of the process: <c>Environ</c>, <c>Environ$</c>.
    /// </summary>
    Environment,

    /// <summary>
    /// What reaches a server over the network: a request to a web server, a connection to a database server. A server reached through a local socket counts,
    /// since it is outside the session whichever way it is reached. A library's provider says which of its members do
    /// (<see cref="Abstract.Execution.IExternalCallProvider.CategoryOf(Abstract.Execution.ExternalCallRequest)"/>).
    /// </summary>
    Network,

    /// <summary>
    /// The system's clipboard, read, written or emptied: what the user copied in another application can be read there.
    /// A library's provider says which of its members do
    /// (<see cref="Abstract.Execution.IExternalCallProvider.CategoryOf(Abstract.Execution.ExternalCallRequest)"/>).
    /// </summary>
    Clipboard,
}

/// <summary>
/// What the execution policy does with a call of a category: make it, or refuse it.
/// </summary>
/// <remarks>
/// The modes are ordered from the least strict to the strictest. Where two rules decide one call, the stricter mode is the one that applies.
/// </remarks>
public enum ExecutionPolicyMode
{
    /// <summary>
    /// The call is made.
    /// </summary>
    Allow = 0,

    /// <summary>
    /// The call is refused with run-time error 70, <em>Permission denied</em>, which an error handler can trap.
    /// </summary>
    Block,

    /// <summary>
    /// The call is refused and the program stops: no error handler runs. A call known before the program runs is a compile error, and the program does
    /// not start.
    /// </summary>
    Halt,
}

/// <summary>
/// Which calls of a category the audit log records.
/// </summary>
public enum ExecutionAuditLevel
{
    /// <summary>
    /// None.
    /// </summary>
    None = 0,

    /// <summary>
    /// The calls the policy refuses.
    /// </summary>
    Refused,

    /// <summary>
    /// Every call, made or refused.
    /// </summary>
    All,
}

/// <summary>
/// What the execution policy does with the calls of one category: its mode, and what the audit log records of them.
/// </summary>
/// <param name="Mode">Whether the calls are made or refused.</param>
/// <param name="Audit">Which of the calls the audit log records.</param>
public readonly record struct ExecutionRule(ExecutionPolicyMode Mode = ExecutionPolicyMode.Allow, ExecutionAuditLevel Audit = ExecutionAuditLevel.None)
{
    /// <summary>
    /// The rule that makes every call and records none: the rule of a category the settings say nothing of, and of <see cref="ExecutionCategory.Workspace"/>.
    /// </summary>
    public static ExecutionRule PassThrough { get; } = new();

    /// <summary>
    /// Whether the rule makes every call and records none, so that a call it decides needs nothing done.
    /// </summary>
    public bool IsPassThrough => Mode == ExecutionPolicyMode.Allow && Audit == ExecutionAuditLevel.None;

    /// <summary>
    /// Whether the rule refuses the calls it decides.
    /// </summary>
    public bool Refuses => Mode != ExecutionPolicyMode.Allow;

    /// <summary>
    /// Whether the audit log records a call this rule decides.
    /// </summary>
    /// <param name="refused">Whether the call was refused.</param>
    public bool Records(bool refused) => Audit == ExecutionAuditLevel.All || (refused && Audit == ExecutionAuditLevel.Refused);

    /// <summary>
    /// This rule, with a mode at least as strict as <paramref name="mode"/>.
    /// </summary>
    /// <param name="mode">The least strict mode the rule may have.</param>
    public ExecutionRule AtLeast(ExecutionPolicyMode mode) => mode > Mode ? this with { Mode = mode } : this;

    /// <summary>
    /// The stricter of this rule and <paramref name="other"/>: the stricter of their modes, and the audit level that records more.
    /// </summary>
    /// <param name="other">The other rule.</param>
    /// <returns>The rule.</returns>
    public ExecutionRule Stricter(ExecutionRule other) => new(Mode > other.Mode ? Mode : other.Mode, Audit > other.Audit ? Audit : other.Audit);
}

/// <summary>
/// The platform's execution policy: for each category of call that reaches outside the program, whether it is made, and whether the audit log records it.
/// </summary>
/// <remarks>
/// <para>
/// A session's policy never changes while it runs (<see cref="RuntimeEnvironmentProfile.ExecutionPolicy"/>), so what it decides of a member
/// can be decided once. Every rule is <see cref="ExecutionRule.PassThrough"/> unless the settings say otherwise
/// (<see cref="Server.Configuration.SdkEnvironmentOptions.ExecutionPolicy"/>).
/// </para>
/// <para>
/// <see cref="FileIO"/> is not a category: a mode other than <see cref="ExecutionPolicyMode.Allow"/> takes the file system out of the session, and every file
/// statement and member refuses with that mode. Where it and the rule of <see cref="ExecutionCategory.FileSystemRead"/> or
/// <see cref="ExecutionCategory.FileSystemWrite"/> both decide a call, the stricter mode applies.
/// </para>
/// <para>
/// <see cref="ExecutionCategory.LibraryImports"/> and <see cref="ExecutionCategory.Automation"/>, whose calls name a target, can have rules of their own
/// for a library, or a member of one, which the platform's settings give (<see cref="Server.Configuration.SdkExecutionRuleOptions.Rules"/>), each at
/// least as strict as the rule it is under. A call's rule is the strictest of every rule that matches it
/// (<see cref="RuleFor(ExecutionCategory, ExecutionTarget?, ExecutionTarget?)"/>).
/// </para>
/// </remarks>
public sealed record class ExecutionPolicy
{
    /// <summary>
    /// The policy that makes every call and records none.
    /// </summary>
    public static ExecutionPolicy Default { get; } = new();

    /// <summary>
    /// The rule of <see cref="ExecutionCategory.LibraryImports"/>.
    /// </summary>
    public ExecutionRule LibraryImports { get; init; }

    /// <summary>
    /// The rule of <see cref="ExecutionCategory.Automation"/>.
    /// </summary>
    public ExecutionRule Automation { get; init; }

    /// <summary>
    /// The rule of <see cref="ExecutionCategory.ProcessLaunch"/>.
    /// </summary>
    public ExecutionRule ProcessLaunch { get; init; }

    /// <summary>
    /// The rule of <see cref="ExecutionCategory.Keystrokes"/>.
    /// </summary>
    public ExecutionRule Keystrokes { get; init; }

    /// <summary>
    /// The rule of <see cref="ExecutionCategory.FileSystemWrite"/>.
    /// </summary>
    public ExecutionRule FileSystemWrite { get; init; }

    /// <summary>
    /// The rule of <see cref="ExecutionCategory.FileSystemRead"/>.
    /// </summary>
    public ExecutionRule FileSystemRead { get; init; }

    /// <summary>
    /// The rule of <see cref="ExecutionCategory.Registry"/>.
    /// </summary>
    public ExecutionRule Registry { get; init; }

    /// <summary>
    /// The rule of <see cref="ExecutionCategory.Environment"/>.
    /// </summary>
    public ExecutionRule Environment { get; init; }

    /// <summary>
    /// The rule of <see cref="ExecutionCategory.Network"/>.
    /// </summary>
    public ExecutionRule Network { get; init; }

    /// <summary>
    /// The rule of <see cref="ExecutionCategory.Clipboard"/>.
    /// </summary>
    public ExecutionRule Clipboard { get; init; }

    /// <summary>
    /// Whether the session has a file system: <see cref="ExecutionPolicyMode.Allow"/> gives it one, and any other mode none, every file statement and member
    /// refusing with that mode. Its audit level says which file operations the audit log records.
    /// </summary>
    public ExecutionRule FileIO { get; init; }

    /// <summary>
    /// Why no code runs at all: the platform's settings file is there and was refused, so what its policy says is not known. <see langword="null"/> when
    /// the file was read, or is not there, and the rules decide.
    /// </summary>
    /// <remarks>
    /// What runs code (a program, one of its procedures, a statement of a console) asks this first, and starts nothing when it is not
    /// <see langword="null"/>. No rule stands for it, and nothing takes it away: <see cref="Allowing"/> and <see cref="Stricter"/> keep it, and no
    /// setting gives or removes it.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Server.Configuration.PlatformSettingsRefusal? RefusedSettings { get; init; }

    /// <summary>
    /// The rule of a category: <see cref="ExecutionRule.PassThrough"/> for <see cref="ExecutionCategory.Workspace"/>.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="category"/> is not one of the categories.</exception>
    public ExecutionRule this[ExecutionCategory category] => category switch
    {
        ExecutionCategory.Workspace => ExecutionRule.PassThrough,
        ExecutionCategory.LibraryImports => LibraryImports,
        ExecutionCategory.Automation => Automation,
        ExecutionCategory.ProcessLaunch => ProcessLaunch,
        ExecutionCategory.Keystrokes => Keystrokes,
        ExecutionCategory.FileSystemWrite => FileSystemWrite,
        ExecutionCategory.FileSystemRead => FileSystemRead,
        ExecutionCategory.Registry => Registry,
        ExecutionCategory.Environment => Environment,
        ExecutionCategory.Network => Network,
        ExecutionCategory.Clipboard => Clipboard,
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };

    // the rules of the libraries and members of a category, by the category, then by the canonical library: only categories that have some, and only rules
    // at least as strict as the rule they are under, as ToPolicy checks them, the one way they are made. The keys are canonical and compared ordinally, so
    // the rules are found the same once a built program's image is read back; internal, and serialized all the same.
    [JsonInclude]
    internal ImmutableDictionary<ExecutionCategory, ImmutableDictionary<string, ExecutionLibraryRules>> Rules { get; init; }
        = ImmutableDictionary<ExecutionCategory, ImmutableDictionary<string, ExecutionLibraryRules>>.Empty;

    // the grants of LibraryImports, apart from its rules, which only restrict: the libraries trusted to run in the process that calls them, and the
    // functions of them (library!function), or whole libraries, whose trust is withdrawn. Canonical keys, as the rules'; internal, and serialized all the
    // same.
    [JsonInclude]
    internal ImmutableHashSet<string> TrustedLibraries { get; init; } = [];

    [JsonInclude]
    internal ImmutableHashSet<string> UntrustedFunctions { get; init; } = [];

    /// <summary>
    /// Whether a call of a procedure a <c>Declare</c> statement imports is trusted to run in the process that makes it, rather than in a host of its own:
    /// its library is one the settings trust (<see cref="Server.Configuration.SdkLibraryImportsRuleOptions.TrustedLibraries"/>), and neither its function
    /// nor its library is one whose trust the settings withdraw (<see cref="Server.Configuration.SdkLibraryImportsRuleOptions.UntrustedFunctions"/>).
    /// </summary>
    /// <remarks>
    /// A grant is a permission, apart from the rules: it makes no call that the rules refuse, and <see cref="IsPassThrough"/> does not count it. Where it
    /// runs the call is the host's to decide.
    /// </remarks>
    /// <param name="target">The call's target: its library and entry point (<see cref="ExecutionTarget.Of(Model.Symbols.Abstract.VBTypeMemberSymbol)"/>).</param>
    /// <returns><see langword="true"/> when the call is trusted.</returns>
    public bool Trusts(ExecutionTarget target)
        => TrustedLibraries.Contains(target.Library) && !UntrustedFunctions.Contains(target.Library)
        && (target.Member is null || !UntrustedFunctions.Contains(target.KeyIn(ExecutionCategory.LibraryImports)));

    /// <summary>
    /// Whether every rule, <see cref="FileIO"/>'s included, makes every call and records none, and no category has rules for its libraries or members
    /// (<see cref="HasRules"/>), and code runs (<see cref="RefusedSettings"/>): the policy then needs nothing done for any call.
    /// </summary>
    public bool IsPassThrough => LibraryImports.IsPassThrough && Automation.IsPassThrough && ProcessLaunch.IsPassThrough && Keystrokes.IsPassThrough
        && FileSystemWrite.IsPassThrough && FileSystemRead.IsPassThrough && Registry.IsPassThrough && Environment.IsPassThrough && Network.IsPassThrough
        && Clipboard.IsPassThrough && FileIO.IsPassThrough
        && Rules.IsEmpty
        && RefusedSettings is null;

    /// <summary>
    /// Whether <paramref name="category"/> has rules for its libraries or members: when it has none, its own rule decides every call of it, and a call's
    /// target need not be known.
    /// </summary>
    /// <param name="category">The category.</param>
    public bool HasRules(ExecutionCategory category) => Rules.ContainsKey(category);

    /// <summary>
    /// The strictest mode of <paramref name="category"/>'s rule and of its rules for libraries and members: whether some call of it may be halted.
    /// </summary>
    /// <param name="category">The category.</param>
    public ExecutionPolicyMode StrictestMode(ExecutionCategory category)
    {
        var mode = this[category].Mode;
        if (Rules.TryGetValue(category, out var libraries))
        {
            foreach (var library in libraries.Values)
            {
                mode = library.Rule is { Mode: var own } && own > mode ? own : mode;
                foreach (var member in library.Members.Values)
                {
                    mode = member.Mode > mode ? member.Mode : mode;
                }
            }
        }

        return mode;
    }

    /// <summary>
    /// The rule of a call of <paramref name="category"/>: the strictest (<see cref="ExecutionRule.Stricter"/>) of the category's rule and of every rule of
    /// its libraries and members (<see cref="Server.Configuration.SdkExecutionRuleOptions.Rules"/>) that matches the call's target or its other name: the
    /// library's, and the member's. For <see cref="ExecutionCategory.Automation"/>, a member is also matched by the rule of each of its parts before a
    /// <c>.</c>: <c>application.16</c> by <c>application</c>.
    /// </summary>
    /// <param name="category">The call's category.</param>
    /// <param name="target">The call's target (<see cref="ExecutionTarget.Of(Abstract.Execution.ExternalCallRequest, out ExecutionTarget?)"/>), or
    /// <see langword="null"/> for a call that has none, which the category's rule decides.</param>
    /// <param name="also">The other name of the call's target, or <see langword="null"/>.</param>
    /// <returns>The rule.</returns>
    public ExecutionRule RuleFor(ExecutionCategory category, ExecutionTarget? target, ExecutionTarget? also = null)
        => Decide(category, target, also, out _, out _);

    /// <summary>
    /// The rule of a call of <paramref name="category"/>, as <see cref="RuleFor(ExecutionCategory, ExecutionTarget?, ExecutionTarget?)"/> gives it, and
    /// the key of the rule that sets its mode: among the matching rules with the strictest mode, the most specific, the call's own target before its other
    /// name; <see langword="null"/> where no rule of a library or member is stricter than the category's.
    /// </summary>
    /// <param name="category">The call's category.</param>
    /// <param name="target">The call's target, or <see langword="null"/>.</param>
    /// <param name="also">The other name of the call's target, or <see langword="null"/>.</param>
    /// <param name="key">The key, canonical, as the settings write it: <c>kernel32!virtualalloc</c>, <c>excel.application</c>.</param>
    /// <returns>The rule.</returns>
    public ExecutionRule RuleFor(ExecutionCategory category, ExecutionTarget? target, ExecutionTarget? also, out string? key)
    {
        var rule = Decide(category, target, also, out var library, out var member);
        key = library is null ? null : new ExecutionTarget(library, member).KeyIn(category);
        return rule;
    }

    // the strictest of every matching rule, and the library and member of the one that sets its mode. The rules are visited most specific first, the
    // target's before its other name's, and a later one replaces the one kept only with a stricter mode, so a tie keeps the first.
    private ExecutionRule Decide(ExecutionCategory category, ExecutionTarget? target, ExecutionTarget? also, out string? library, out string? member)
    {
        var rule = this[category];
        var mode = rule.Mode;
        (string? keptLibrary, string? keptMember) = (null, null);
        (library, member) = (null, null);
        if (!Rules.TryGetValue(category, out var libraries))
        {
            return rule;
        }

        foreach (var named in (ReadOnlySpan<ExecutionTarget?>)[target, also])
        {
            if (named is not { } each || !libraries.TryGetValue(each.Library, out var rules))
            {
                continue;
            }

            for (var part = each.Member; part is not null; part = category is ExecutionCategory.Automation ? ParentOf(part) : null)
            {
                if (rules.Members.TryGetValue(part, out var matched))
                {
                    Keep(matched, each.Library, part);
                }
            }

            if (rules.Rule is { } own)
            {
                Keep(own, each.Library, null);
            }
        }

        (library, member) = (keptLibrary, keptMember);
        return rule;

        void Keep(ExecutionRule matched, string matchedLibrary, string? matchedMember)
        {
            rule = rule.Stricter(matched);
            if (matched.Mode > mode)
            {
                (mode, keptLibrary, keptMember) = (matched.Mode, matchedLibrary, matchedMember);
            }
        }
    }

    // a member of an object's library without its last part after a '.': application.16 is under application, which is under its library.
    internal static string? ParentOf(string member) => member.LastIndexOf('.') is > 0 and var dot ? member[..dot] : null;

    /// <summary>
    /// This policy, where a switch that refuses library imports or automation makes the rule of its category at least <see cref="ExecutionPolicyMode.Block"/>:
    /// what <see cref="RuntimeEnvironmentProfile.AllowDllImports"/> and
    /// <see cref="RuntimeEnvironmentProfile.AllowAutomation"/> say.
    /// </summary>
    /// <param name="allowDllImports">Whether a library import may be called.</param>
    /// <param name="allowAutomation">Whether automation is allowed.</param>
    public ExecutionPolicy Allowing(bool allowDllImports, bool allowAutomation) => (allowDllImports, allowAutomation) switch
    {
        (true, true) => this,
        _ => this with
        {
            LibraryImports = allowDllImports ? LibraryImports : LibraryImports.AtLeast(ExecutionPolicyMode.Block),
            Automation = allowAutomation ? Automation : Automation.AtLeast(ExecutionPolicyMode.Block),
        },
    };

    /// <summary>
    /// The stricter of this policy and <paramref name="other"/>, rule by rule (<see cref="ExecutionRule.Stricter"/>), <see cref="FileIO"/>'s included: a
    /// policy neither of them loosens, such as the one a built program runs under, from the policy it was built with and the policy where it runs. It
    /// trusts a library only where both trust it, and withdraws the trust either withdraws (<see cref="Trusts"/>): a policy with no grants trusts nothing.
    /// It runs no code where either runs none (<see cref="RefusedSettings"/>).
    /// </summary>
    /// <param name="other">The other policy.</param>
    /// <returns>The policy; this one when <paramref name="other"/> is <see cref="IsPassThrough"/> and changes none of its grants.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is <see langword="null"/>.</exception>
    public ExecutionPolicy Stricter(ExecutionPolicy other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var trusted = Common(TrustedLibraries, other.TrustedLibraries);
        var untrusted = Either(UntrustedFunctions, other.UntrustedFunctions);
        if (other.IsPassThrough)
        {
            return ReferenceEquals(trusted, TrustedLibraries) && ReferenceEquals(untrusted, UntrustedFunctions)
                ? this
                : this with { TrustedLibraries = trusted, UntrustedFunctions = untrusted };
        }

        return new()
        {
            TrustedLibraries = trusted,
            UntrustedFunctions = untrusted,
            LibraryImports = LibraryImports.Stricter(other.LibraryImports),
            Automation = Automation.Stricter(other.Automation),
            ProcessLaunch = ProcessLaunch.Stricter(other.ProcessLaunch),
            Keystrokes = Keystrokes.Stricter(other.Keystrokes),
            FileSystemWrite = FileSystemWrite.Stricter(other.FileSystemWrite),
            FileSystemRead = FileSystemRead.Stricter(other.FileSystemRead),
            Registry = Registry.Stricter(other.Registry),
            Environment = Environment.Stricter(other.Environment),
            Network = Network.Stricter(other.Network),
            Clipboard = Clipboard.Stricter(other.Clipboard),
            FileIO = FileIO.Stricter(other.FileIO),
            Rules = Merged(Rules, other.Rules),
            RefusedSettings = RefusedSettings ?? other.RefusedSettings,
        };
    }

    // the grants both sets hold, and those either holds: one side's own set, the same instance, where the result is that set, so that a policy made no
    // stricter is equal to itself.
    private static ImmutableHashSet<string> Common(ImmutableHashSet<string> grants, ImmutableHashSet<string> others)
        => grants.IsEmpty || grants.IsSubsetOf(others) ? grants : others.IsSubsetOf(grants) ? others : grants.Intersect(others);

    private static ImmutableHashSet<string> Either(ImmutableHashSet<string> grants, ImmutableHashSet<string> others)
        => others.IsSubsetOf(grants) ? grants : grants.IsSubsetOf(others) ? others : grants.Union(others);

    // the rules of both policies: every library and member either has, and the stricter of the two where both have one; one side's own rules, the
    // same instance, when the other has none, so that a policy made no stricter is equal to itself.
    private static ImmutableDictionary<ExecutionCategory, ImmutableDictionary<string, ExecutionLibraryRules>> Merged(
        ImmutableDictionary<ExecutionCategory, ImmutableDictionary<string, ExecutionLibraryRules>> rules,
        ImmutableDictionary<ExecutionCategory, ImmutableDictionary<string, ExecutionLibraryRules>> others)
    {
        if (rules.IsEmpty || others.IsEmpty)
        {
            return rules.IsEmpty ? others : rules;
        }

        foreach (var (category, libraries) in others)
        {
            if (!rules.TryGetValue(category, out var own))
            {
                rules = rules.SetItem(category, libraries);
                continue;
            }

            foreach (var (library, other) in libraries)
            {
                own = own.SetItem(library, own.TryGetValue(library, out var mine) ? mine.Stricter(other) : other);
            }

            rules = rules.SetItem(category, own);
        }

        return rules;
    }
}
