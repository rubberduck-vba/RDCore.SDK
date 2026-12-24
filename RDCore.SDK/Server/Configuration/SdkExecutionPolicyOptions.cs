using System.Collections.Immutable;
using System.IO.Abstractions;
using Microsoft.Extensions.Configuration;
using RDCore.SDK.Runtime;

namespace RDCore.SDK.Server.Configuration;

/// <summary>
/// The execution policy of the platform, bound from the <c>Environment:ExecutionPolicy</c> section of its configuration (<see cref="ExecutionPolicy"/>): one rule
/// for each category of call that reaches outside the program, and one for the file system.
/// </summary>
/// <remarks>
/// Every rule makes every call and records none unless the configuration says otherwise.
/// </remarks>
public record class SdkExecutionPolicyOptions
{
    /// <summary>
    /// Why the platform's settings file was refused, which leaves these options without what it says; <see langword="null"/> when it was not. It is not a
    /// setting: the component that read the file sets it, and the policy these options say has it (<see cref="ExecutionPolicy.RefusedSettings"/>).
    /// </summary>
    public PlatformSettingsRefusal? RefusedSettings { get; internal set; }

    /// <summary>
    /// The rule of a call of a procedure a <c>Declare</c> statement imports (<see cref="ExecutionCategory.LibraryImports"/>), and the libraries trusted to
    /// run in the process that calls them.
    /// </summary>
    public SdkLibraryImportsRuleOptions LibraryImports { get; set; } = new();

    /// <summary>
    /// The rule of automation (<see cref="ExecutionCategory.Automation"/>).
    /// </summary>
    public SdkExecutionRuleOptions Automation { get; set; } = new();

    /// <summary>
    /// The rule of the start of another program (<see cref="ExecutionCategory.ProcessLaunch"/>).
    /// </summary>
    public SdkExecutionRuleOptions ProcessLaunch { get; set; } = new();

    /// <summary>
    /// The rule of what reaches another application's window (<see cref="ExecutionCategory.Keystrokes"/>).
    /// </summary>
    public SdkExecutionRuleOptions Keystrokes { get; set; } = new();

    /// <summary>
    /// The rule of a change to the file system (<see cref="ExecutionCategory.FileSystemWrite"/>).
    /// </summary>
    public SdkExecutionRuleOptions FileSystemWrite { get; set; } = new();

    /// <summary>
    /// The rule of a read of the file system (<see cref="ExecutionCategory.FileSystemRead"/>).
    /// </summary>
    public SdkExecutionRuleOptions FileSystemRead { get; set; } = new();

    /// <summary>
    /// The rule of the Windows Registry (<see cref="ExecutionCategory.Registry"/>).
    /// </summary>
    public SdkExecutionRuleOptions Registry { get; set; } = new();

    /// <summary>
    /// The rule of the environment variables of the process (<see cref="ExecutionCategory.Environment"/>).
    /// </summary>
    public SdkExecutionRuleOptions Environment { get; set; } = new();

    /// <summary>
    /// The rule of what reaches a server over the network, a local socket included (<see cref="ExecutionCategory.Network"/>).
    /// </summary>
    public SdkExecutionRuleOptions Network { get; set; } = new();

    /// <summary>
    /// The rule of the system's clipboard (<see cref="ExecutionCategory.Clipboard"/>).
    /// </summary>
    public SdkExecutionRuleOptions Clipboard { get; set; } = new();

    /// <summary>
    /// Whether a session has a file system at all (<see cref="ExecutionPolicy.FileIO"/>).
    /// </summary>
    public SdkExecutionRuleOptions FileIO { get; set; } = new();

