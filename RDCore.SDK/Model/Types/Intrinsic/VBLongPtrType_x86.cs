#pragma warning disable IDE0130 // Namespace does not match folder structure
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Model.Values.Intrinsic;

namespace RDCore.SDK.Model.Types;

/// <summary>
/// A <see cref="VBIntrinsicType"/> representing the <c>LongPtr</c> data type <em>in the context of a <strong>32-bit</strong> execution environment</em>.
/// </summary>
/// <remarks>
/// The <em>managed type</em> of a value of this data type is <c>int</c>.<br/>
/// This is the type of a <see cref="VBLongPtrValue"/>. The SDK binds a declaration <c>As LongPtr</c> in a 32-bit environment to
/// <see cref="VBLongType.LongPtr"/> (<see cref="IntrinsicVBTypes.LongPtrOf"/>), so to ask whether a declared type is <c>LongPtr</c>, read
/// <see cref="VBType.IsLongPtr"/> rather than test for this class.
/// </remarks>
public record class VBLongPtrType_x86() : VBIntrinsicType(VBTypeNames.VBLongPtr)
{
    public static int BitnessAwarePtrSize => sizeof(Int32);

    private static readonly Lazy<VBLongPtrType_x86> _instance = new(() => new(), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// The <c>LongPtr</c> data type (32-bit).
    /// </summary>
    public static VBLongPtrType_x86 TypeInfo => _instance.Value;

    private static readonly Lazy<VBLongPtrValue> _defaultValue = new(() => VBLongPtrType_x86.Zero, LazyThreadSafetyMode.PublicationOnly);
    public override VBTypedValue DefaultValue => _defaultValue.Value;

    private static readonly Lazy<VBLongPtrValue> _minValue = new(() 
        => new VBLongPtrValue(Int32.MinValue), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// Gets the minimum representable value for this data type.
    /// </summary>
    public static VBLongPtrValue MinValue => _minValue.Value;

    private static readonly Lazy<VBLongPtrValue> _maxValue = new(() 
        => new VBLongPtrValue(Int32.MaxValue), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// Gets the maximum representable value for this data type.
    /// </summary>
    public static VBLongPtrValue MaxValue => _maxValue.Value;

    private static readonly Lazy<VBLongPtrValue> _zero = new(() 
        => new VBLongPtrValue(0), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// Gets the value <c>0</c> (zero) representation of this data type.
    /// </summary>
    public static VBLongPtrValue Zero => _zero.Value;

    // a cell read as a 32-bit LongPtr is a value of this type, 4 bytes wide.
    public override VBTypedValue CreateValue(RDCore.SDK.Model.Values.Bindings.IBindingHandle handle) => new VBLongPtrValue(handle, is64Bit: false);
}
