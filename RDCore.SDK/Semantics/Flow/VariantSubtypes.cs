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
    /// <remarks>
    /// <c>LongPtr</c> and the type it is an alias of in the environment (<strong>MS-VBAL §2.2</strong>) are one subtype, named <c>LongPtr</c>, as they are one
    /// candidate of a deferred type (<see cref="IVBInferableTypeExtensions.MergeCandidate"/>).
    /// </remarks>
    /// <param name="subtypes">The names of the subtypes of the values the code gives, in any order and with repeats.</param>
    /// <param name="isComplete">Whether every value the code gives has a known subtype.</param>
    /// <param name="is64Bit">
    /// Whether the environment the code is analyzed for is 64-bit (<see cref="ModuleSemanticModel.Is64Bit"/>), which says what <c>LongPtr</c> is an alias of.
    /// Pass it whenever it is known. With <see langword="null"/>, <c>LongPtr</c> and <c>LongLong</c> or <c>Long</c> stay two subtypes, so a
    /// variable given both has no <see cref="OnlySubtype"/>, and <see cref="Is64Bit"/> is <see langword="null"/>.
    /// </param>
    /// <returns>The subtypes.</returns>
    public static VariantSubtypes Of(IEnumerable<string> subtypes, bool isComplete, bool? is64Bit)
    {
        var names = subtypes.ToHashSet(StringComparer.Ordinal);
        var longPtrIs64Bit = names.Contains(VBTypeNames.VBLongPtr) ? is64Bit : null;
        if (longPtrIs64Bit is { } isWide)
        {
            names.Remove(isWide ? VBTypeNames.VBLongLong : VBTypeNames.VBLong);
        }

        return new([.. names.Order(StringComparer.Ordinal)], isComplete) { Is64Bit = longPtrIs64Bit };
    }

    /// <summary>
    /// When <c>LongPtr</c> is one of the <see cref="Subtypes"/>, whether it is the <c>LongLong</c> of a 64-bit environment, as opposed to the <c>Long</c> of a
    /// 32-bit one (<strong>MS-VBAL §2.2</strong>). <see langword="null"/> when it is not one of them, and when the bitness is not known (the host does not say,
    /// or <see cref="Of"/> was given none): <see cref="Resolve"/> then takes it as a <c>LongLong</c>.
    /// </summary>
    public bool? Is64Bit { get; init; }

    /// <summary>
    /// Whether one of the values the code gives has a declared type that is <c>LongPtr</c>, or is an array of <c>LongPtr</c>
    /// (<see cref="DeclaredTypeKinds.IsLongPtr"/>, <strong>MS-VBAL §2.2</strong>). <see langword="false"/> when every value has a known subtype and
    /// none is one; <see langword="null"/> when not known, which is never "no": no value is known to be one and the subtypes of some are not known, or
    /// the host does not say.
    /// </summary>
    /// <remarks>
    /// It takes no part in equality, as <see cref="VBType.IsLongPtr"/> takes none.
    /// </remarks>
    public bool? HasLongPtr { get; init; }

    /// <summary>
    /// The subtypes of values of the specified declared types (<see cref="Of"/>), complete when each value has one, with whether one of them is
    /// <c>LongPtr</c> (<see cref="HasLongPtr"/>). The bitness <see cref="Of"/> takes is that of the <c>LongPtr</c> types among them.
    /// </summary>
    /// <param name="types">
    /// The declared type of each value the code gives, in any order and with repeats; <see langword="null"/> for a value whose subtype is not known.
    /// </param>
    /// <returns>The subtypes.</returns>
    public static VariantSubtypes OfTypes(IEnumerable<VBType?> types)
    {
        var values = types.ToArray();
        var longPtrs = values.Select(DeclaredTypeKinds.IsLongPtr).ToArray();
        // null where no value is a LongPtr: a type of the project that has that name is an alias of nothing.
        bool? is64Bit = values.FirstOrDefault(type => type is { IsLongPtr: true }) is { } longPtr ? longPtr is VBLongLongType or VBLongPtrType_x64 : null;
        return Of(values.OfType<VBType>().Select(type => type.Name), isComplete: values.All(type => type is not null), is64Bit) with
        {
            HasLongPtr = longPtrs.Any(isLongPtr => isLongPtr == true) ? true : longPtrs.All(isLongPtr => isLongPtr == false) ? false : null,
        };
    }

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

    private VBType? IntrinsicOf(string name) => IntrinsicVBTypes.TryResolve(name, Is64Bit ?? true, out var type) ? type : null;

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
    /// Whether the specified subtypes are the same as these: the same names, both complete or neither, and the same <see cref="Is64Bit"/>.
    /// </summary>
    /// <param name="other">The other subtypes.</param>
    /// <returns><see langword="true"/> when they are the same.</returns>
    public bool Equals(VariantSubtypes? other)
        => other is not null && IsComplete == other.IsComplete && Is64Bit == other.Is64Bit && Subtypes.AsSpan().SequenceEqual(other.Subtypes.AsSpan());

    /// <inheritdoc/>
    public override int GetHashCode()
        => (Subtypes.IsDefault ? [] : Subtypes).Aggregate(HashCode.Combine(IsComplete, Is64Bit), (hash, name) => HashCode.Combine(hash, name));
}