    /// <summary>
    /// The execution policy a platform settings file says, for a host that runs a program under the policy of the platform it is deployed with. A file that
    /// cannot be read, or that says it in a way that may lose a restriction, is refused.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A file that is not there (the file or one of its folders is not found), and one with neither a policy nor a switch turned off, give a policy that
    /// allows everything (<see cref="ExecutionPolicy.Default"/>). The policy is the <c>Configuration:Environment:ExecutionPolicy</c> section, with
    /// <c>Configuration:Environment:AllowDllImports</c> and <c>AllowAutomation</c> applied (<see cref="ExecutionPolicy.Allowing"/>). The file is read
    /// when this is called, and a later change to it has no effect on the policy.
    /// </para>
    /// <para>
    /// A file that is there and cannot be opened or read (the caller may lack the permission), is not valid JSON, or does not hold a JSON object is refused.
    /// A program that saves the file may hold it for a moment, so it is tried five times, a tenth of a second apart, before that.
    /// </para>
    /// <para>
    /// These are refused too, when something is written in them, since a restriction could be lost with them: a setting of the policy, or a switch, written
    /// twice; a section or a list of the policy written as something else, such as a text for <c>TrustedLibraries</c>; a key of the policy, or of a rule of a
    /// library or member, that is not one of its settings; a mode, an audit level or a switch that is not one of its names, a number included;
    /// <c>ExecutionPolicy</c>, <c>AllowDllImports</c> or <c>AllowAutomation</c> anywhere in the file but at its own path, a name written with a <c>.</c>
    /// included; and a category or a field of a rule written beside the policy or above it, where it is not a setting of the platform. So is a rule of a
    /// library or member with a stricter mode than the rule it is under whose key names no library or member, whose category has no such rules, or whose audit
    /// level is lower than that rule's, and a key of <c>UntrustedFunctions</c> that names no library.
    /// </para>
    /// <para>
    /// What restricts nothing is left out, and is one of the <paramref name="issues"/>: something of the policy that cannot be used and has nothing written in
    /// it (an empty object or list, or a <see langword="null"/>), such as a rule that sets nothing; and any other setting of the platform that is written twice
    /// or whose value is not of its kind, such as a text for a number.
    /// </para>
    /// </remarks>
    /// <param name="settingsPath">The full path of the file (<see cref="Platform.IPlatformEnvironment.SettingsPath"/>). A relative path is resolved from the
    /// application's base folder.</param>
    /// <param name="issues">The settings of the file that were left out, then what else is wrong with its rules of libraries and members, which makes the
    /// policy no less strict than the file (<see cref="ToPolicy(out IReadOnlyList{ExecutionPolicyIssue})"/>). Empty when nothing is wrong, and when the
    /// file is not there.</param>
    /// <returns>The policy.</returns>
    /// <exception cref="ArgumentException"><paramref name="settingsPath"/> is empty.</exception>
    /// <exception cref="InvalidDataException">The file cannot be used. The message names the file, and the setting and value where there is one.</exception>
    public static ExecutionPolicy ReadFrom(string settingsPath, out IReadOnlyList<ExecutionPolicyIssue> issues)
        => ReadFromFile(settingsPath, new FileSystem(), Thread.Sleep, out issues);

    internal static ExecutionPolicy ReadFromFile(
        string settingsPath, IFileSystem fileSystem, Action<TimeSpan> wait, out IReadOnlyList<ExecutionPolicyIssue> issues)
    {
        ArgumentException.ThrowIfNullOrEmpty(settingsPath);
        if (PlatformSettingsFile.Read(settingsPath, fileSystem, SettingsSchema.Platform, wait) is not { } file)
        {
            issues = [];
            return ExecutionPolicy.Default;
        }

        issues = [.. file.LeftOut, .. file.Issues];
        return file.Policy;
    }

    /// <summary>
    /// The policy these options say, without what is wrong with them: the rules of libraries and members that are ignored are left out as
    /// <see cref="ToPolicy(out IReadOnlyList{ExecutionPolicyIssue})"/> leaves them out.
    /// </summary>
    public ExecutionPolicy ToPolicy() => ToPolicy(out _);

