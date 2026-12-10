using System.Collections.Immutable;

namespace RDCore.SDK.Runtime;

// the rules an execution policy has for one library of a category: the library's own, or null where only some of its members have rules, and those of
// its members, by the canonical member.
internal sealed record class ExecutionLibraryRules(ExecutionRule? Rule, ImmutableDictionary<string, ExecutionRule> Members)
{
    // the stricter of these rules and the other's: the stricter of the two library rules, where one has none the other's, and every member either has a
    // rule for, the stricter where both do.
    internal ExecutionLibraryRules Stricter(ExecutionLibraryRules other)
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
