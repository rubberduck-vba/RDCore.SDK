namespace RDCore.SDK.Runtime;

/// <summary>
/// What is wrong with a rule of a library or member in the execution policy's settings, which is then ignored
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
    /// The rule is in a category whose calls name no library or member (<see cref="ExecutionTarget.HasTargets"/>), or in <c>FileIO</c>.
    /// </summary>
    NoTargets,

    /// <summary>
    /// The rule has rules of its own, which are ignored: the rules of libraries and members are one level under their category. The rule itself applies.
    /// </summary>
    NestedRules,
}

/// <summary>
/// A rule of the execution policy's settings that is ignored, and why: what a component logs as a warning where it reads the settings.
/// </summary>
/// <param name="Category">The category's name as the settings write it (<c>LibraryImports</c>, <c>FileIO</c>).</param>
/// <param name="Key">The rule's key, as the settings write it.</param>
/// <param name="Kind">What is wrong with the rule.</param>
/// <param name="Rule">The rule, with what it leaves out taken from the rule it is under, for <see cref="ExecutionPolicyIssueKind.LessStrict"/>.</param>
/// <param name="Parent">The rule it is under, for <see cref="ExecutionPolicyIssueKind.LessStrict"/>.</param>
/// <param name="ParentKey">The key of the rule it is under, or <see langword="null"/> for the category's own rule.</param>
public sealed record class ExecutionPolicyIssue(
    string Category, string Key, ExecutionPolicyIssueKind Kind, ExecutionRule? Rule = null, ExecutionRule? Parent = null, string? ParentKey = null)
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
            _ => $"execution policy: the rule '{Key}' of {Category} has rules of its own, which are ignored: rules go one level under a category",
        };

        static string Text(ExecutionRule? rule) => rule is { } known ? $"{known.Mode}, audit {known.Audit}" : "none";
    }
}