    /// <summary>
    /// The policy these options say, and the rules of libraries and members it ignores, each with what is wrong with it: one pass, so that what is left
    /// out and what is reported are the same.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A rule is checked against the nearest rule it is under that is kept: a member's against its library's, or for an object, against the rule of each
    /// of its parts before a <c>.</c> (<c>Excel.Application</c> for <c>Excel.Application.16</c>); a library's against its category's. Each of its fields it
    /// writes is to be at least that rule's, and one it leaves out is that rule's. A rule that is less strict, or whose key names no library, or that is in a
    /// category whose calls name none, or that sets neither field, is reported and left out, and the rule it is under applies. A rule that says what the
    /// rule it is under says is left out with nothing reported, since it changes nothing.
    /// </para>
    /// <para>
    /// The rules are kept canonical (<see cref="ExecutionTarget"/>): two keys that name one library, such as <c>kernel32</c> and <c>kernel32.dll</c>, are
    /// one rule, the stricter of the two, and the second is reported as naming the same target.
    /// </para>
    /// <para>
    /// The grants of <see cref="LibraryImports"/> are kept canonical too (<see cref="ExecutionPolicy.Trusts"/>). A trusted key that names a function is
    /// reported and left out: trust is granted to a whole library, and withdrawn from a function. A key that names no library is reported and left out. A
    /// trusted library whose rule makes none of its calls (<see cref="ExecutionPolicyMode.Block"/> or <see cref="ExecutionPolicyMode.Halt"/>) is reported,
    /// and kept.
    /// </para>
    /// </remarks>
    /// <param name="issues">The rules that are wrong, in the order of their categories; within a category, first those whose key or fields are wrong or
    /// that name the same target as another key, in the ordinal order of their keys, then those less strict than the rule they are under, a library before
    /// its members and a member before the ones under it; then the grants of <see cref="LibraryImports"/> whose key is wrong, the trusted libraries before
    /// the withdrawn functions, each in the ordinal order of its keys; then the trusted libraries whose rule makes none of their calls. Empty when nothing
    /// is wrong.</param>
    /// <returns>The policy.</returns>
    public ExecutionPolicy ToPolicy(out IReadOnlyList<ExecutionPolicyIssue> issues)
    {
        var found = new List<ExecutionPolicyIssue>();
        var rules = ImmutableDictionary.CreateBuilder<ExecutionCategory, ImmutableDictionary<string, ExecutionLibraryRules>>();
        foreach (var (name, category, options) in (ReadOnlySpan<(string, ExecutionCategory?, SdkExecutionRuleOptions)>)
            [
                (nameof(LibraryImports), ExecutionCategory.LibraryImports, LibraryImports),
                (nameof(Automation), ExecutionCategory.Automation, Automation),
                (nameof(ProcessLaunch), ExecutionCategory.ProcessLaunch, ProcessLaunch),
                (nameof(Keystrokes), ExecutionCategory.Keystrokes, Keystrokes),
                (nameof(FileSystemWrite), ExecutionCategory.FileSystemWrite, FileSystemWrite),
                (nameof(FileSystemRead), ExecutionCategory.FileSystemRead, FileSystemRead),
                (nameof(Registry), ExecutionCategory.Registry, Registry),
                (nameof(Environment), ExecutionCategory.Environment, Environment),
                (nameof(Network), ExecutionCategory.Network, Network),
                (nameof(Clipboard), ExecutionCategory.Clipboard, Clipboard),
                (nameof(FileIO), null, FileIO),
            ])
        {
            if (RulesOf(name, category, options, found) is { Count: > 0 } libraries)
            {
                rules[category!.Value] = libraries;
            }
        }

        var trusted = GrantsOf(LibraryImports.TrustedLibraries, nameof(SdkLibraryImportsRuleOptions.TrustedLibraries), libraryOnly: true, found);
        var untrusted = GrantsOf(LibraryImports.UntrustedFunctions, nameof(SdkLibraryImportsRuleOptions.UntrustedFunctions), libraryOnly: false, found);
        issues = found;
        var policy = new ExecutionPolicy
        {
            RefusedSettings = RefusedSettings,
            LibraryImports = LibraryImports.ToRule(),
            Automation = Automation.ToRule(),
            ProcessLaunch = ProcessLaunch.ToRule(),
            Keystrokes = Keystrokes.ToRule(),
            FileSystemWrite = FileSystemWrite.ToRule(),
            FileSystemRead = FileSystemRead.ToRule(),
            Registry = Registry.ToRule(),
            Environment = Environment.ToRule(),
            Network = Network.ToRule(),
            Clipboard = Clipboard.ToRule(),
            FileIO = FileIO.ToRule(),
            Rules = rules.Count == 0 ? ExecutionPolicy.Default.Rules : rules.ToImmutable(),
            TrustedLibraries = trusted,
            UntrustedFunctions = untrusted,
        };

        foreach (var library in trusted.Order(StringComparer.Ordinal))
        {
            if (policy.RuleFor(ExecutionCategory.LibraryImports, new ExecutionTarget(library, null)).Mode != ExecutionPolicyMode.Allow)
            {
                found.Add(new(nameof(LibraryImports), library, ExecutionPolicyIssueKind.TrustNeverUsed));
            }
        }

        return policy;
    }

