using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;
using System.Text;

namespace RDCore.SDK.Model.Values.Intrinsic;

/// <summary>
/// Represents an element of an array of records that the array's block holds with no cell made of it, given to a <c>ByRef</c> parameter declared as the
/// record's type (<strong>MS-VBAL §5.3.1.11</strong>): the element's record and the binding the parameter holds, in one object. Made by
/// <see cref="VBArrayValue.RecordElementAt"/>.
/// </summary>
/// <remarks>
/// <para>
/// The value is a view of the array's block at the element's offsets, as <see cref="VBArrayValue.TryGetRecordAt"/> gives, whose <see cref="RDCore.SDK.Model.Values.Abstract.VBTypedValue.Handle"/>
/// and <see cref="Record"/> are the value itself: a field written in it, or a record let to it (<see cref="VBUserDefinedTypeValue.TryLetFrom"/>,
/// <strong>MS-VBAL §5.4.3.8</strong>), is the element's. It also says which element of which array it is (<see cref="Array"/>, <see cref="FlatIndex"/>), so
/// that a runtime that gives variables addresses can give the parameter the element's address.
/// </para>
/// <para>
/// The value builds the boxed value a binding holds (<see cref="IBindingHandle.Value"/>) only when that is read, once: a caller that reads and writes the
/// fields of <see cref="Record"/> builds none. Its <see cref="VBUserDefinedTypeValue.Value"/>, the address of a record bound to a reference, is not
/// supported: the value is bound to itself, not to a reference.
/// </para>
/// <para>
/// The value is the element's until the array is resized (<c>ReDim</c>, with or without <c>Preserve</c>, <strong>MS-VBAL §5.4.3.3</strong>), which makes
/// the variable hold another array: the value still reads and writes the block of this one, which is then not the variable's. A fixed-size array that is
/// erased (<c>Erase</c>, <strong>MS-VBAL §5.4.3.4</strong>, <see cref="VBArrayValue.ResetElements"/>) or assigned whole (<see cref="VBArrayValue.TryLetFrom"/>)
/// is written in place, and the value reads the result. A caller holds the value only while the array cannot be resized, erased or assigned whole, as a
/// <c>ByRef</c> argument locks the array for its call. A <c>with</c> copy of the value is another view of the element, bound to this value.
/// </para>
/// </remarks>
public sealed record RecordElementValue : VBUserDefinedTypeValue, IRecordElementBinding
{
    private IRuntimeValue? _value;

    // the element at flatIndex of array, a record of shape that block holds with no cell made of it, bound to itself.
    internal RecordElementValue(VBArrayValue array, int flatIndex, ValueBlock block, RecordShape shape)
        : base(InvalidBindingHandle.Default, block, shape, flatIndex * shape.ByteSize, flatIndex * shape.SlotCount, flatIndex * shape.PlaceCount)
    {
        Handle = this;
        (Array, FlatIndex) = (array, flatIndex);
        StartAsElement(start: null);
    }

    /// <inheritdoc/>
    public VBArrayValue Array { get; }

    /// <inheritdoc/>
    public int FlatIndex { get; }

    /// <summary>
    /// The element's record: this value.
    /// </summary>
    public VBUserDefinedTypeValue Record => this;

    /// <summary>
    /// This value boxed as a binding of a record holds it, or the value let to it that could not be written in the element (<see cref="SetValue"/>): built
    /// the first time it is read, and the same object at every read after it.
    /// </summary>
    IRuntimeValue IBindingHandle.Value => _value ??= new VBRuntimeValue<VBRuntimeUserDefinedTypeValue>(new VBRuntimeUserDefinedTypeValue(this));

    /// <inheritdoc/>
    public BindingCapabilities BindingCapabilities => BindingCapabilities.GetValue | BindingCapabilities.SetValue;

    /// <summary>
    /// This value boxed as a binding of a record holds it (<see cref="IBindingHandle.Value"/>).
    /// </summary>
    /// <param name="resolver">Not used.</param>
    /// <returns>The boxed value, the same object at each call.</returns>
    public IRuntimeValue GetValue(IRuntimeSymbolResolver resolver) => ((IBindingHandle)this).Value;

    /// <summary>
    /// Lets the record <paramref name="value"/> holds to the element (<strong>MS-VBAL §5.4.3.8</strong>): a copy of it written in this value, where the
    /// element is (<see cref="VBUserDefinedTypeValue.TryLetFrom"/>).
    /// </summary>
    /// <remarks>
    /// A value that is not a known record of the element's shape, which the copy cannot write, is held instead: <see cref="IBindingHandle.Value"/> reads it,
    /// and the element is left as it was, the way a <see cref="ValueBindingHandle"/> holds a value given to it. <see cref="Record"/> is this value still.
    /// </remarks>
    /// <param name="resolver">Not used.</param>
    /// <param name="value">The value assigned.</param>
    public void SetValue(IRuntimeSymbolResolver resolver, IRuntimeValue value)
    {
        if (value is VBRuntimeValue<VBRuntimeUserDefinedTypeValue> boxed && TryLetFrom(boxed.StoredValue.UserDefinedType))
        {
            return;
        }

        _value = value;
    }

    /// <summary>
    /// Not supported: a record is not invoked.
    /// </summary>
    /// <param name="resolver">Not used.</param>
    /// <param name="args">Not used.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="NotSupportedException">Always.</exception>
    public IRuntimeValue Invoke(IRuntimeSymbolResolver resolver, IRuntimeValue[] args) => throw new NotSupportedException();

    /// <summary>
    /// Prints the type, array and index of this value for <see cref="object.ToString"/>.
    /// </summary>
    /// <remarks>
    /// The value is its own <see cref="RDCore.SDK.Model.Values.Abstract.VBTypedValue.Handle"/> and <see cref="Record"/>: printing either, as a record's members are printed, would print
    /// this value again, forever.
    /// </remarks>
    /// <param name="builder">The builder the members are printed to.</param>
    /// <returns><see langword="true"/>: members were printed.</returns>
    protected override bool PrintMembers(StringBuilder builder)
    {
        builder.Append("TypeInfo = ").Append(TypeInfo.Name);
        builder.Append(", Array = ").Append(Array.TypeInfo.Name);
        builder.Append(", FlatIndex = ").Append(FlatIndex);
        return true;
    }
}
