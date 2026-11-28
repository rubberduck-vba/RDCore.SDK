using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using System.Collections.Immutable;

namespace RDCore.SDK.Semantics.Flow;

/// <summary>
/// The subtypes a <c>Variant</c> may hold (<strong>MS-VBAL §2.1</strong>): those of the values the code gives it, by their names.
/// </summary>
/// <remarks>
/// <strong>RD-VBA addition.</strong> The subtype of a value is the declared type of the expression that gives it: <c>v = 1</c> gives <c>Integer</c>,
/// <c>v = "a"</c> gives <c>String</c>, <c>Set v = New Collection</c> gives <c>Collection</c>, and the initial value of a local gives <c>Empty</c>. A value
/// whose subtype is not known (a <c>Variant</c> expression, an argument a call may assign, a <c>For Each</c> element, what <c>Input #</c> reads) gives none,
/// and the subtypes are then not complete.
/// </remarks>
/// <param name="Subtypes">
/// The names of the subtypes (<see cref="Model.Types.Abstract.VBType.Name"/>), each once, in ordinal order: the order the code is written in does not change
/// them.
/// </param>
/// <param name="IsComplete">
/// Whether every value the code gives has a known subtype: the variable holds one of <paramref name="Subtypes"/>, and nothing else.
/// </param>
public sealed record class VariantSubtypes(ImmutableArray<string> Subtypes, bool IsComplete)
{
    /// <summary>
    /// The subtypes of the specified values, each once, in ordinal order.
    /// </summary>
    /// <param name="subtypes">The names of the subtypes of the values the code gives, in any order and with repeats.</param>
    /// <param name="isComplete">Whether every value the code gives has a known subtype.</param>
    /// <returns>The subtypes.</returns>
    public static VariantSubtypes Of(IEnumerable<string> subtypes, bool isComplete)
        => new([.. subtypes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)], isComplete);

    /// <summary>
    /// The one subtype the variable holds, when the subtypes are complete and there is one; <see langword="null"/> otherwise.
    /// </summary>
    public string? OnlySubtype => IsComplete && Subtypes.Length == 1 ? Subtypes[0] : null;

    /// <summary>
    /// The name of the one type a declaration of the variable can state for these subtypes (<strong>RD-VBAL §2.4.4</strong>), by the rules that resolve the
    /// candidates of a deferred type (<see cref="IVBInferableTypeExtensions.Resolve"/>): <c>Integer</c> and <c>Long</c> give <c>Long</c>,
    /// two classes give <c>Object</c>, and a <c>Boolean</c> with any other subtype gives none.
    /// </summary>
    /// <returns>
    /// The name of the type (a class is its name as the subtype states it); <see langword="null"/> when the subtypes are not complete, when there are none,
    /// when they resolve to <c>Variant</c>, and when the one subtype is a value no declaration states, such as <c>Empty</c> or <c>Null</c>.
    /// </returns>
    public string? Resolve()
    {
        if (!IsComplete || Subtypes.IsDefaultOrEmpty)
        {
            return null;
        }

        var resolved = IVBInferableTypeExtensions.Resolve(
            Subtypes,
            name => IntrinsicOf(name) is { } type ? IVBInferableTypeExtensions.WideningRank(type) : 0,
            name => IntrinsicOf(name) is { } type ? type is VBObjectType : !IsNoType(name),
            VBTypeNames.VBObject,
            VBTypeNames.VBVariant);
        return IntrinsicOf(resolved) is { } declared
            ? declared is VBVariantType ? null : declared.Name
            : IsNoType(resolved) ? null : resolved;
    }

    private static VBType? IntrinsicOf(string name) => IntrinsicVBTypes.TryResolve(name, is64Bit: true, out var type) ? type : null;

    // the subtypes that are values no declaration states as a type, and are not classes either.
    private static bool IsNoType(string name) => NoTypes.Contains(name);

    private static readonly ImmutableHashSet<string> NoTypes = ImmutableHashSet.Create(
        StringComparer.OrdinalIgnoreCase,
        VBTypeNames.VBEmpty,
        VBTypeNames.VBNull,
        VBTypeNames.VBError,
        VBTypeNames.VBMissing,
        VBTypeNames.VBUnknown,
        VBTypeNames.VBVoid,
        VBTypeNames.VBAny,
        VBTypeNames.VBArray);

    /// <summary>
    /// Whether the specified subtypes are the same as these: the same names, and both complete or neither.
    /// </summary>
    /// <param name="other">The other subtypes.</param>
    /// <returns><see langword="true"/> when they are the same.</returns>
    public bool Equals(VariantSubtypes? other)
        => other is not null && IsComplete == other.IsComplete && Subtypes.AsSpan().SequenceEqual(other.Subtypes.AsSpan());

    /// <inheritdoc/>
    public override int GetHashCode()
        => (Subtypes.IsDefault ? [] : Subtypes).Aggregate(IsComplete.GetHashCode(), (hash, name) => HashCode.Combine(hash, name));
}