    // the canonical keys of a list of grants, in the ordinal order of the keys as written: a key that names no library is reported and left out, and so is
    // one that names a function where only libraries are granted (libraryOnly).
    private static ImmutableHashSet<string> GrantsOf(List<string> keys, string list, bool libraryOnly, List<ExecutionPolicyIssue> found)
    {
        var grants = ImmutableHashSet.CreateBuilder<string>(StringComparer.Ordinal);
        foreach (var key in keys.Order(StringComparer.Ordinal))
        {
            if (ExecutionTarget.OfKey(ExecutionCategory.LibraryImports, key) is not { } target)
            {
                found.Add(new(nameof(LibraryImports), key, ExecutionPolicyIssueKind.BadKey, list: list));
            }
            else if (libraryOnly && target.Member is not null)
            {
                found.Add(new(nameof(LibraryImports), key, ExecutionPolicyIssueKind.TrustNeedsALibrary, list: list));
            }
            else
            {
                grants.Add(target.KeyIn(ExecutionCategory.LibraryImports));
            }
        }

        return grants.Count == 0 ? [] : grants.ToImmutable();
    }

    // the rules a category keeps for its libraries and members, a library before its members and a member before the ones under it, so that the rule a
    // key is under is settled before it is checked.
    private static ImmutableDictionary<string, ExecutionLibraryRules>? RulesOf(
        string name, ExecutionCategory? category, SdkExecutionRuleOptions options, List<ExecutionPolicyIssue> found)
    {
        if (options.Rules.Count == 0)
        {
            return null;
        }

        var parent = options.ToRule();
        var named = new List<(string Key, ExecutionTarget Target, SdkExecutionChildRuleOptions Options)>();
        foreach (var (key, child) in options.Rules.OrderBy(rule => rule.Key, StringComparer.Ordinal))
        {
            if (category is not { } known || !ExecutionTarget.HasTargets(known))
            {
                found.Add(new(name, key, ExecutionPolicyIssueKind.NoTargets, Said(child), parent));
                continue;
            }

            if (ExecutionTarget.OfKey(known, key) is not { } target)
            {
                found.Add(new(name, key, ExecutionPolicyIssueKind.BadKey, Said(child), parent));
                continue;
            }

            // what the settings bind with no field set: a misspelt field, or the first part of a key a ':' split (C:\...\kernel32.dll binds as C). A rule
            // with only rules of its own is reported as nested, once.
            if (child is null or { Mode: null, Audit: null, Rules: null or { Count: 0 } })
            {
                found.Add(new(name, key, ExecutionPolicyIssueKind.NothingSet));
                continue;
            }

            if (child.Rules is { Count: > 0 })
            {
                found.Add(new(name, key, ExecutionPolicyIssueKind.NestedRules));
            }

            if (named.FirstOrDefault(other => other.Target == target) is { Key: { } same })
            {
                found.Add(new(name, key, ExecutionPolicyIssueKind.SameTarget, sameAs: same));
            }

            named.Add((key, target, child));
        }

        var libraries = new Dictionary<string, (ExecutionRule? Rule, Dictionary<string, ExecutionRule> Members)>(StringComparer.Ordinal);
        foreach (var (key, target, child) in named.OrderBy(rule => rule.Target.Member is { } member ? member.Count(c => c == '.') + 1 : 0))
        {
            var library = libraries.TryGetValue(target.Library, out var kept) ? kept : (null, new Dictionary<string, ExecutionRule>(StringComparer.Ordinal));
            var (under, underKey) = UnderOf(category!.Value, target, library, parent);
            var rule = new ExecutionRule(child.Mode ?? under.Mode, child.Audit ?? under.Audit);
            if (rule.Mode < under.Mode || rule.Audit < under.Audit)
            {
                found.Add(new(name, key, ExecutionPolicyIssueKind.LessStrict, rule, under, underKey));
                continue;
            }

            if (rule == under)
            {
                continue;
            }

            if (target.Member is { } member)
            {
                library.Members[member] = library.Members.TryGetValue(member, out var same) ? same.Stricter(rule) : rule;
            }
            else
            {
                library.Rule = library.Rule is { } same ? same.Stricter(rule) : rule;
            }

            libraries[target.Library] = library;
        }

        return libraries.ToImmutableDictionary(
            library => library.Key,
            library => new ExecutionLibraryRules(library.Value.Rule, library.Value.Members.ToImmutableDictionary()),
            StringComparer.Ordinal);

        // what a rule that is ignored says, under its category; null when it sets nothing.
        ExecutionRule? Said(SdkExecutionChildRuleOptions? child)
            => child is { Mode: null, Audit: null } or null ? null : new ExecutionRule(child.Mode ?? parent.Mode, child.Audit ?? parent.Audit);
    }

