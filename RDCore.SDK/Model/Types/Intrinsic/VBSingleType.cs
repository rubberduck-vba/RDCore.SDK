#pragma warning disable IDE0130 // Namespace does not match folder structure
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Model.Values.Intrinsic;

namespace RDCore.SDK.Model.Types;

/// <summary>
/// A <see cref="VBNumericType"/> representing the <c>Single</c> data type.
/// </summary>
/// <remarks>
/// The <em>managed type</em> of a value of this data type is <c>float</c>.<br/>
/// 👉 Implements <see cref="IFloatingPointNumericType"/>.
/// </remarks>
public sealed record class VBSingleType() : VBNumericType(VBTypeNames.VBSingle), IFloatingPointNumericType
{
    /// <summary>
    /// The number of significant digits retained in a String representation of a value of this type.
    /// </summary>
    public const int SignificantIntegerDigits = 7;

    private static readonly Lazy<VBSingleType> _instance = new(() => new(), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// The <c>Single</c> data type.
    /// </summary>
    public static VBSingleType TypeInfo => _instance.Value;

    private static readonly Lazy<VBSingleValue> _defaultValue = new(() => VBSingleType.Zero, LazyThreadSafetyMode.PublicationOnly);
    public override VBTypedValue DefaultValue => _defaultValue.Value;

    private static readonly Lazy<VBSingleValue> _minValue = new(() => new VBSingleValue(float.MinValue), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// Gets the minimum representable value for this data type.
    /// </summary>
    public static VBSingleValue MinValue => _minValue.Value;
    public override double ManagedMinValue => float.MinValue;

    private static readonly Lazy<VBSingleValue> _maxValue = new(() => new VBSingleValue(float.MaxValue), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// Gets the maximum representable value for this data type.
    /// </summary>
    public static VBSingleValue MaxValue => _maxValue.Value;
    public override double ManagedMaxValue => float.MaxValue;

    /// <summary>
    /// Whether a <see cref="double"/> is within the range of a <c>Single</c> (<strong>MS-VBAL §5.5.1.2.1</strong>): whether the <c>Single</c> nearest it is
    /// finite.
    /// </summary>
    /// <param name="value">The value. An infinity and a <c>NaN</c> are within no range.</param>
    /// <remarks>
    /// The value is rounded first, and then checked, as MS-VBA does (observed in Excel): <c>3.4028235E+38</c>, a little past
    /// <see cref="ManagedMaxValue"/>, rounds to it and is within the range, and <c>3.4028236E+38</c>, which rounds past it, is not.
    /// </remarks>
    public override bool Holds(double value) => float.IsFinite((float)value);

    private static readonly Lazy<VBSingleValue> _zero = new(() => new VBSingleValue(0f), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// Gets the value <c>0</c> (zero) representation of this data type.
    /// </summary>
    public static VBSingleValue Zero => _zero.Value;


    public override VBNumericTypedValue CreateValue(double value) => new VBSingleValue(Convert.ToSingle(value));
    public override VBTypedValue CreateValue(RDCore.SDK.Model.Values.Bindings.IBindingHandle handle) => new VBSingleValue(handle);
}
