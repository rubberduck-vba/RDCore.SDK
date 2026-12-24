using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using System.Collections.Immutable;

namespace RDCore.SDK.Model.Types.Complex;

/// <summary>
/// How the candidates of an <see cref="IVBInferableType"/> are added and resolved to one type.
/// </summary>
public static class IVBInferableTypeExtensions
{
    /// <summary>
    /// The one type the candidates of an inferable type resolve to (<strong>RD-VBAL §2.4.4</strong>); <see langword="null"/> when they resolve to none.
    /// </summary>
    /// <param name="inferable">The inferable type.</param>
    /// <returns>
    /// <see langword="null"/> when there is no candidate, and the candidate when there is one. Of several candidates:
    /// <list type="bullet">
    /// <item>the widest, by <c>Double</c>, <c>Single</c>, <c>Long</c>, <c>Integer</c>, <c>Byte</c>, when each is one of those;</item>
    /// <item><c>Object</c>, when each is <c>Object</c> or a class;</item>
    /// <item><c>Variant</c> otherwise: <c>Boolean</c>, <c>String</c>, <c>Date</c>, <c>Currency</c>, <c>Decimal</c>, <c>LongLong</c>, a record and an
    /// enumeration resolve to themselves only alone. A <c>Boolean</c> is not widened to a number, which would change the value the code gives it
    /// (<c>True</c> held by an <c>Integer</c> is <c>-1</c>).</item>
    /// </list>
    /// </returns>
    public static VBType? Resolve(this IVBInferableType inferable)
        => inferable.CandidateTypes.Count == 0
            ? null
            : Resolve(
                inferable.CandidateTypes,
                WideningRank,
                candidate => candidate is VBObjectType or VBClassType or VBDeferredClassType,
                VBObjectType.TypeInfo,
                VBVariantType.TypeInfo);

    // the rules of RD-VBAL §2.4.4 over one or more candidates of any form (a type, or the name of one): the one candidate; the widest, when every candidate
    // is a number that widens; the object type, when every candidate is an object; the variant type otherwise.
    internal static T Resolve<T>(IReadOnlyCollection<T> candidates, Func<T, int> rank, Func<T, bool> isObject, T objectType, T variantType)
    {
        if (candidates.Count == 1)
        {
            return candidates.Single();
        }

        if (candidates.All(candidate => rank(candidate) > 0))
        {
            return candidates.MaxBy(rank)!;
        }

        return candidates.All(isObject) ? objectType : variantType;
    }

    // the numeric types several candidates resolve to the widest of, narrowest first; 0 for any other type. Boolean is not one: True held by a number is -1.
    internal static int WideningRank(VBType type) => type switch
    {
        VBByteType => 1,
        VBIntegerType => 2,
        VBLongType => 3,
        VBSingleType => 4,
        VBDoubleType => 5,
        _ => 0,
    };

    /// <summary>
    /// A set of candidates with a candidate added.
    /// </summary>
    /// <remarks>
    /// Equal candidates are one candidate. Of <c>LongPtr</c> and the type it is an alias of (<strong>MS-VBAL §2.2</strong>), or of two arrays of them, the one
    /// candidate is the <c>LongPtr</c>, whichever the code gives first: a declaration <c>As LongPtr</c> holds the values of both in the environment the code
    /// is read for, and a pointer in an environment of the other width, where a <c>LongLong</c> is not valid and a <c>Long</c> is too narrow.
    /// </remarks>
    /// <param name="candidates">The candidates.</param>
    /// <param name="vbType">The candidate to add.</param>
    /// <returns>
    /// The candidates, with the candidates of an inferable candidate (<see cref="IVBInferableType"/>) added, or the inferable candidate itself when it has
    /// none (a class no module declares yet); any other candidate is added as it is: an <c>Integer</c> stays an <c>Integer</c>, and <see cref="Resolve"/>
    /// decides what several candidates resolve to.
    /// </returns>
    public static ImmutableHashSet<VBType> MergeCandidate(this ImmutableHashSet<VBType> candidates, VBType vbType) => vbType switch
    {
        IVBInferableType { CandidateTypes.Count: > 0 } inferable => inferable.CandidateTypes.Aggregate(candidates, WithCandidate),
        _ => WithCandidate(candidates, vbType),
    };

    // a set keeps the first of two equal types: a LongPtr takes the place of the type it is equal to, so that the order they are seen in does not matter.
    private static ImmutableHashSet<VBType> WithCandidate(ImmutableHashSet<VBType> candidates, VBType candidate)
        => NamesLongPtr(candidate) && candidates.TryGetValue(candidate, out var held) && !NamesLongPtr(held)
            ? candidates.Remove(held).Add(candidate)
            : candidates.Add(candidate);

    private static bool NamesLongPtr(VBType type) => type is VBArrayType array ? NamesLongPtr(array.ItemType) : type.IsLongPtr;
}