    // the nearest rule kept that a target is under, and its key: a member's nearest part before a '.' that has one (an object's), its library's, its
    // category's.
    private static (ExecutionRule Rule, string? Key) UnderOf(
        ExecutionCategory category, ExecutionTarget target, (ExecutionRule? Rule, Dictionary<string, ExecutionRule> Members) library, ExecutionRule parent)
    {
        if (target.Member is { } member && category is ExecutionCategory.Automation)
        {
            for (var part = ExecutionPolicy.ParentOf(member); part is not null; part = ExecutionPolicy.ParentOf(part))
            {
                if (library.Members.TryGetValue(part, out var rule))
                {
                    return (rule, new ExecutionTarget(target.Library, part).KeyIn(category));
                }
            }
        }

        return target.Member is not null && library.Rule is { } own ? (own, target.Library) : (parent, null);
    }
}

/// <summary>
/// The rule of one category of call, bound from its section of the execution policy (<see cref="ExecutionRule"/>).
/// </summary>
public record class SdkExecutionRuleOptions
{
    /// <summary>
    /// Whether the calls are made: <c>Allow</c> (the default), <c>Block</c> (run-time error 70, which a handler can trap) or <c>Halt</c> (the program stops).
    /// </summary>
    public ExecutionPolicyMode Mode { get; set; }

    /// <summary>
    /// Which of the calls the audit log records: <c>None</c> (the default), <c>Refused</c> or <c>All</c>.
    /// </summary>
    public ExecutionAuditLevel Audit { get; set; }

    /// <summary>
    /// The rules of the category's libraries and members, by their key: <c>kernel32</c> or <c>kernel32!VirtualAlloc</c> for
    /// <see cref="ExecutionCategory.LibraryImports"/>, a ProgID or a library and class (<c>Excel</c>, <c>Excel.Application</c>) for
    /// <see cref="ExecutionCategory.Automation"/>, each at least as strict as the rule it is under
    /// (<see cref="SdkExecutionPolicyOptions.ToPolicy(out IReadOnlyList{ExecutionPolicyIssue})"/>).
    /// Set in the platform's settings file only. A key cannot hold a drive-letter path: the settings read each <c>:</c> as a level, so name a library by
    /// its file. Empty by default; another category has none.
    /// </summary>
    public Dictionary<string, SdkExecutionChildRuleOptions> Rules { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The rule these options say, without the rules of the category's libraries and members.
    /// </summary>
    public ExecutionRule ToRule() => new(Mode, Audit);
}

/// <summary>
/// The rule of <see cref="ExecutionCategory.LibraryImports"/>, bound from its section of the execution policy, and the libraries trusted to run in the
/// process that calls them (<see cref="ExecutionPolicy.Trusts"/>).
/// </summary>
public record class SdkLibraryImportsRuleOptions : SdkExecutionRuleOptions
{
    /// <summary>
    /// The libraries whose functions run in the process that calls them, without a host of their own, by their file name (<c>mylib</c>): much faster, but
    /// a crash in one of them ends the run. Set in the platform's settings file only; nothing else grants it, and a built program is trusted with a library
    /// only where the policy it was built with and the policy where it runs both trust it. A key that names a function is reported and ignored: trust is
    /// granted to a whole library. Empty by default.
    /// </summary>
    public List<string> TrustedLibraries { get; set; } = [];

    /// <summary>
    /// The functions of trusted libraries whose calls keep a host of their own, by <c>library!Function</c>; a library alone withdraws its trust from every
    /// function of it. Empty by default.
    /// </summary>
    public List<string> UntrustedFunctions { get; set; } = [];
}

/// <summary>
/// The rule of a library or member of a category, bound from the category's <see cref="SdkExecutionRuleOptions.Rules"/>: what it leaves out is the rule it is
/// under's.
/// </summary>
public record class SdkExecutionChildRuleOptions
{
    /// <summary>
    /// Whether the calls are made, at least as strict as the rule it is under; that rule's mode when it is left out.
    /// </summary>
    public ExecutionPolicyMode? Mode { get; set; }

    /// <summary>
    /// Which of the calls the audit log records, at least what the rule it is under records; that rule's level when it is left out.
    /// </summary>
    public ExecutionAuditLevel? Audit { get; set; }

    /// <summary>
    /// Rules under this one, which are not read: the rules of libraries and members are one level under their category. Bound only so that they are
    /// reported as nested rules, rather than dropped with nothing said.
    /// </summary>
    public Dictionary<string, SdkExecutionChildRuleOptions>? Rules { get; set; }
}
