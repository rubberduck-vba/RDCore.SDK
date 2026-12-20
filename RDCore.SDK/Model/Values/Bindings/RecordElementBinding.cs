using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;

namespace RDCore.SDK.Model.Values.Bindings;

/// <summary>
/// Represents the binding of an element of an array of records, which a caller gives a <c>ByRef</c> parameter declared as the record's type: the parameter
/// is a second name for the element (<strong>MS-VBAL §5.3.1.11</strong>). Made by <see cref="VBArrayValue.RecordElementAt"/> for an element that has a cell,
/// or that the array's block cannot give a view of: the binding of an element the block holds with no cell is a <see cref="RecordElementValue"/>.
/// </summary>
/// <remarks>
/// <para>
/// The binding holds the element's <see cref="Record"/>, the record of the element's cell, the element itself: a field written in it, or a record let to it
/// (<see cref="VBUserDefinedTypeValue.TryLetFrom"/>, <strong>MS-VBAL §5.4.3.8</strong>), is the element's. It also says which element of which array it is
/// (<see cref="Array"/>, <see cref="FlatIndex"/>), so that a runtime that gives variables addresses can give the parameter the element's address.
/// </para>
/// <para>
/// The binding builds the boxed value a binding holds (<see cref="Value"/>) only when that is read, once: a caller that reads and writes the fields of
/// <see cref="Record"/> builds none.
/// </para>
/// <para>
/// The binding is the element's until the array is resized (<c>ReDim</c>, <strong>MS-VBAL §5.4.3.3</strong>), which makes the variable hold another array.
/// A fixed-size array that is erased (<c>Erase</c>, <strong>MS-VBAL §5.4.3.4</strong>) or assigned whole is written in place, and the binding reads the
/// result. A caller holds the binding only while the array cannot be resized, erased or assigned whole, as a <c>ByRef</c> argument locks the array for its
/// call.
/// </para>
/// </remarks>
public sealed class RecordElementBinding : IRecordElementBinding
{
    private VBUserDefinedTypeValue? _record;
    private IRuntimeValue? _value;

    // the binding of the element at flatIndex of array, which holds no record until VBArrayValue.RecordElementAt gives it one (Holding).
    internal RecordElementBinding(VBArrayValue array, int flatIndex) => (Array, FlatIndex) = (array, flatIndex);

    /// <summary>
    /// The array the element is an element of.
    /// </summary>
    public VBArrayValue Array { get; }

    /// <summary>
    /// The element's index in <see cref="Array"/>, from 0, in the order <see cref="VBArrayValue.ElementAt"/> reads the elements.
    /// </summary>
    public int FlatIndex { get; }

    /// <summary>
    /// The element's record: the record of the element's cell (<see cref="VBArrayValue.CellAt"/>), or the record of a value let to this binding that could
    /// not be written in the element (<see cref="SetValue"/>).
    /// </summary>
    public VBUserDefinedTypeValue Record => _record!;

    /// <summary>
    /// The <see cref="Record"/>, boxed as a binding of a record holds it: built the first time it is read, and the same object at every read after it.
    /// </summary>
    public IRuntimeValue Value => _value ??= new VBRuntimeValue<VBRuntimeUserDefinedTypeValue>(new VBRuntimeUserDefinedTypeValue(Record));

    /// <inheritdoc/>
    public BindingCapabilities BindingCapabilities => BindingCapabilities.GetValue | BindingCapabilities.SetValue;

    /// <inheritdoc/>
    public IRuntimeValue GetValue(IRuntimeSymbolResolver resolver) => Value;

    /// <summary>
    /// Lets the record <paramref name="value"/> holds to the element (<strong>MS-VBAL §5.4.3.8</strong>): a copy of it written in <see cref="Record"/>,
    /// where the element is (<see cref="VBUserDefinedTypeValue.TryLetFrom"/>).
    /// </summary>
    /// <remarks>
    /// A value that is not a known record of the element's shape, which the copy cannot write, is held by the binding instead: <see cref="Value"/> reads it,
    /// <see cref="Record"/> reads the record it holds, if it holds one, and the element is left as it was,
    /// the way a <see cref="ValueBindingHandle"/> holds a value given to it.
    /// </remarks>
    /// <param name="resolver">Not used.</param>
    /// <param name="value">The value assigned.</param>
    public void SetValue(IRuntimeSymbolResolver resolver, IRuntimeValue value)
    {
        var record = value is VBRuntimeValue<VBRuntimeUserDefinedTypeValue> boxed ? boxed.StoredValue.UserDefinedType : null;
        if (record is not null && Record.TryLetFrom(record))
        {
            return;
        }

        (_value, _record) = (value, record ?? _record);
    }

    /// <summary>
    /// Not supported: a record is not invoked.
    /// </summary>
    /// <param name="resolver">Not used.</param>
    /// <param name="args">Not used.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="NotSupportedException">Always.</exception>
    public IRuntimeValue Invoke(IRuntimeSymbolResolver resolver, IRuntimeValue[] args) => throw new NotSupportedException();

    // this binding, holding record.
    internal RecordElementBinding Holding(VBUserDefinedTypeValue record)
    {
        _record = record;
        return this;
    }
}
