namespace RDCore.SDK.Runtime;

// what is wrong with a rule of a library or member in the execution policy's settings; each kind says what is done with the rule.
internal enum ExecutionPolicyIssueKind
{
    // less strict than the rule it is under, in its mode or in what the audit log records: the rule it is under applies.
    LessStrict,

    // the key names no library, or an empty member.
    BadKey,

    // in a category whose calls name no library or member (any but LibraryImports and Automation), or in FileIO.
    NoTargets,

    // the rule has rules of its own, which are ignored: the rules of libraries and members are one level under their category. The rule itself applies.
    NestedRules,

    // the rule names the same library or member as another key (kernel32 and kernel32.dll): the two are one rule, the stricter of the two.
    SameTarget,

    // the rule sets neither Mode nor Audit, and is ignored: a field misspelt, or a key holding a ':', which the settings read as a level, so that
    // C:\Windows\System32\kernel32.dll is the key C with nothing set.
    NothingSet,

    // a key of LibraryImports' TrustedLibraries names a function: trust is granted to a whole library, so it is ignored.
    TrustNeedsALibrary,

    // a trusted library whose rule makes none of its calls (Block or Halt): the grant is kept, and never used.
    TrustNeverUsed,
}

/// <summary>
/// A rule of the execution policy's settings that is wrong, and what is done with it: what a component logs as a warning where it reads the settings.
/// </summary>
public sealed class ExecutionPolicyIssue
{
    internal ExecutionPolicyIssue(string category, string key, ExecutionPolicyIssueKind kind, ExecutionRule? rule = null, ExecutionRule? parent = null,
        string? parentKey = null, string? sameAs = null, string? list = null)
    {
        Category = category;
        Key = key;
        Kind = kind;
        Rule = rule;
        Parent = parent;
        ParentKey = parentKey;
        SameAs = sameAs;
        List = list;
    }

    // the category's name as the settings write it (LibraryImports, FileIO).
    internal string Category { get; }

    // the rule's key, as the settings write it.
    internal string Key { get; }

    internal ExecutionPolicyIssueKind Kind { get; }

    // for LessStrict: the rule, with what it leaves out taken from the rule it is under, and the rule it is under.
    internal ExecutionRule? Rule { get; }

    internal ExecutionRule? Parent { get; }

    // the key of the rule it is under, or null for the category's own rule.
    internal string? ParentKey { get; }

    // for SameTarget: the other key that names the same library or member.
    internal string? SameAs { get; }

    // for a key of a list of grants (TrustedLibraries, UntrustedFunctions): the list's name; null for a rule.
    internal string? List { get; }

    /// <summary>
    /// The issue as one line of a log, in English: the warning a component logs, and a built program writes to its error output.
    /// </summary>
    public override string ToString()
    {
        var parent = ParentKey is null ? Category : $"'{ParentKey}' of {Category}";
        return (Kind, List) switch
        {
            (ExecutionPolicyIssueKind.BadKey, { } list) => $"execution policy: '{Key}' in {list} of {Category} names no library: it is ignored",
            (ExecutionPolicyIssueKind.TrustNeedsALibrary, { } list)
                => $"execution policy: '{Key}' in {list} of {Category} names a function: trust is granted to a whole library, and withdrawn from a "
                + "function in UntrustedFunctions, so it is ignored",
            (ExecutionPolicyIssueKind.TrustNeverUsed, _)
                => $"execution policy: the library '{Key}' is trusted, but the rule of {Category} for it makes none of its calls: the trust is never used",
            (ExecutionPolicyIssueKind.LessStrict, _)
                => $"execution policy: the rule '{Key}' of {Category} ({Text(Rule)}) is less strict than {parent} ({Text(Parent)}): "
                + $"it is ignored, and {parent} applies",
            (ExecutionPolicyIssueKind.BadKey, _) => $"execution policy: the rule '{Key}' of {Category} names no library or member: it is ignored",
            (ExecutionPolicyIssueKind.NoTargets, _)
                => $"execution policy: {Category} has no rules for libraries or members, so the rule '{Key}' is ignored, and {Category} applies",
            (ExecutionPolicyIssueKind.SameTarget, _)
                => $"execution policy: the rules '{SameAs}' and '{Key}' of {Category} name the same target: they are one rule, the stricter of the two",
            (ExecutionPolicyIssueKind.NothingSet, _)
                => $"execution policy: the rule '{Key}' of {Category} sets neither Mode nor Audit: it is ignored, and the rule it is under applies. "
                + "A field may be misspelt, or a ':' in the key split it (a key cannot hold a drive-letter path)",
            _ => $"execution policy: the rule '{Key}' of {Category} has rules of its own, which are ignored: rules go one level under a category",
        };

        static string Text(ExecutionRule? rule) => rule is { } known ? $"{known.Mode}, audit {known.Audit}" : "none";
    }
}
