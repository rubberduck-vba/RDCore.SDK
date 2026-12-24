#pragma warning disable IDE0130 // Namespace does not match folder structure
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Model.Values.Intrinsic;

namespace RDCore.SDK.Model.Types;

/// <summary>
/// A <see cref="VBNumericType"/> representing the <c>LongLong</c> data type.
/// </summary>
/// <remarks>
/// The <em>managed type</em> of a value of this data type is <c>long</c>.<br/>
/// 💥 Declarations of this data type are <strong>statically invalid</strong> in a <strong>32-bit</strong> environment.<br/>
/// 👉 Implements <see cref="IIntegralNumericType"/>.<br/>
/// </remarks>
public sealed record class VBLongLongType() : VBNumericType(VBTypeNames.VBLongLong), IIntegralNumericType
{
    private static readonly Lazy<VBLongLongType> _instance = new(() => new(), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// The <c>LongLong</c> data type.
    /// </summary>
    /// <remarks>
    /// This type is statically invalid in a 32-bit environment.
    /// </remarks>
    public static VBLongLongType TypeInfo => _instance.Value;

    private static readonly Lazy<VBLongLongType> _longPtr = new(() => TypeInfo with { Name = VBTypeNames.VBLongPtr }, LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// The <c>LongLong</c> data type as a declaration names it <c>LongPtr</c> in a 64-bit environment (<see cref="IntrinsicVBTypes.LongPtrOf"/>).
    /// </summary>
    /// <remarks>
    /// <strong>MS-VBAL §2.2</strong>: "The LongPtr type alias is valid anywhere its underlying declared type is valid." It differs from
    /// <see cref="TypeInfo"/> by its <see cref="VBType.Name"/> alone, which <see cref="VBType.IsLongPtr"/> tells, and is equal to it. A value of it is a
    /// <see cref="VBLongLongValue"/>, whose type is <see cref="TypeInfo"/>.
    /// </remarks>
    public static VBLongLongType LongPtr => _longPtr.Value;

    private static readonly Lazy<VBLongLongValue> _defaultValue = new(() => VBLongLongType.Zero, LazyThreadSafetyMode.PublicationOnly);
    public override VBTypedValue DefaultValue => _defaultValue.Value;

    private static readonly Lazy<VBLongLongValue> _minValue = new(() => new VBLongLongValue(long.MinValue), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// Gets the minimum representable value for this data type.
    /// </summary>
    public static VBLongLongValue MinValue => _minValue.Value;
    public override double ManagedMinValue => long.MinValue;

    private static readonly Lazy<VBLongLongValue> _maxValue = new(() => new VBLongLongValue(long.MaxValue), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// Gets the maximum representable value for this data type.
    /// </summary>
    public static VBLongLongValue MaxValue => _maxValue.Value;
    public override double ManagedMaxValue => long.MaxValue;

    private static readonly Lazy<VBLongLongValue> _zeroValue = new(() => new VBLongLongValue(0L), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// Gets the value <c>0</c> (zero) representation of this data type.
    /// </summary>
    public static VBLongLongValue Zero => _zeroValue.Value;


    public override VBNumericTypedValue CreateValue(double value) => new VBLongLongValue(Convert.ToInt64(value));
    public override VBTypedValue CreateValue(RDCore.SDK.Model.Values.Bindings.IBindingHandle handle) => new VBLongLongValue(handle);

    // the Double nearest the largest LongLong is 2^63, which is past it: it is left out. The smallest, -2^63, is a Double.
    public override bool Holds(double value) => value >= ManagedMinValue && value < ManagedMaxValue;

    /// <summary>
    /// Whether <paramref name="other"/> is the <c>LongLong</c> data type, whichever of its names it has.
    /// </summary>
    /// <remarks>
    /// <c>LongPtr</c> is an alias, not a type of its own (<strong>MS-VBAL §2.2</strong>): <see cref="LongPtr"/> and <see cref="TypeInfo"/> are equal, and so
    /// are two types made of them, such as arrays. <see cref="VBType.IsLongPtr"/> tells which one a declaration names.
    /// </remarks>
    /// <param name="other">The type to compare with this one; <see langword="null"/> is equal to no type.</param>
    /// <returns><see langword="true"/> for any instance of this type.</returns>
    public bool Equals(VBLongLongType? other) => other is not null;

    /// <inheritdoc/>
    public override int GetHashCode() => EqualityContract.GetHashCode();
}
