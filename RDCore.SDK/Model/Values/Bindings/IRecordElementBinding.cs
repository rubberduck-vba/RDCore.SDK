using RDCore.SDK.Model.Values.Intrinsic;

namespace RDCore.SDK.Model.Values.Bindings;

/// <summary>
/// Represents the binding of an element of an array of records, which a caller gives a <c>ByRef</c> parameter declared as the record's type: the parameter
/// is a second name for the element (<strong>MS-VBAL §5.3.1.11</strong>). Given by <see cref="VBArrayValue.RecordElementAt"/>.
/// </summary>
/// <remarks>
/// The binding is a <see cref="RecordElementValue"/>, the element's record and its own binding in one object, when the array's block holds the element
/// with no cell made of it, or else a <see cref="RecordElementBinding"/> that holds the record of the element's cell.
/// </remarks>
public interface IRecordElementBinding : IBindingHandle
{
    /// <summary>
    /// The array the element is an element of.
    /// </summary>
    VBArrayValue Array { get; }

    /// <summary>
    /// The element's index in <see cref="Array"/>, from 0, in the order <see cref="VBArrayValue.ElementAt"/> reads the elements.
    /// </summary>
    int FlatIndex { get; }

    /// <summary>
    /// The element's record: a field written in it, or a record let to it (<see cref="VBUserDefinedTypeValue.TryLetFrom"/>,
    /// <strong>MS-VBAL §5.4.3.8</strong>), is the element's.
    /// </summary>
    VBUserDefinedTypeValue Record { get; }
}
