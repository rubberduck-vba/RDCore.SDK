#pragma warning disable IDE0130 // Namespace does not match folder structure
using RDCore.SDK.Model.Types.Abstract;

namespace RDCore.SDK.Model.Types;

/// <summary>
/// A <see cref="VBArrayType"/> representing the data type of any <em>resizable array</em>.
/// </summary>
/// <param name="ItemType">The <em>declared type</em> of the array elements.</param>
public record class VBResizableArrayType(VBType ItemType) : VBArrayType(ItemType)
{
    private static readonly Lazy<VBResizableArrayType> _instance = new(() => new VBResizableArrayType(VBVariantType.TypeInfo), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// The <c>Array()</c> resizable array data type.
    /// </summary>
    public static new VBArrayType TypeInfo => _instance.Value;

    /// <summary>
    /// The resizable array type of an element type: <see cref="VBResizableByteArrayType"/> for <c>Byte</c>, the array a <c>String</c> is let-coerced to
    /// and from (<strong>MS-VBAL §5.5.1.2.6</strong>).
    /// </summary>
    /// <param name="itemType">The <em>declared type</em> of the array elements.</param>
    /// <returns>The array type.</returns>
    public static VBArrayType Of(VBType itemType) => itemType is VBByteType ? VBResizableByteArrayType.TypeInfo : new VBResizableArrayType(itemType);
}
