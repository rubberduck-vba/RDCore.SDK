#pragma warning disable IDE0130 // Namespace does not match folder structure
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;

namespace RDCore.SDK.Model.Types;

/// <summary>
/// A <see cref="VBIntrinsicType"/> representing any type of <em>array</em> data type.
/// </summary>
/// <remarks>
/// The <em>managed type</em> of a value of this data type is <c>object[]</c>.
/// </remarks>
/// <param name="ItemType">The data type of the elements of the array.</param>
public abstract record class VBArrayType(VBType ItemType) :
    VBIntrinsicType(VBTypeNames.VBArray)
{
    private static readonly Lazy<VBArrayType> _instance = new(() => new VBResizableArrayType(VBVariantType.TypeInfo), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// Gets an instance of the <c>VBResizableArrayType</c>.
    /// </summary>
    public static VBArrayType TypeInfo => _instance.Value;

    /// <summary>
    /// Whether an array whose elements are of <paramref name="item"/> is an array of the element type <paramref name="expected"/>, as a call binds an
    /// array argument to an array parameter: the static semantics of an argument list check an array argument by it, and a completion list offers an
    /// array by it.
    /// </summary>
    /// <remarks>
    /// Two element types are the same when they are of the same kind and name: an <c>Enum</c> is not taken as a <c>Long</c>, and a fixed-length
    /// <c>String * N</c> is a <c>String</c> of another kind. Two <c>Enum</c> types are the same whatever their names, as the call binds them. A type that is not known
    /// (<see cref="VBUnknownType"/>) is not a type that differs. A <c>LongPtr</c> is the type it is an alias of, whatever its name
    /// (<strong>MS-VBAL §2.2</strong>, <see cref="IntrinsicVBTypes.AliasedTypeOf"/>): <c>LongLong</c> in a 64-bit environment, and <c>Long</c> in a 32-bit one.
    /// </remarks>
    /// <param name="expected">The element type of the array the parameter declares.</param>
    /// <param name="item">The element type of the array given.</param>
    /// <returns><see langword="true"/> when the array given has the same element type, or when either type is not known.</returns>
    public static bool SameElementType(VBType expected, VBType item)
        => expected is VBUnknownType || item is VBUnknownType
            || expected is VBEnumType && item is VBEnumType
            || IsSameNamedType(IntrinsicVBTypes.AliasedTypeOf(expected), IntrinsicVBTypes.AliasedTypeOf(item));

    private static bool IsSameNamedType(VBType expected, VBType item)
        => expected.GetType() == item.GetType() && string.Equals(expected.Name, item.Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets an empty (uninitialized) <c>VBResizableArrayValue</c> of this type's <see cref="ItemType"/>.
    /// </summary>
    /// <remarks>
    /// An array that has no dimensions yet is still an array of what it was declared as: <c>TypeName</c> of a <c>Dim a() As Long</c>
    /// that nothing has <c>ReDim</c>'d is <c>"Long()"</c>. A fresh one each time, an array's cells being mutable storage that no two
    /// variables may share.
    /// </remarks>
    public override VBTypedValue DefaultValue => new VBResizableArrayValue([], ItemType);

    /// <summary>
    /// Recovers the <see cref="VBArrayValue"/> boxed into <paramref name="handle"/> as a
    /// <see cref="VBRuntimeArrayValue"/> — an array's real storage (its element cells) lives on the
    /// array object itself, not in anything a handle could reconstruct piecemeal, so this unboxes the
    /// original instance rather than building a new one.
    /// </summary>
    /// <remarks>
    /// An array read from a binding that is not known (<see cref="BindingKnowledge.ForReading"/>) is not known either, and neither is anything read
    /// from it: the element cells are the stored array's own, shared, but what an element of it is can no longer be relied on.
    /// </remarks>
    public override VBTypedValue CreateValue(IBindingHandle handle)
    {
        var array = ((VBRuntimeValue<VBRuntimeArrayValue>)handle.Value).StoredValue.Array;
        return handle is IndeterminateBindingHandle ? array.AsIndeterminate() : array;
    }
}
