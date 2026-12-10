namespace RDCore.SDK.Runtime;

/// <summary>
/// What is wrong with a rule of a library or member in the execution policy's settings: each kind says what is done with the rule
/// (<see cref="Server.Configuration.SdkExecutionPolicyOptions.ToPolicy(out IReadOnlyList{ExecutionPolicyIssue})"/>).
/// </summary>
public enum ExecutionPolicyIssueKind
{
    /// <summary>
    /// The rule is less strict than the rule it is under, in its mode or in what the audit log records: the rule it is under applies.
    /// </summary>
    LessStrict,

    /// <summary>
    /// The key names no library, or an empty member.
    /// </summary>
    BadKey,

    /// <summary>
    /// The rule is in a category whose calls name no library or member (any but <see cref="ExecutionCategory.LibraryImports"/> and
    /// <see cref="ExecutionCategory.Automation"/>), or in <c>FileIO</c>.
    /// </summary>
    NoTargets,

    /// <summary>
    /// The rule has rules of its own, which are ignored: the rules of libraries and members are one level under their category. The rule itself applies.
    /// </summary>
    NestedRules,

    /// <summary>
    /// The rule names the same library or member as another key (<c>kernel32</c> and <c>kernel32.dll</c>): the two are one rule, the stricter of the two.
    /// </summary>
    SameTarget,

    /// <summary>
    /// The rule sets neither <c>Mode</c> nor <c>Audit</c>, and is ignored: a field misspelt, or a key holding a <c>:</c>, which the settings read as a
    /// level, so that <c>C:\Windows\System32\kernel32.dll</c> is the key <c>C</c> with nothing set. A key cannot hold a drive-letter path.
    /// </summary>
    NothingSet,
}

/// <summary>
/// A rule of the execution policy's settings that is wrong, and what is done with it: what a component logs as a warning where it reads the settings.
/// </summary>
/// <param name="Category">The category's name as the settings write it (<c>LibraryImports</c>, <c>FileIO</c>).</param>
/// <param name="Key">The rule's key, as the settings write it.</param>
/// <param name="Kind">What is wrong with the rule.</param>
/// <param name="Rule">The rule, with what it leaves out taken from the rule it is under, for <see cref="ExecutionPolicyIssueKind.LessStrict"/>.</param>
/// <param name="Parent">The rule it is under, for <see cref="ExecutionPolicyIssueKind.LessStrict"/>.</param>
/// <param name="ParentKey">The key of the rule it is under, or <see langword="null"/> for the category's own rule.</param>
/// <param name="SameAs">The other key that names the same library or member, for <see cref="ExecutionPolicyIssueKind.SameTarget"/>.</param>
public sealed record class ExecutionPolicyIssue(
    string Category, string Key, ExecutionPolicyIssueKind Kind, ExecutionRule? Rule = null, ExecutionRule? Parent = null, string? ParentKey = null,
    string? SameAs = null)
{
    /// <summary>
    /// The issue as one line of a log, in English: the warning a component logs, and a built program writes to its error output.
    /// </summary>
    public override string ToString()
    {
        var parent = ParentKey is null ? Category : $"'{ParentKey}' of {Category}";
        return Kind switch
        {
            ExecutionPolicyIssueKind.LessStrict
                => $"execution policy: the rule '{Key}' of {Category} ({Text(Rule)}) is less strict than {parent} ({Text(Parent)}): "
                + $"it is ignored, and {parent} applies",
            ExecutionPolicyIssueKind.BadKey => $"execution policy: the rule '{Key}' of {Category} names no library or member: it is ignored",
            ExecutionPolicyIssueKind.NoTargets
                => $"execution policy: {Category} has no rules for libraries or members, so the rule '{Key}' is ignored, and {Category} applies",
            ExecutionPolicyIssueKind.SameTarget
                => $"execution policy: the rules '{SameAs}' and '{Key}' of {Category} name the same target: they are one rule, the stricter of the two",
            ExecutionPolicyIssueKind.NothingSet
                => $"execution policy: the rule '{Key}' of {Category} sets neither Mode nor Audit: it is ignored, and the rule it is under applies. "
                + "A field may be misspelt, or a ':' in the key split it (a key cannot hold a drive-letter path)",
            _ => $"execution policy: the rule '{Key}' of {Category} has rules of its own, which are ignored: rules go one level under a category",
        };

        static string Text(ExecutionRule? rule) => rule is { } known ? $"{known.Mode}, audit {known.Audit}" : "none";
    }
}
