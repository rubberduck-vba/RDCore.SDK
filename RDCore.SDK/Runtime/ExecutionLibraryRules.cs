using System.Collections.Immutable;

namespace RDCore.SDK.Runtime;

/// <summary>
/// The rules an execution policy has for one library of a category (<see cref="ExecutionPolicy.Rules"/>): the library's own, and those of its members.
/// </summary>
/// <param name="Rule">The rule of every call that reaches the library, or <see langword="null"/> where only some of its members have rules.</param>
/// <param name="Members">The rules of the library's members, by the member (<see cref="ExecutionTarget.Member"/>, canonical).</param>
public sealed record class ExecutionLibraryRules(ExecutionRule? Rule, ImmutableDictionary<string, ExecutionRule> Members)
{
    /// <summary>
    /// The stricter of these rules and <paramref name="other"/>: the stricter of the two library rules, where one has none the other's, and every member
    /// either has a rule for, the stricter where both do.
    /// </summary>
    /// <param name="other">The other library's rules.</param>
    /// <returns>The rules.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is <see langword="null"/>.</exception>
    public ExecutionLibraryRules Stricter(ExecutionLibraryRules other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var members = Members;
        foreach (var (member, rule) in other.Members)
        {
            members = members.SetItem(member, members.TryGetValue(member, out var own) ? own.Stricter(rule) : rule);
        }

        return new(Rule is { } mine ? other.Rule is { } theirs ? mine.Stricter(theirs) : mine : other.Rule, members);
    }
}
