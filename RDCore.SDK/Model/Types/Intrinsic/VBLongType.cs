#pragma warning disable IDE0130 // Namespace does not match folder structure
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Model.Values.Intrinsic;

namespace RDCore.SDK.Model.Types;

/// <summary>
/// A <see cref="VBNumericType"/> representing the <c>Long</c> data type.
/// </summary>
/// <remarks>
/// The <em>managed type</em> of a value of this data type is <c>int</c>.<br/>
/// 👉 Implements <see cref="IIntegralNumericType"/>.
/// </remarks>
public sealed record class VBLongType() : VBNumericType(VBTypeNames.VBLong), IIntegralNumericType
{
    private static readonly Lazy<VBLongType> _instance = new(() => new(), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// The <c>Long</c> data type.
    /// </summary>
    public static VBLongType TypeInfo => _instance.Value;

    private static readonly Lazy<VBLongType> _longPtr = new(() => TypeInfo with { Name = VBTypeNames.VBLongPtr }, LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// The <c>Long</c> data type as a declaration names it <c>LongPtr</c> in a 32-bit environment (<see cref="IntrinsicVBTypes.LongPtrOf"/>).
    /// </summary>
    /// <remarks>
    /// <strong>MS-VBAL §2.2</strong>: "The LongPtr type alias is valid anywhere its underlying declared type is valid." It differs from
    /// <see cref="TypeInfo"/> by its <see cref="VBType.Name"/> alone, which <see cref="VBType.IsLongPtr"/> tells, and is equal to it. A value of it is a
    /// <see cref="VBLongValue"/>, whose type is <see cref="TypeInfo"/>.
    /// </remarks>
    public static VBLongType LongPtr => _longPtr.Value;

    private static readonly Lazy<VBLongValue> _minValue = new(() 
        => new VBLongValue(int.MinValue), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// Gets the minimum representable value for this data type.
    /// </summary>
    public static VBLongValue MinValue => _minValue.Value;
    public override double ManagedMinValue => int.MinValue;

    private static readonly Lazy<VBLongValue> _maxValue = new(()
        => new VBLongValue(int.MaxValue), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// Gets the maximum representable value for this data type.
    /// </summary>
    public static VBLongValue MaxValue => _maxValue.Value;
    public override double ManagedMaxValue => int.MaxValue;

    private static readonly Lazy<VBLongValue> _zero = new(()
        => new VBLongValue(0), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// Gets the value <c>0</c> (zero) representation of this data type.
    /// </summary>
    public static VBLongValue Zero => _zero.Value;

    public override VBTypedValue DefaultValue => VBLongType.Zero;

    public override VBNumericTypedValue CreateValue(double value) => new VBLongValue(Convert.ToInt32(value));
    public override VBTypedValue CreateValue(RDCore.SDK.Model.Values.Bindings.IBindingHandle handle) => new VBLongValue(handle);

    /// <summary>
    /// Whether <paramref name="other"/> is the <c>Long</c> data type, whichever of its names it has.
    /// </summary>
    /// <remarks>
    /// <c>LongPtr</c> is an alias, not a type of its own (<strong>MS-VBAL §2.2</strong>): <see cref="LongPtr"/> and <see cref="TypeInfo"/> are equal, and so
    /// are two types made of them, such as arrays. <see cref="VBType.IsLongPtr"/> tells which one a declaration names.
    /// </remarks>
    /// <param name="other">The type to compare with this one; <see langword="null"/> is equal to no type.</param>
    /// <returns><see langword="true"/> for any instance of this type.</returns>
    public bool Equals(VBLongType? other) => other is not null;

    /// <inheritdoc/>
    public override int GetHashCode() => EqualityContract.GetHashCode();
}
