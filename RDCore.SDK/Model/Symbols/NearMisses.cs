namespace RDCore.SDK.Model.Symbols;

/// <summary>
/// The names a mistyped name may have been meant for: what a finding that says a name is not known offers as the name to use instead.
/// </summary>
/// <remarks>
/// <para>
/// A name is a near miss of another when the two differ by a few edits: a character added, left out or changed, or two neighbouring characters swapped. The
/// letter case does not count as an edit, as it does not in VBA, and is compared without regard to the culture. The number of edits allowed grows with the
/// length of the name that is not known, counted in UTF-16 code units, so that a short name is not taken for any other:
/// </para>
/// <list type="table">
/// <listheader><term>Length of the name</term><description>Edits allowed</description></listheader>
/// <item><term>1 or 2 characters</term><description>0: only a name that differs in letter case.</description></item>
/// <item><term>3 to 7</term><description>1</description></item>
/// <item><term>8 to 11</term><description>2</description></item>
/// <item><term>12 or more</term><description>3</description></item>
/// </list>
/// </remarks>
public static class NearMisses
{
    /// <summary>
    /// The number of edits a name of that length allows: the distance up to which a candidate is a near miss of it, as the table of the type gives it.
    /// </summary>
    /// <param name="length">The length of the name that is not known, in UTF-16 code units.</param>
    /// <returns>0 for a length of 2 or less, 1 up to 7, 2 up to 11, and 3 beyond.</returns>
    internal static int AllowedEdits(int length) => length switch
    {
        <= 2 => 0,
        <= 7 => 1,
        <= 11 => 2,
        _ => 3,
    };

    /// <summary>
    /// The candidates that are near misses of a name, the nearest first.
    /// </summary>
    /// <remarks>
    /// A candidate that is the name itself, character for character, is left out: it is not a miss. A candidate that differs from the name in letter case only
    /// is the nearest there is. Candidates that are as near as each other are in alphabetical order, ignoring letter case, and a candidate that is listed
    /// twice, in any letter case, is listed once, as it was first given. A blank candidate is never a near miss.
    /// </remarks>
    /// <param name="name">The name that is not known.</param>
    /// <param name="candidates">The names that are known.</param>
    /// <returns>The near misses, as the candidates wrote them; an empty list when the name is blank or no candidate is near it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="candidates"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<string> Of(string name, IEnumerable<string> candidates)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(candidates);
        if (string.IsNullOrWhiteSpace(name))
        {
            return [];
        }

        var allowed = AllowedEdits(name.Length);
        var wanted = name.ToUpperInvariant();
        return [.. candidates
            .Where(candidate => !string.IsNullOrWhiteSpace(candidate) && !string.Equals(candidate, name, StringComparison.Ordinal))
            .DistinctBy(candidate => candidate, StringComparer.OrdinalIgnoreCase)
            .Select(candidate => (Candidate: candidate, Edits: EditsBetween(wanted, candidate.ToUpperInvariant(), allowed)))
            .Where(each => each.Edits <= allowed)
            .OrderBy(each => each.Edits)
            .ThenBy(each => each.Candidate, StringComparer.OrdinalIgnoreCase)
            .Select(each => each.Candidate)];
    }

    // the edits that make one text another, of insertions, deletions, changes and swaps of neighbouring characters (the optimal string alignment distance);
    // more than the limit when it is beyond it, without working it out.
    private static int EditsBetween(string from, string to, int limit)
    {
        if (Math.Abs(from.Length - to.Length) > limit)
        {
            return limit + 1;
        }

        // rows of the table of distances: the one before the previous, the previous, and the current.
        var older = new int[to.Length + 1];
        var previous = Enumerable.Range(0, to.Length + 1).ToArray();
        var current = new int[to.Length + 1];
        for (var row = 1; row <= from.Length; row++)
        {
            current[0] = row;
            for (var column = 1; column <= to.Length; column++)
            {
                var cost = from[row - 1] == to[column - 1] ? 0 : 1;
                current[column] = Math.Min(Math.Min(previous[column] + 1, current[column - 1] + 1), previous[column - 1] + cost);
                if (row > 1 && column > 1 && from[row - 1] == to[column - 2] && from[row - 2] == to[column - 1])
                {
                    current[column] = Math.Min(current[column], older[column - 2] + 1);
                }
            }

            (older, previous, current) = (previous, current, older);
        }

        return previous[to.Length];
    }
}
