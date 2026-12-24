using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace RDCore.SDK.Model.Values.Intrinsic;

/// <summary>
/// A <see cref="VBTypedValue"/> representing a runtime value of the <see cref="VBArrayType"/> data type.
/// </summary>
/// <remarks>
/// <para>
/// 👉 The element store is a single flat block of <see cref="IBindingHandle"/> cells addressed in
/// <strong>column-major</strong> order (the first subscript varies fastest, as an OLE <c>SAFEARRAY</c>).
/// Bounds live in <see cref="Dimensions"/> as metadata (<c>LBound</c>/<c>UBound</c>/rank); the cells
/// are mutable storage. An uninitialized array (<c>Dim a()</c>) has no dimensions and no cells.
/// </para>
/// <para>
/// An element's cell is made the first time the element is read, written or given to a caller (<see cref="CellAt"/>), and not when the array is:
/// an array of millions of elements has no cell until its elements are used. A cell is made as the array's constructor would have made it, holding
/// the element type's default value, so when it is made is not something a caller sees.
/// </para>
/// <para>
/// The elements of an array of a fixed-width intrinsic type (<see cref="ElementEncoding"/>) are bytes of one <see cref="ValueBlock"/>, side by side in the
/// same order. Such an element keeps no cell: each time it is read through a cell or given to a caller, a <see cref="BlockBytesCell"/> of the block is made
/// for it, which reads and writes the element's bytes, so that two cells of one element are one variable (<see cref="IsCellOfAnElement"/> tells one).
/// Writing an element (<see cref="TryWriteElementAt"/>, <see cref="TryLetElementAt"/>, <see cref="TrySetElementAt"/>) makes none, nor does copying,
/// letting, resetting, forgetting or preserving the array.
/// </para>
/// <para>
/// The elements of an array of a user-defined type are records of one <see cref="ValueBlock"/>, laid end to end in the same order. An element's cell holds a
/// view of the block at the element's offsets (<see cref="VBUserDefinedTypeValue"/>), made as other cells are and kept, and a copy of the array
/// (<see cref="DataCopy"/>) copies each record into the copy's block. A field of a fixed-width type of an element that has no cell is read and written in
/// the block, with no cell made (<see cref="TryGetRecordField"/>): such an element is what the block holds at its offsets.
/// </para>
/// <para>
/// An element of an array of <c>Variant</c>s that was let a number, a <c>Boolean</c> or a <c>Date</c> by <see cref="TryWriteVariantAt"/> is held in place,
/// side by side with the others: its type and its 8 bytes. It has no cell until something needs one, as an element that holds its type's default value has
/// none; the cell then holds the value, and holds the element from there on.
/// </para>
/// </remarks>
public abstract record class VBArrayValue : VBTypedValue
{
    // the cells this array and the views a `with` makes of it share, each made as it is first needed.
    private ElementStore _store;

    // the cells this view was given in place of the shared ones (TrySetElementAt), by flat index; null until it is given one.
    private IBindingHandle?[]? _own;

    // the bounds, and the number of elements they say: the init of Dimensions, which a `with` runs after the copy, is the one place that changes either.
    private ImmutableArray<VBArrayDimension> _dimensions;
    private int _length;

    /// <summary>
    /// Creates an array value with the given dimension bounds and element type.
    /// </summary>
    /// <param name="dimensions">The lower and upper bound of each dimension, outermost first.</param>
    /// <param name="itemType">The element type. Use <see cref="VBVariantType"/> when unspecified.</param>
    /// <param name="elementDefault">What each element starts as, when it is more than the element type's own default value can say
    /// (<see cref="IVariableDefaults.ElementDefaultOf"/>); <see langword="null"/> for that default. For an array of records it is called once, when the
    /// first element is made, and each element starts as the record it gives.</param>
    /// <param name="elementCell">Makes the cell each element is stored in, holding the element type's default value, when the runtime stores elements of
    /// <paramref name="itemType"/> in cells of its own (<see cref="IVariableDefaults.ElementCellOf"/>); <see langword="null"/> for a cell that holds the
    /// default value as it is. Not used for an element that is a record, which starts as <paramref name="elementDefault"/> says, nor for an element held as
    /// bytes (<see cref="ElementEncoding"/>).</param>
    /// <exception cref="InsufficientMemoryException">The bounds are those of more elements than any array holds (<see cref="Array.MaxLength"/>).</exception>
    protected VBArrayValue((int lBound, int uBound)[] dimensions, VBType itemType, Func<VBTypedValue>? elementDefault = null, Func<IBindingHandle>? elementCell = null)
        : base(VBArrayType.TypeInfo)
    {
        ItemType = itemType;
        _dimensions = [.. dimensions.Select(d => new VBArrayDimension(d.lBound, d.uBound))];
        _length = LengthOf(_dimensions);
        _store = new ElementStore(_length, itemType, elementDefault, itemType is VBUserDefinedType ? null : elementCell);
    }

    /// <summary>
    /// Creates an array value bound to <paramref name="handle"/>. The array's own binding is a
    /// <em>storage</em> concern distinct from the element cells; it is currently inert (see the
    /// session-storage follow-up).
    /// </summary>
    protected VBArrayValue(IBindingHandle handle, (int lBound, int uBound)[] dimensions, VBType itemType)
        : this(dimensions, itemType)
    {
        Handle = handle;
    }

    // C# records synthesize `with` from a memberwise copy constructor. This one gives a `with`-derived copy
    // (TryAllocateIn's included) slots of its own, so that replacing an element's cell in one
    // (TrySetElement) does not replace it in the other - but the cells in those slots are the same
    // cells, and a write to one is seen by both: a `with` is another view of the array. The views share
    // the store, so a cell one of them makes is the cell of every other. The copy an assignment makes,
    // which shares nothing, is DataCopy.
    protected VBArrayValue(VBArrayValue original) : base(original)
    {
        ItemType = original.ItemType;
        _dimensions = original._dimensions;
        _length = original._length;
        _store = original._store;
        _own = original._own is null ? null : [.. original._own];
    }

    // the cell of the element at a flat index in this view, made where it is not yet.
    private IBindingHandle Cell(int index) => _own?[index] ?? _store.Made(index);

    // the cell of the element at a flat index in this view, or none where it is not made yet.
    private IBindingHandle? MadeCell(int index) => _own?[index] ?? _store.MadeOrNone(index);

    // whether any cell of this view is made: an array none of whose cells is made holds its element type's default value in each element.
    private bool AnyMade => _own is not null || _store.AnyMade;

    // as many as the shared cells, and not as this view's bounds say: a view of this one can have more elements (Dimensions).
    private void SetCell(int index, IBindingHandle cell) => (_own ??= new IBindingHandle?[_store.Length])[index] = cell;

    /// <summary>
    /// A copy of this array that shares no cell with it: the copy an assignment makes of an array (<see cref="DataValues"/>).
    /// </summary>
    /// <remarks>
    /// Each element is a copy in a cell of its own, deep through what a <c>Variant</c> element holds, and the copy is bound to no storage: it is
    /// whichever variable it is assigned to that gives it an address. Elements held as bytes (<see cref="ElementEncoding"/>) are a copy of the bytes, and
    /// of what is known of them, with no cell made. An element of an array of <c>Variant</c>s held in place (<see cref="TryReadVariantAt"/>) is held in
    /// place in the copy, and a record with no cell (<see cref="TryGetRecordField"/>) is a copy of its bytes in the copy's block.
    /// </remarks>
    public VBArrayValue DataCopy()
    {
        var copy = this with { Handle = InvalidBindingHandle.Default };
        copy._store = _store.Fresh();
        copy._own = null;
        if (_store.IsBytes)
        {
            // a copy of the bytes, and of what is known of them: no cell is made of either array.
            copy._store.BlockFrom(_store.BlockOrNone);
            return copy;
        }

        // a record with no cell is the bytes of the block, and what is known of them (TryGetRecordField); one with a cell is copied from its cell below.
        if (_store.Records is not null)
        {
            copy._store.BlockFrom(_store.BlockOrNone);
        }

        copy._store.VariantsFrom(_store, _length);
        if (!AnyMade)
        {
            return copy;
        }

        // an element whose cell is not made holds the default value or a Variant's held in place, as the copy's own element does until its cell is made.
        for (var index = 0; index < _length; index++)
        {
            if (MadeCell(index) is { } cell)
            {
                copy._store.AdoptCopyOf(index, cell);
            }
        }

        return copy;
    }

    /// <summary>
    /// Let-assigns the elements of <paramref name="source"/> to the elements of this array, in place (MS-VBAL §5.4.3.8). A fixed-size array
    /// field of a record is let this way when the record is let, since the record holds the array's elements itself.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each element is written in its own cell, which a <c>ByRef</c> parameter given the element is bound to (MS-VBAL §5.3.1.11), so the parameter reads
    /// what the element holds after the assignment: an element of an object type or a <c>Variant</c> as much as one of a scalar type. An element that is
    /// a record is let in place in its turn (<see cref="VBUserDefinedTypeValue.TryLetFrom"/>). The bytes of the records with no cell, and what is known of
    /// them, are let those of <paramref name="source"/>'s block (<see cref="TryGetRecordField"/>).
    /// </para>
    /// <para>
    /// An element whose cell cannot be written, one never assigned, is given the cell of <paramref name="source"/>'s element instead: no <c>ByRef</c>
    /// parameter is bound to it, since passing the element gives it a cell that can be written first. <paramref name="source"/> is the copy the
    /// assignment made (<see cref="DataCopy"/>), which shares no cell with anything else.
    /// </para>
    /// </remarks>
    /// <param name="source">The array assigned, of this array's element type and bounds.</param>
    /// <returns><see langword="false"/> when <paramref name="source"/> has another element type or other bounds, and nothing is written.</returns>
    public bool TryLetFrom(VBArrayValue source)
    {
        if (!Equals(ItemType, source.ItemType) || !Dimensions.SequenceEqual(source.Dimensions) || _length != source._length)
        {
            return false;
        }

        if (_store.IsBytes)
        {
            // the bytes are written where they are, which each cell made of an element reads.
            LetBytesFrom(source, _length);
            return true;
        }

        // the bytes of the records with no cell are let those of source's block here (TryGetRecordField); a record with a cell is let in place below.
        if (_store.Records is not null)
        {
            LetBytesFrom(source, _length);
        }

        if (AnyMade || source.AnyMade || _store.AnyVariant || source._store.AnyVariant)
        {
            for (var index = 0; index < _length; index++)
            {
                // two elements whose cells are not made both hold the default value, or a Variant's held in place: there is nothing else to write, but what is
                // known of the default (below).
                if (MadeCell(index) is null && source.MadeCell(index) is null)
                {
                    _store.VariantFrom(source._store, index);
                    continue;
                }

                var (to, from) = (Cell(index), source.Cell(index));
                if (ItemType is VBUserDefinedType ? !IsRecordLetInPlace(to, from) : !IsWrittenInItsCell(to, from))
                {
                    SetCell(index, from);
                }
            }
        }

        // an element not made in either array is let the default value as the source knows it; a record's cell is not written, but its fields.
        if (ItemType is not VBUserDefinedType)
        {
            _store.Unmade = source._store.Unmade;
        }

        return true;
    }

    /// <summary>
    /// Gives each element of this array the default value of its element type, in place: the array keeps its bounds, and a <c>ByRef</c> parameter given
    /// an element (MS-VBAL §5.3.1.11) reads the default.
    /// </summary>
    /// <remarks>
    /// An element that is a record with a cell has each of its fields reset in its turn (<see cref="VBUserDefinedTypeValue.TryResetFieldAt"/>). The bytes
    /// of the records with no cell are the array's block's, which is cleared, and known (<see cref="TryGetRecordField"/>). Any other element never assigned
    /// is left as it is, since it already holds the default.
    /// </remarks>
    public void ResetElements()
    {
        // the bytes of a record with no cell are the block's: zero, and known (TryGetRecordField).
        _store.BlockOrNone?.Clear(_store.PlacesOf(_length), _store.BytesOf(_length));
        if (_store.IsBytes)
        {
            return;
        }

        // an element whose cell is not made holds the default, which is then known, as a cell written the default is; a record's cell is not written, but
        // its fields.
        if (ItemType is not VBUserDefinedType)
        {
            _store.Unmade = UnmadeKnowledge.Known;
            _store.ClearVariants();
        }

        if (!AnyMade)
        {
            return;
        }

        for (var index = 0; index < _length; index++)
        {
            if (MadeCell(index) is not { } to)
            {
                continue;
            }

            if (ItemType is VBUserDefinedType)
            {
                if (to.Value is VBRuntimeValue<VBRuntimeUserDefinedTypeValue> { StoredValue.UserDefinedType: { } record })
                {
                    for (var field = 0; field < record.FieldCount; field++)
                    {
                        _ = record.TryResetFieldAt(field);
                    }
                }

                continue;
            }

            _ = IsWrittenInItsCell(to, InvalidBindingHandle.Default);
        }
    }

    /// <summary>
    /// Let-assigns <paramref name="value"/> to the element at a flat index, in the order <see cref="ElementAt"/> reads them, in its own cell: a
    /// <c>ByRef</c> parameter given the element (MS-VBAL §5.3.1.11) reads the value assigned, as it does after <see cref="TryLetFrom"/>.
    /// </summary>
    /// <remarks>
    /// An element whose cell cannot be written, one never assigned, is given the cell of <paramref name="value"/> instead, which must share no cell with
    /// anything else. An element held as bytes (<see cref="ElementEncoding"/>) is written what <paramref name="value"/> holds, where it is, and no cell is
    /// made of it.
    /// </remarks>
    /// <param name="flatIndex">From 0 to <see cref="Length"/> - 1.</param>
    /// <param name="value">The value to assign, of the array's element type.</param>
    /// <returns><see langword="false"/> when there is no element at the index.</returns>
    public bool TryLetElementAt(int flatIndex, VBTypedValue value)
    {
        if (flatIndex < 0 || flatIndex >= _length)
        {
            return false;
        }

        if (_store.IsBytes)
        {
            WriteBytes(flatIndex, value.Handle);
        }
        else if (!IsWrittenInItsCell(Cell(flatIndex), value.Handle))
        {
            SetCell(flatIndex, value.Handle);
        }

        return true;
    }

    /// <summary>
    /// Let-assigns <paramref name="source"/>, a record of this array's element type, to the record of the element at a flat index, in place
    /// (<strong>MS-VBAL §5.4.3.8</strong>): a copy of <paramref name="source"/> (<strong>MS-VBAL §5.5.1.2.8</strong>), written where the element's record
    /// is, as <see cref="VBUserDefinedTypeValue.TryLetFrom"/> lets a record. No cell is made of the element when none is needed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The bytes of <paramref name="source"/> are copied over the element's at once, with whether each is known, and each of its reference fields is let into
    /// the element's as <see cref="VBUserDefinedTypeValue.TryLetFrom"/> lets it, a copy that shares no cell with <paramref name="source"/>. An element that has
    /// no cell (<see cref="MadeCells"/>) is written where the array's block holds it, which its cell, once made, is a view of: no cell is made of an element
    /// of a record of bytes alone, and its fields can still be read and written in place afterwards (<see cref="TryGetRecordField"/>). An element that has a
    /// cell is written where the record its cell holds is, so that a <c>ByRef</c> parameter given the element or one of its fields
    /// (<strong>MS-VBAL §5.3.1.11</strong>) reads the copy.
    /// </para>
    /// <para>
    /// When the answer is <see langword="false"/>, nothing is written, and the caller lets <paramref name="source"/> to the record the element's cell holds
    /// (<see cref="CellAt"/>). The array is neither resized nor checked for a lock, as with <see cref="TryWriteElementAt"/>.
    /// </para>
    /// </remarks>
    /// <param name="flatIndex">From 0 to <see cref="Length"/> minus 1, in the order <see cref="ElementAt"/> reads the elements.</param>
    /// <param name="source">The record assigned, the element's own record included.</param>
    /// <returns><see langword="false"/> when this array is not known or holds no records of <paramref name="source"/>'s
    /// <see cref="VBUserDefinedTypeValue.Shape"/>, there is no element at the index, the element starts as a record of another shape, or
    /// <paramref name="source"/> or the element is not known: the elements with no cell were forgotten (<see cref="ForgetElements"/>), or its cell is not
    /// known or cannot be read and written, or the record it holds is not known.</returns>
    public bool TryLetRecordAt(int flatIndex, VBUserDefinedTypeValue source)
    {
        if (source.IsIndeterminate || !TryLocateRecord(flatIndex, source.Shape, written: true, out var to))
        {
            return false;
        }

        VBUserDefinedTypeValue.Copy(source.Shape, to, source.Location);
        return true;
    }

    /// <summary>
    /// Let-assigns the record of the element at <paramref name="sourceIndex"/> of <paramref name="source"/> to the record of the element at a flat index of
    /// this array, in place (<strong>MS-VBAL §5.4.3.8</strong>): a copy of it (<strong>MS-VBAL §5.5.1.2.8</strong>), as
    /// <see cref="TryLetRecordAt(int, VBUserDefinedTypeValue)"/> lets a record. No cell is made of either element when none is needed.
    /// </summary>
    /// <remarks>
    /// Each element is read or written where <see cref="TryLetRecordAt(int, VBUserDefinedTypeValue)"/> says: an element with no cell where the array's block
    /// holds it, and one with a cell where the record its cell holds is. <paramref name="source"/> can be this array, and the element the same one. When the
    /// answer is <see langword="false"/>, nothing is written, and the caller lets the record of the source element's cell to the record of this element's
    /// (<see cref="CellAt"/>).
    /// </remarks>
    /// <param name="flatIndex">The element assigned: from 0 to <see cref="Length"/> minus 1, in the order <see cref="ElementAt"/> reads the elements.</param>
    /// <param name="source">The array of records the element assigned from is in.</param>
    /// <param name="sourceIndex">The element assigned from, a flat index of <paramref name="source"/>.</param>
    /// <returns><see langword="false"/> when either array is not known or the two do not hold records of one <see cref="RecordShape"/>, there is no element at
    /// either index, either element starts as a record of another shape, or either element is not known, as
    /// <see cref="TryLetRecordAt(int, VBUserDefinedTypeValue)"/> says.</returns>
    public bool TryLetRecordAt(int flatIndex, VBArrayValue source, int sourceIndex)
    {
        if (_store.Records is not { } shape || !source.TryLocateRecord(sourceIndex, shape, written: false, out var from)
            || !TryLocateRecord(flatIndex, shape, written: true, out var to))
        {
            return false;
        }

        VBUserDefinedTypeValue.Copy(shape, to, from);
        return true;
    }

    // where the record of the element at a flat index is, a record of shape, with no cell made of the element where none is needed: an element with no cell
    // is in the block, as its cell would be once made (ElementStore.TryLocateUnmade); one with a cell is where the record its cell holds is, when the cell is
    // known and can be read, and written when the record is. An element with no cell whose record is not all in the block (one with reference fields, which
    // are filled when its cell is made) is given its cell first, as any reader of it would. Nothing is made of an element that is not known.
    internal bool TryLocateRecord(int flatIndex, RecordShape shape, bool written, out RecordLocation at)
    {
        at = default;
        if (IsIndeterminate || (uint)flatIndex >= (uint)_length || !ReferenceEquals(_store.Records, shape))
        {
            return false;
        }

        if (MadeCell(flatIndex) is null)
        {
            if (_store.TryLocateUnmade(flatIndex, out at))
            {
                return true;
            }

            if (_store.Unmade.IsForgotten)
            {
                return false;
            }
        }

        if (KnownRecordIn(Cell(flatIndex), written) is not { } record || !ReferenceEquals(record.Shape, shape))
        {
            return false;
        }

        at = record.Location;
        return true;
    }

    // the record the cell of an element holds, when the cell is known and can be read, and written when written is asked, and the record is known.
    private static VBUserDefinedTypeValue? KnownRecordIn(IBindingHandle cell, bool written)
    {
        var needs = written ? BindingCapabilities.GetValue | BindingCapabilities.SetValue : BindingCapabilities.GetValue;
        return cell is IKnowledgeBinding { IsKnown: true } && (cell.BindingCapabilities & needs) == needs
            && cell.Value is VBRuntimeValue<VBRuntimeUserDefinedTypeValue> { StoredValue.UserDefinedType: { IsIndeterminate: false } record }
                ? record
                : null;
    }

    /// <summary>
    /// The record of the element at a flat index of an array of records, with no cell made of the element: the record its cell holds, when it has one, or
    /// else a view of the array's block at the element's offsets, which is not kept.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The record is the element itself, a variable of the array (<strong>MS-VBAL §2.1</strong>): a field written in it
    /// (<see cref="VBUserDefinedTypeValue.TryLetFieldAt"/>, <see cref="VBUserDefinedTypeValue.TryWriteBytesField"/>) or a record let to it
    /// (<see cref="VBUserDefinedTypeValue.TryLetFrom"/>, <strong>MS-VBAL §5.4.3.8</strong>, <strong>§5.5.1.2.8</strong>) is the element's, and the element
    /// read through its cell, made then or later, reads it. A caller that gives the record to a <c>ByRef</c> parameter (<strong>MS-VBAL §5.3.1.11</strong>)
    /// gives the element.
    /// </para>
    /// <para>
    /// A view is given only of a record of bytes alone (<see cref="RecordShape.SlotCount"/> 0), all of which the block holds: the reference fields of a
    /// record are filled when its cell is made, so a view of one with no cell would have none. Two views of one element are two objects that read and write
    /// the same bytes, and a cell made of the element afterwards is a third. A cell made of a field of a view
    /// (<see cref="VBUserDefinedTypeValue.StoredFieldAt"/>) reads and writes the block, so what is written through it is the element's.
    /// </para>
    /// <para>
    /// The record is the element's until the array is resized (<c>ReDim</c>, <strong>MS-VBAL §5.4.3.3</strong>): that makes the variable hold another array,
    /// whose elements this record is not. A fixed-size array that is erased (<c>Erase</c>, <strong>MS-VBAL §5.4.3.4</strong>, <see cref="ResetElements"/>) or
    /// assigned whole (<see cref="TryLetFrom"/>) is written in place, and the record reads the result. A caller holds the record only while the array cannot
    /// be resized, erased or assigned whole, as a <c>ByRef</c> argument locks the array for its call.
    /// </para>
    /// </remarks>
    /// <param name="flatIndex">From 0 to <see cref="Length"/> minus 1, in the order <see cref="ElementAt"/> reads the elements.</param>
    /// <param name="record">The element's record; <see langword="null"/> when the answer is <see langword="false"/>.</param>
    /// <returns><see langword="false"/> when this array is not known or holds no records, there is no element at the index, or the element is not known (the
    /// elements with no cell were forgotten, <see cref="ForgetElements"/>; its cell is not known or cannot be read, or the record it holds is not known), or
    /// has no cell and is a record with reference fields or starts as a record of another shape: the caller reads the record its cell holds
    /// (<see cref="CellAt"/>).</returns>
    public bool TryGetRecordAt(int flatIndex, [NotNullWhen(true)] out VBUserDefinedTypeValue? record)
    {
        record = null;
        if (IsIndeterminate || (uint)flatIndex >= (uint)_length || _store.Records is not { } shape)
        {
            return false;
        }

        if (MadeCell(flatIndex) is { } cell)
        {
            record = KnownRecordIn(cell, written: false);
            return record is not null;
        }

        if (!_store.TryLocateUnmade(flatIndex, out _))
        {
            return false;
        }

        record = VBUserDefinedTypeValue.ElementOf(_store.Block, shape, flatIndex, start: null);
        return true;
    }

    /// <summary>
    /// The binding of the element at a flat index of an array of records, which a caller gives a <c>ByRef</c> parameter declared as the record's type
    /// (<strong>MS-VBAL §5.3.1.11</strong>): one object, which holds the element's record and says which element of which array it is.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An element with no cell made of it, which the array's block holds (a record of bytes alone, as <see cref="TryGetRecordAt"/> gives a view of), is given
    /// as a <see cref="RecordElementValue"/>: the view of the block at the element's offsets, which is its own binding and its own record, one object. Each
    /// call makes a new one; none is kept.
    /// </para>
    /// <para>
    /// An element that has a cell, or that the block cannot give a view of (a record with reference fields, an element that starts as a record of another shape,
    /// or elements with no cell that were forgotten, <see cref="ForgetElements"/>), is given as a <see cref="RecordElementBinding"/> that holds the record its cell holds (<see cref="CellAt"/>): the cell
    /// is made then, when it was not.
    /// </para>
    /// <para>
    /// Either is the element's until the array is resized (<c>ReDim</c>, with or without <c>Preserve</c>, <strong>MS-VBAL §5.4.3.3</strong>), which makes the
    /// variable hold another array: the binding still reads and writes the elements of this one, which is then not the variable's. A fixed-size array that
    /// is erased (<c>Erase</c>, <strong>MS-VBAL §5.4.3.4</strong>, <see cref="ResetElements"/>) or assigned whole (<see cref="TryLetFrom"/>) is written in
    /// place, and the binding reads the result. A caller holds the binding only while the array cannot be resized, erased or assigned whole, as a
    /// <c>ByRef</c> argument locks the array for its call.
    /// </para>
    /// </remarks>
    /// <param name="flatIndex">From 0 to <see cref="Length"/> minus 1, in the order <see cref="ElementAt"/> reads the elements.</param>
    /// <returns><see langword="null"/> when this array is not known or holds no records, there is no element at the index, or the element's cell holds no
    /// record.</returns>
    public IRecordElementBinding? RecordElementAt(int flatIndex)
    {
        if (IsIndeterminate || (uint)flatIndex >= (uint)_length || _store.Records is not { } shape)
        {
            return null;
        }

        if (MadeCell(flatIndex) is null && _store.TryLocateUnmade(flatIndex, out _))
        {
            return new RecordElementValue(this, flatIndex, _store.Block, shape);
        }

        var record = MadeCell(flatIndex) is { } cell && KnownRecordIn(cell, written: false) is { } known ? known
            : Cell(flatIndex).Value is VBRuntimeValue<VBRuntimeUserDefinedTypeValue> { StoredValue.UserDefinedType: var held } ? held
            : null;
        return record is null ? null : new RecordElementBinding(this, flatIndex).Holding(record);
    }

    // an element held as bytes written what a binding holds, as IsWrittenInItsCell writes a cell: the default for a binding that cannot be read. The bytes are
    // written, and counted, so that each cell made of the element reads them; no cell is made.
    private void WriteBytes(int index, IBindingHandle from)
    {
        var (value, isKnown) = from.BindingCapabilities.HasFlag(BindingCapabilities.GetValue)
            ? (from.Value, from is not IKnowledgeBinding { IsKnown: false })
            : (ItemType.DefaultValue.RuntimeValue, true);
        if (_store.IsLetGo)
        {
            return;
        }

        var block = _store.Block;
        BlockBytesCell.Encode(value, block.Bytes.AsSpan(index * _store.Width), _store.Encoding);
        block.Know(index, isKnown);
        block.Written();
    }

    // the bytes of the first elements of this array, and what is known of them, let what those of source hold, both held as bytes of the same encoding or
    // both records of the same shape: what source never wrote is zero, and known. The reference slots of a record are not let.
    private void LetBytesFrom(VBArrayValue source, int count)
    {
        if (_store.IsLetGo || source._store.IsLetGo)
        {
            _store.LetGo();
        }
        else if (source._store.BlockOrNone is { } from)
        {
            _store.Block.LetFrom(from, _store.PlacesOf(count), _store.BytesOf(count));
        }
        else
        {
            _store.BlockOrNone?.Clear(_store.PlacesOf(count), _store.BytesOf(count));
        }
    }

    /// <summary>
    /// How an element of this array is held as bytes: an element of a fixed-width intrinsic type (<c>Byte</c>, <c>Integer</c>, <c>Boolean</c>, <c>Long</c>,
    /// <c>LongLong</c>, <c>LongPtr</c>, <c>Single</c>, <c>Double</c>, <c>Currency</c>, <c>Date</c>, or an <c>Enum</c>) as the field of a record of the type
    /// is (<see cref="RecordShape"/>); <see cref="RecordFieldEncoding.None"/> for an element held in a cell of its own.
    /// </summary>
    public RecordFieldEncoding ElementEncoding => _store.Encoding;

    /// <summary>
    /// Reads the element at a flat index, held as bytes encoded as <paramref name="encoding"/>, as its payload: an integer, a <c>Boolean</c> as its -1 or 0
    /// and a <c>Currency</c> as its ten-thousandths in <paramref name="integral"/>; a <c>Single</c>, a <c>Double</c> or the serial of a <c>Date</c> in
    /// <paramref name="floating"/>, the other being 0.
    /// </summary>
    /// <remarks>
    /// The element's bytes are read where the array holds them: no cell is made of the element and no value is boxed. Whether the element is known is not
    /// read; an array that is not known (<see cref="VBTypedValue.IsIndeterminate"/>) is read as it holds its bytes.
    /// </remarks>
    /// <param name="flatIndex">From 0 to <see cref="Length"/> - 1, in the order <see cref="ElementAt"/> reads the elements.</param>
    /// <param name="encoding">How the element is encoded, which the caller expects (<see cref="ElementEncoding"/>).</param>
    /// <param name="integral">The payload of an encoding of an integer, a <c>Boolean</c> or a <c>Currency</c>.</param>
    /// <param name="floating">The payload of an encoding of a <c>Single</c> or a <c>Double</c>.</param>
    /// <returns><see langword="false"/> when there is no element at the index, or the elements are not held as bytes encoded as
    /// <paramref name="encoding"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryReadElementAt(int flatIndex, RecordFieldEncoding encoding, out long integral, out double floating)
    {
        if (encoding == RecordFieldEncoding.None || encoding != _store.Encoding || flatIndex < 0 || flatIndex >= _length)
        {
            (integral, floating) = (0, 0);
            return false;
        }

        if (_store.BlockOrNone is not { } block)
        {
            (integral, floating) = (0, 0);
            return true;
        }

        // the encoding is the store's: a caller that knows it when it is compiled reads the bytes with no look at it.
        BlockBytesCell.Read(block.Bytes.AsSpan(flatIndex * RecordShape.WidthOf(encoding)), encoding, out integral, out floating);
        return true;
    }

    /// <summary>
    /// Let-assigns a payload to the element at a flat index, held as bytes encoded as <paramref name="encoding"/>, as <see cref="TryReadElementAt"/> reads
    /// one: the element is known, and each cell made of it reads what was written.
    /// </summary>
    /// <remarks>
    /// The payload is a value of the element type: what a let-coercion to that type makes (<strong>MS-VBAL §5.5.1.2</strong>). No cell is made of the
    /// element and no value is boxed.
    /// </remarks>
    /// <param name="flatIndex">From 0 to <see cref="Length"/> - 1, in the order <see cref="ElementAt"/> reads the elements.</param>
    /// <param name="encoding">How the element is encoded, which the caller expects (<see cref="ElementEncoding"/>).</param>
    /// <param name="integral">The payload of an encoding of an integer, a <c>Boolean</c> or a <c>Currency</c>.</param>
    /// <param name="floating">The payload of an encoding of a <c>Single</c> or a <c>Double</c>.</param>
    /// <returns><see langword="false"/> when there is no element at the index, or the elements are not held as bytes encoded as <paramref name="encoding"/>:
    /// nothing is written.</returns>
    /// <exception cref="OverflowException"><paramref name="integral"/> is out of the range of <paramref name="encoding"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryWriteElementAt(int flatIndex, RecordFieldEncoding encoding, long integral, double floating)
    {
        if (encoding == RecordFieldEncoding.None || encoding != _store.Encoding || flatIndex < 0 || flatIndex >= _length)
        {
            return false;
        }

        // the block is asked for once: an array that has none makes it, or is one that keeps nothing that is written to it.
        if (_store.BlockOrNone is not { } block)
        {
            if (_store.IsLetGo)
            {
                return true;
            }

            block = _store.Block;
        }

        BlockBytesCell.Write(block.Bytes.AsSpan(flatIndex * RecordShape.WidthOf(encoding)), encoding, integral, floating);
        block.Know(flatIndex, isKnown: true);
        block.Written();
        return true;
    }

    /// <summary>
    /// The bytes of the field at <paramref name="place"/> of the record at a flat index of an array of records, held as bytes encoded as
    /// <paramref name="encoding"/>, when the field can be read and written in them as a variable is: the record has no cell, and the field is known and
    /// no cell was made of it. No cell is made of the record or of the field.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A field of an element is a variable of the element's record, written in place (<strong>MS-VBAL §2.1</strong>, <strong>§5.4.3.8</strong>), and the
    /// record is in the array's block (<see cref="ValueBlock"/>): a caller that is given the field's bytes reads its payload in them, and lets the field a
    /// payload of its type by writing them, little-endian, as <see cref="VBUserDefinedTypeValue.TryWriteBytesField"/> writes them, and with nothing else to
    /// do, as <see cref="VBUserDefinedTypeValue.TryGetPlainField"/> says of a record's field. The record of an element with no cell is what the block holds at
    /// the element's offsets: copying, letting, resetting and preserving the array copy and reset the block's bytes, and the cell made of the element later
    /// is a view of them.
    /// </para>
    /// <para>
    /// The answer holds until a cell is made of the record (<see cref="CellAt"/> and the others that read or give an element) or of the field, or the
    /// elements are forgotten (<see cref="ForgetElements"/>); a caller asks again for each access. When the answer is <see langword="false"/>, the caller
    /// reads and writes the field in the record the element's cell holds.
    /// </para>
    /// </remarks>
    /// <param name="flatIndex">From 0 to <see cref="Length"/> minus 1, in the order <see cref="ElementAt"/> reads the elements.</param>
    /// <param name="place">
    /// The field's place in the element's record (<see cref="RecordShape.PlaceOf"/>): its position in declaration order for a field of the record itself.
    /// </param>
    /// <param name="encoding">How the field's value is encoded, which the caller expects.</param>
    /// <param name="bytes">The field's bytes, as many as its encoding is wide (<see cref="RecordShape.WidthOf"/>); empty when the answer is
    /// <see langword="false"/>.</param>
    /// <returns><see langword="false"/> when the array is not one of records, there is no element at the index or no field at the place, the field is not
    /// held as bytes encoded as <paramref name="encoding"/>, the element has a cell, the elements were forgotten, the field is not known, or a cell was made
    /// of it; or when the records the elements start as are not of the shape of the array's type.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetRecordField(int flatIndex, int place, RecordFieldEncoding encoding, out Span<byte> bytes)
    {
        if ((uint)flatIndex < (uint)_length && MadeCell(flatIndex) is null)
        {
            return _store.TryGetRecordField(flatIndex, place, encoding, out bytes);
        }

        bytes = default;
        return false;
    }

    /// <summary>
    /// Reads the element at a flat index of an array of <c>Variant</c>s, when it is held in place: the number, <c>Boolean</c> or <c>Date</c> that
    /// <see cref="TryWriteVariantAt"/> wrote. No cell is made of the element and no value is boxed.
    /// </summary>
    /// <param name="flatIndex">From 0 to <see cref="Length"/> - 1, in the order <see cref="ElementAt"/> reads the elements.</param>
    /// <param name="type">The type of the value, the <c>Variant</c>'s subtype.</param>
    /// <param name="bits">The value, as <see cref="TryWriteVariantAt"/> is given it.</param>
    /// <returns><see langword="false"/> when there is no element at the index, or it is not held in place: it has a cell (<see cref="CellAt"/>), it was never
    /// assigned, or the array is not one of <c>Variant</c>s. A value held in place is known, whatever the array is
    /// (<see cref="VBTypedValue.IsIndeterminate"/>).</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryReadVariantAt(int flatIndex, [NotNullWhen(true)] out VBType? type, out long bits)
    {
        if (_store.Variants is { } variants && (uint)flatIndex < (uint)_length && _own?[flatIndex] is null)
        {
            ref readonly var element = ref variants[flatIndex];
            (type, bits) = (element.Type, element.Bits);
            return type is not null;
        }

        (type, bits) = (null, 0);
        return false;
    }

    /// <summary>
    /// Let-assigns a number, a <c>Boolean</c> or a <c>Date</c> to the element at a flat index of an array of <c>Variant</c>s, which then holds it in place: a
    /// <c>Let</c> to a <c>Variant</c> keeps the value's type (<strong>MS-VBAL §5.5.1.2.12</strong>).
    /// </summary>
    /// <remarks>
    /// No cell is made of the element and no value is boxed. An element that has a cell is not written here, since the cell may hold an object, or be the one
    /// a <c>ByRef</c> parameter is bound to (<strong>MS-VBAL §5.3.1.11</strong>): the caller writes that cell.
    /// </remarks>
    /// <param name="flatIndex">From 0 to <see cref="Length"/> - 1, in the order <see cref="ElementAt"/> reads the elements.</param>
    /// <param name="type">The type of the value: <c>Byte</c>, <c>Integer</c>, <c>Boolean</c>, <c>Long</c>, <c>LongLong</c>, <c>Single</c>, <c>Double</c>,
    /// <c>Currency</c> or <c>Date</c>, as its shared instance (<see cref="VBLongType.TypeInfo"/>).</param>
    /// <param name="bits">The value: an integer, a <c>Boolean</c> as its -1 or 0 and a <c>Currency</c> as its ten-thousandths; a <c>Single</c>, a
    /// <c>Double</c> or the serial of a <c>Date</c> as the bits of a <c>Double</c> (<see cref="BitConverter.DoubleToInt64Bits"/>). It is in the range of
    /// <paramref name="type"/>, which is not checked here.</param>
    /// <returns><see langword="false"/> when nothing is written: there is no element at the index, it has a cell, the array is not one of <c>Variant</c>s, or
    /// <paramref name="type"/> is another type.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryWriteVariantAt(int flatIndex, VBType type, long bits)
        => (uint)flatIndex < (uint)_length && MadeCell(flatIndex) is null && _store.TryWriteVariant(flatIndex, type, bits);

    /// <summary>
    /// Copies the bytes of every element of this array, held as bytes (<see cref="ElementEncoding"/>), into <paramref name="destination"/> in one copy, as
    /// <see cref="TryReadElementAt"/> reads one: no cell is made of an element and no value is boxed.
    /// </summary>
    /// <remarks>
    /// Each element is <see cref="RecordShape.WidthOf"/> of <see cref="ElementEncoding"/> bytes wide, little-endian, at its flat index times that width:
    /// the elements are in the order <see cref="ElementAt"/> reads them, the first subscript varying fastest, whatever the array's rank. Whether an element
    /// is known is not read, and an element never written copies as zeros. An array of no element copies nothing into an empty
    /// <paramref name="destination"/>.
    /// </remarks>
    /// <param name="destination">Where the bytes go: <see cref="Length"/> times the width of an element.</param>
    /// <returns><see langword="false"/>, with nothing copied, when the elements are not held as bytes (an array of <c>Variant</c>, <c>String</c>, objects or
    /// records), or <paramref name="destination"/> is not <see cref="Length"/> times the width of an element.</returns>
    public bool TryCopyElementBytesTo(Span<byte> destination)
    {
        if (!_store.IsBytes || destination.Length != _length * _store.Width)
        {
            return false;
        }

        if (_store.BlockOrNone is { } block)
        {
            block.Bytes.AsSpan(0, destination.Length).CopyTo(destination);
        }
        else
        {
            destination.Clear();
        }

        return true;
    }

    /// <summary>
    /// Let-assigns every element of this array, held as bytes (<see cref="ElementEncoding"/>), the bytes of <paramref name="source"/> in one copy, as
    /// <see cref="TryWriteElementAt"/> lets one: every element is known, and a cell made of one reads what was written.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <paramref name="source"/> holds the elements as <see cref="TryCopyElementBytesTo"/> copies them: each <see cref="RecordShape.WidthOf"/> of
    /// <see cref="ElementEncoding"/> bytes wide, little-endian, in the order <see cref="ElementAt"/> reads them, the first subscript varying fastest,
    /// whatever the array's rank. An array of no element is let an empty <paramref name="source"/>, which writes nothing.
    /// </para>
    /// <para>
    /// The bytes are stored as given: a <c>Boolean</c> element let <c>01 00</c> holds 1, where a let-coercion gives -1 or 0, so a caller that wants either
    /// normalizes the bytes first. The array is neither resized nor checked for a lock, as with <see cref="TryWriteElementAt"/>.
    /// </para>
    /// </remarks>
    /// <param name="source">The bytes: <see cref="Length"/> times the width of an element.</param>
    /// <returns><see langword="false"/>, with nothing written, when the elements are not held as bytes (an array of <c>Variant</c>, <c>String</c>, objects or
    /// records), or <paramref name="source"/> is not <see cref="Length"/> times the width of an element.</returns>
    public bool TryLetElementBytesFrom(ReadOnlySpan<byte> source)
    {
        if (!_store.IsBytes || source.Length != _length * _store.Width)
        {
            return false;
        }

        if (_length > 0 && !_store.IsLetGo)
        {
            _store.Block.LetBytes(source, _length);
        }

        return true;
    }

    /// <summary>
    /// Gives this array the elements of <paramref name="source"/> that a <c>ReDim Preserve</c> keeps (<strong>MS-VBAL §5.4.3.3</strong>): this array is the
    /// one the statement makes, of <paramref name="source"/>'s element type and rank, and of its bounds but the last dimension's upper bound.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The last subscript varies slowest (<strong>MS-VBAL §5.4.2.4.1</strong>), so each element still in the bounds is at the flat index it has in
    /// <paramref name="source"/>, and the kept elements are the first of either array. An element this array gains holds its type's default value.
    /// </para>
    /// <para>
    /// Elements held as bytes are copied, with what is known of them, and no cell is made, and so are the values an array of <c>Variant</c>s holds in place
    /// (<see cref="TryReadVariantAt"/>) and the bytes of the records with no cell (<see cref="TryGetRecordField"/>). Otherwise each cell made of a kept
    /// element becomes the cell of this array's element; when the elements of <paramref name="source"/> that have no cell are not known, each kept element
    /// that holds its type's default value is given its cell, so that what is not known of it is kept.
    /// </para>
    /// </remarks>
    /// <param name="source">The array the <c>ReDim Preserve</c> resizes.</param>
    /// <returns><see langword="false"/> when <paramref name="source"/> has another element type, another rank, or other bounds than the last upper one:
    /// nothing is kept.</returns>
    public bool TryPreserveFrom(VBArrayValue source)
    {
        if (!Equals(ItemType, source.ItemType) || Rank != source.Rank || Rank == 0
            || !Dimensions.Take(Rank - 1).SequenceEqual(source.Dimensions.Take(Rank - 1))
            || Dimensions[^1].LowerBound != source.Dimensions[^1].LowerBound)
        {
            return false;
        }

        var kept = Math.Min(_length, source._length);
        if (_store.IsBytes)
        {
            LetBytesFrom(source, kept);
            return true;
        }

        _store.VariantsFrom(source._store, kept);

        // a kept record with no cell is the bytes of the block (TryGetRecordField); one with a cell keeps it below.
        if (_store.Records is not null)
        {
            LetBytesFrom(source, kept);
        }

        if (!source.AnyMade && !source._store.Unmade.IsForgotten)
        {
            return true;
        }

        // every element without a cell holds the same default value, so what one of them is known to hold, each does.
        var unmadeForgotten = source._store.Unmade.IsForgotten;
        for (var index = 0; index < kept; index++)
        {
            if (source.MadeCell(index) is { } cell)
            {
                _store.Adopt(index, cell);
            }
            else if (unmadeForgotten && !source._store.IsVariantAt(index) && source.Cell(index) is { } forgotten)
            {
                _store.Adopt(index, forgotten);
            }
        }

        return true;
    }

    // an element given a cell that can be written holds what the other element holds in that cell, the one a ByRef parameter given it is bound to: an object
    // or a Variant as much as a number, since a Let counts the objects a cell holds before it writes the cell and after. An element never assigned has an
    // inert cell (CreateDefaultCell), which stands for the element type's default.
    private bool IsWrittenInItsCell(IBindingHandle to, IBindingHandle from)
    {
        if (to is not IKnowledgeBinding cell || !to.BindingCapabilities.HasFlag(BindingCapabilities.SetValue))
        {
            return false;
        }

        switch (from)
        {
            case IKnowledgeBinding { IsKnown: var isKnown } when from.BindingCapabilities.HasFlag(BindingCapabilities.GetValue):
                cell.Store(from.Value, isKnown);
                return true;
            case { BindingCapabilities: var capabilities } when !capabilities.HasFlag(BindingCapabilities.GetValue):
                cell.Store(ItemType.DefaultValue.RuntimeValue, isKnown: true);
                return true;
            default:
                return false;
        }
    }

    // an element that holds a record, let the record another element holds: written into the record it holds.
    private static bool IsRecordLetInPlace(IBindingHandle to, IBindingHandle from)
        => to.Value is VBRuntimeValue<VBRuntimeUserDefinedTypeValue> { StoredValue.UserDefinedType: { IsIndeterminate: false } held }
            && from.Value is VBRuntimeValue<VBRuntimeUserDefinedTypeValue> { StoredValue.UserDefinedType: { IsIndeterminate: false } record }
            && held.TryLetFrom(record);

    /// <summary>
    /// The declared <see cref="VBType"/> of the elements in this array.
    /// </summary>
    /// <remarks>
    /// A <c>with</c> that replaces it makes a view of the same elements, which stay as this array holds them: the type is one whose elements are held the
    /// same way, such as an <c>Enum</c> for a <c>Long</c> (<see cref="ElementEncoding"/>).
    /// </remarks>
    /// <exception cref="ArgumentException">A <c>with</c> gives a type whose elements are held another way. An array whose elements are not held as bytes can
    /// be given no other type.</exception>
    public VBType ItemType
    {
        get;
        init => field = _store is not { } store || store.Holds(value)
            ? value
            : throw new ArgumentException($"The elements of this array are not held as elements of type {value.Name} are.", nameof(value));
    }

    /// <summary>
    /// The bounds of each dimension (outermost first). Empty for an uninitialized array.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A <c>with</c> that replaces the bounds makes a view of the same elements with other bounds, as a program that writes the bounds of a
    /// <c>SAFEARRAY</c> descriptor does. <see cref="Length"/> and every member that takes a subscript or a flat index follow the new bounds. The view's
    /// elements are the first <see cref="Length"/> of the array's, in the order <see cref="ElementAt"/> reads them, and no element is moved, copied or lost.
    /// </para>
    /// <para>
    /// A view can have fewer elements than the array was made with, or none, and a view of that one can have them back. It cannot have more: there is no
    /// element for the others. <c>ReDim Preserve</c> (<strong>MS-VBAL §5.4.3.3</strong>) makes another array instead (<see cref="TryPreserveFrom"/>).
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A <c>with</c> gives the bounds of more elements than the array was made with.</exception>
    public ImmutableArray<VBArrayDimension> Dimensions
    {
        get => _dimensions;
        init
        {
            var count = CountOf(value);
            if (count > _store.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(value), $"These are the bounds of {count} elements, and the array was made with {_store.Length}.");
            }

            (_dimensions, _length) = (value, (int)count);
        }
    }

    /// <summary>
    /// The number of dimensions of this array. <c>0</c> for an uninitialized array.
    /// </summary>
    public int Rank => Dimensions.Length;

    /// <summary>
    /// <c>true</c> if this array has at least one dimension.
    /// </summary>
    public bool IsInitialized => Dimensions.Length > 0;

    /// <summary>
    /// The bounds of this array as VBA declares them: each dimension's lower and upper bound, outermost first, in parentheses, as in
    /// <c>(1 To 3, 0 To 2)</c>; <c>()</c> for an uninitialized array.
    /// </summary>
    /// <remarks>
    /// The text of a <c>Dim</c> or <c>ReDim</c> that makes an array of these bounds, without its name and element type. The bounds are written in the
    /// invariant culture.
    /// </remarks>
    public string Bounds
        => $"({string.Join(", ", Dimensions.Select(dimension => string.Create(CultureInfo.InvariantCulture,
            $"{dimension.LowerBound} To {dimension.UpperBound}")))})";

    /// <summary>
    /// Every subscript of this array's elements, row by row: the last dimension varies fastest.
    /// </summary>
    /// <returns>
    /// One array of subscripts per element, one subscript per dimension, outermost first: <c>(1, 0)</c>, <c>(1, 1)</c>, <c>(2, 0)</c>, <c>(2, 1)</c> for
    /// an array of bounds <c>(1 To 2, 0 To 1)</c>. None for an uninitialized array, nor for an array with a dimension that has no element. Each array
    /// returned is a new one, which the caller may keep.
    /// </returns>
    /// <remarks>
    /// The subscripts are the ones <see cref="this[int[]]"/> reads an element with. Their order is the order a table is read in, and not the order of
    /// the elements in storage, where the first subscript varies fastest (<see cref="IndexOf"/>).
    /// </remarks>
    public IEnumerable<int[]> Subscripts()
    {
        var dimensions = Dimensions;
        if (dimensions.IsDefaultOrEmpty || dimensions.Any(dimension => dimension.Length == 0))
        {
            yield break;
        }

        var subscripts = dimensions.Select(dimension => dimension.LowerBound).ToArray();
        while (true)
        {
            yield return [.. subscripts];
            var at = subscripts.Length - 1;
            while (at >= 0 && subscripts[at] == dimensions[at].UpperBound)
            {
                subscripts[at] = dimensions[at].LowerBound;
                at--;
            }

            if (at < 0)
            {
                yield break;
            }

            subscripts[at]++;
        }
    }

    /// <summary>
    /// The total number of elements across every dimension, as <see cref="Dimensions"/> says.
    /// </summary>
    public int Length => _length;

    /// <summary>
    /// The most elements an array holds in RD-VBA when its elements are not of a fixed-width intrinsic type or an <c>Enum</c>: 16,777,216 (2<sup>24</sup>),
    /// in every dimension together. It is also the most a fixed-size array that is a field of a user-defined type holds, whatever its element type.
    /// </summary>
    /// <remarks>
    /// An element of such an array can be a cell of its own (<see cref="IBindingHandle"/>), an object of the runtime that takes many times the bytes of its
    /// data type. The elements of an array of a fixed-width intrinsic type are bytes of one block, and it holds more of them:
    /// <see cref="MaximumLengthOf(VBType)"/> is the limit for an element type, and the one to compare a number of elements with.
    /// </remarks>
    public const long MaximumLength = 1 << 24;

    /// <summary>
    /// The most elements an array of <paramref name="itemType"/> holds in RD-VBA, in every dimension together.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The elements of a fixed-width intrinsic type (<see cref="ElementEncoding"/>), or of an <c>Enum</c>, are bytes of one block, which is as large as the
    /// largest array of bytes of .NET, <see cref="Array.MaxLength"/>: 2,147,483,591 bytes. An array holds as many elements as their width lets it: 2,147,483,591
    /// of <c>Byte</c>; 1,073,741,795 of <c>Integer</c> or <c>Boolean</c>; 536,870,897 of <c>Long</c>, <c>Single</c> or an <c>Enum</c>; 268,435,448 of
    /// <c>LongLong</c>, <c>Double</c>, <c>Currency</c>, <c>Date</c> or a 64-bit <c>LongPtr</c>.
    /// </para>
    /// <para>
    /// An array of any other type holds <see cref="MaximumLength"/> elements; one of a user-defined type, fewer when the records of that many would have more
    /// bytes, reference fields or fields than the largest .NET array has elements.
    /// </para>
    /// <para>
    /// The flat index of an element, and the offset of its bytes in the block, are therefore always an <see cref="int"/>. A <c>ReDim</c> of more elements is
    /// run-time error 7, <em>Out of memory</em> (<strong>RD-VBAL §5.4.3.3</strong>), as is one of fewer for which there is no memory
    /// (<see cref="TryReserveElements"/>).
    /// </para>
    /// </remarks>
    /// <param name="itemType">The element type.</param>
    /// <returns>The number of elements; <see cref="Array.MaxLength"/> for a type that is not resolved (<see cref="VBUnresolvedType"/>), of which nothing says
    /// that it holds fewer.</returns>
    public static long MaximumLengthOf(VBType itemType) => itemType switch
    {
        VBUnresolvedType => Array.MaxLength,
        VBUserDefinedType record when RecordShape.Of(record) is var shape
            => Math.Min(MaximumLength, Array.MaxLength / Math.Max(1, Math.Max(shape.ByteSize, Math.Max(shape.SlotCount, shape.PlaceCount)))),
        _ when RecordShape.WidthOf(RecordShape.EncodingOf(itemType)) is > 0 and var width => Array.MaxLength / width,
        _ => MaximumLength,
    };

    /// <summary>
    /// The most elements the fixed-size array that <paramref name="declared"/> declares can be declared with: a variable, or a field of a user-defined type.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It is what its declaration alone says, before the user-defined types of the program are known: <see cref="MaximumLengthOf(VBType)"/> for a variable
    /// whose elements are of a fixed-width intrinsic type or an <c>Enum</c>, and <see cref="MaximumLength"/> for one of any other type, records included,
    /// however large each is. For an element type that is not resolved (<see cref="VBUnresolvedType"/>), it is <see cref="Array.MaxLength"/>.
    /// </para>
    /// <para>
    /// The array of a field is part of the record (<see cref="VBUserDefinedTypeLayout"/>), whose size and the offsets in it are an <see cref="int"/>: it holds
    /// <see cref="MaximumLength"/> elements, whatever their type.
    /// </para>
    /// </remarks>
    /// <param name="declared">The symbol of the variable or the field.</param>
    /// <returns>The number of elements.</returns>
    public static long MaximumLengthOf(Symbol declared) => declared switch
    {
        VBUserDefinedTypeFieldSymbol => MaximumLength,
        ITypedSymbol { ResolvedType: VBArrayType { ItemType: not VBUserDefinedType and var itemType } } => MaximumLengthOf(itemType),
        _ => MaximumLength,
    };

    /// <summary>
    /// The number of elements an array of the given bounds has, which may be more than an <see cref="int"/> holds: <c>(0, 2147483647)</c> is
    /// 2,147,483,648 of them.
    /// </summary>
    /// <param name="bounds">The lower and upper bound of each dimension.</param>
    /// <returns>
    /// The product of the lengths of the dimensions, or 2,147,483,648 (<see cref="int.MaxValue"/> + 1), more than any array holds, for any product greater
    /// than that (which three dimensions of 2<sup>31</sup> elements would overflow); <c>0</c> when a dimension has an upper bound below its lower bound.
    /// </returns>
    public static long LengthOf(IEnumerable<(int LBound, int UBound)> bounds)
    {
        var total = 1L;
        foreach (var (lower, upper) in bounds)
        {
            total = TimesLength(total, lower, upper);
        }

        return total;
    }

    // a count of elements times the length of one more dimension, the length and the product each stopping at 2^31, so that no multiplication overflows a long.
    // A dimension of no elements makes the count 0, and it stays 0.
    private static long TimesLength(long count, int lower, int upper)
        => Math.Min(count * Math.Clamp((long)upper - lower + 1, 0L, int.MaxValue + 1L), int.MaxValue + 1L);

    // the bytes from which an array's block is one whose memory may not be there.
    private const long LargeBlock = 1 << 24;

    /// <summary>
    /// Whether the elements of this array are, or will be, a block of 16 MB or more, whose memory a runtime reserves when it makes the array
    /// (<see cref="TryReserveElements"/>).
    /// </summary>
    public bool IsLarge => _store.BytesOfAnElement * _length >= LargeBlock;

    /// <summary>
    /// Reserves the memory of the elements of an array that is large (<see cref="IsLarge"/>), which is otherwise asked for when the first element is written.
    /// </summary>
    /// <remarks>
    /// A runtime calls it when a program makes the array, so that memory that is not there is run-time error 7, <em>Out of memory</em>, at the statement that
    /// makes the array (<strong>RD-VBAL §5.4.3.3</strong>). It makes nothing of an array that is not large, nor of one whose elements are held in cells or were
    /// let go of (<see cref="ForgetElements"/>), and each element holds what it held. An analysis of the code, which runs none of it, calls
    /// <see cref="ForgetElements"/> instead.
    /// </remarks>
    /// <returns><see langword="false"/> when the array is large and the memory is not there, or it has more elements than one of its element type holds
    /// (<see cref="MaximumLengthOf(VBType)"/>): the array is not one a program can use.</returns>
    public bool TryReserveElements() => !IsLarge || _store.IsLetGo || (_length <= MaximumLengthOf(ItemType) && _store.TryMakeBlock());

    /// <summary>
    /// Copies this array as <see cref="DataCopy"/> does, when the memory of the copy is there.
    /// </summary>
    /// <param name="copy">The copy.</param>
    /// <returns><see langword="false"/> when there is no memory for it.</returns>
    public bool TryDataCopy([NotNullWhen(true)] out VBArrayValue? copy)
    {
        try
        {
            copy = DataCopy();
            return true;
        }
        catch (OutOfMemoryException)
        {
            copy = null;
            return false;
        }
    }

    /// <inheritdoc/>
    public override int Size => _length == 0 ? 0 : (int)Math.Min(int.MaxValue, (long)ItemType.DefaultValue.Size * _length);

    /// <summary>
    /// Gets the element at the given subscripts, or <c>null</c> when any subscript is out of bounds
    /// (semantics raise <c>SubscriptOutOfRange</c> in that case) or the subscript count does not match
    /// the array rank.
    /// </summary>
    /// <param name="subscripts">One subscript per dimension, outermost first.</param>
    public VBTypedValue? this[params int[] subscripts]
    {
        get
        {
            var index = LinearIndex(subscripts);
            return index < 0 ? null : ReadElement(Cell(index));
        }
    }

    // an element of an array that is not known is not known either, whatever its own cell says: the cells are shared by every view of the array,
    // so what the array is read as decides.
    private VBTypedValue ReadElement(IBindingHandle cell)
    {
        var element = ItemType.CreateValue(cell.ForReading());
        return IsIndeterminate ? element.AsIndeterminate() : element;
    }

    /// <summary>
    /// Makes the elements that an assignment to an element that could be any of them may have replaced not known.
    /// </summary>
    /// <param name="assigned">
    /// The value the assignment stores, when it is known: an element that already holds it is the same after the assignment whichever element
    /// was assigned, so it stays known. <see langword="null"/> when the value is not known, which leaves no element that is.
    /// </param>
    /// <remarks>
    /// <para>
    /// An assignment to <c>A(i)</c> with an unknown <c>i</c> replaces exactly one element, and which one is not known: afterwards each element holds
    /// either what it held or the value assigned. That is a value the array does not know, unless the two are the same.
    /// </para>
    /// <para>
    /// A large array (<see cref="IsLarge"/>) of a fixed-width intrinsic type lets go of its elements instead, whatever <paramref name="assigned"/> is, and
    /// holds none from then on: no element is known, and what is written to one is not kept. It takes no memory and no time, however many elements there
    /// are. An analysis of the code calls it as it makes such an array.
    /// </para>
    /// </remarks>
    public void ForgetElements(IRuntimeValue? assigned = null)
    {
        if (_store.IsBytes)
        {
            if (_store.IsLetGo || IsLarge)
            {
                _store.LetGo();
                return;
            }

            var block = _store.Block;
            for (var index = 0; index < _length; index++)
            {
                if (block.IsKnown(index) && !(assigned is not null && Equals(HeldAt(block, index).BoxedValue, assigned.BoxedValue)))
                {
                    block.Know(index, isKnown: false);
                }
            }

            return;
        }

        // a Variant's value held in place is known: an element that is forgotten is held in its cell.
        for (var index = 0; _store.AnyVariant && index < _length; index++)
        {
            if (_store.IsVariantAt(index))
            {
                _ = _store.Made(index);
            }
        }

        // an element whose cell is not made holds the default, as a cell made now would: it is forgotten as that cell would be, once it is made.
        _store.Unmade = _store.Unmade.Forget(assigned);
        if (!AnyMade)
        {
            return;
        }

        for (var index = 0; index < _length; index++)
        {
            if (MadeCell(index) is IKnowledgeBinding known && IsForgotten(known, assigned))
            {
                known.Forget();
            }
        }
    }

    // what the element held as bytes at an index holds.
    private IRuntimeValue HeldAt(ValueBlock block, int index) => BlockBytesCell.Decode(block.Bytes.AsSpan(index * _store.Width), _store.Encoding);

    private static bool IsForgotten(IBindingHandle cell, IRuntimeValue? assigned)
        => cell is IKnowledgeBinding { IsKnown: true } known && !(assigned is not null && Equals(known.Value.BoxedValue, assigned.BoxedValue));

    /// <summary>
    /// Gets the element at the given flat (column-major) index, or <c>null</c> when out of bounds.
    /// </summary>
    /// <remarks>
    /// <strong>MS-VBAL §5.4.2.4.1</strong> Array Enumeration Order: the first element has every index
    /// at its dimension's lower bound; the next increments the leftmost (outermost) dimension, carrying
    /// into the next dimension to its right on overflow — exactly this store's own column-major layout,
    /// so a <c>For Each</c> over an array can walk <see cref="Length"/> flat indices directly, without
    /// re-deriving per-dimension subscripts.
    /// </remarks>
    public VBTypedValue? ElementAt(int flatIndex)
        => flatIndex < 0 || flatIndex >= _length ? null : ReadElement(Cell(flatIndex));

    /// <summary>
    /// Gets the binding of the element at the given subscripts, or <c>null</c> when any subscript is out of
    /// bounds or the subscript count does not match the array rank.
    /// </summary>
    /// <remarks>
    /// Unlike the indexer, this never constructs a typed value, so it also reads an element whose type has no
    /// value that can be built from a binding alone (a class, user-defined type or Object element). A cell that was
    /// never assigned holds an inert binding. An element held as bytes (<see cref="ElementEncoding"/>) is given a new cell each time, which reads
    /// and writes the element's bytes.
    /// </remarks>
    /// <param name="subscripts">One subscript for each dimension of the array, in declaration order.</param>
    public IBindingHandle? GetElementHandle(params int[] subscripts)
    {
        var index = LinearIndex(subscripts);
        return index < 0 ? null : Cell(index);
    }

    /// <summary>
    /// Gets the binding of the element at a flat index, in the order <see cref="ElementAt"/> reads them, or <c>null</c> when there is no element
    /// there.
    /// </summary>
    /// <remarks>
    /// For whoever walks every cell of the array without subscripts: what the objects its elements hold are held by, each by its own cell. An element
    /// held as bytes (<see cref="ElementEncoding"/>) is given a new cell each time, which reads and writes the element's bytes: two such cells are one
    /// variable in two objects, and <see cref="IsCellOfAnElement"/> tells one.
    /// </remarks>
    /// <param name="flatIndex">From 0 to <see cref="Length"/> - 1.</param>
    public IBindingHandle? CellAt(int flatIndex) => flatIndex < 0 || flatIndex >= _length ? null : Cell(flatIndex);

    /// <summary>
    /// The elements of this array that have a cell, each with its flat index and its cell. Walking them makes no cell.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An element is given its cell the first time it is read, written or given to a caller (the indexer, <see cref="ElementAt"/>, <see cref="CellAt"/>,
    /// <see cref="GetElementHandle"/>, <see cref="TryLetElementAt"/>, <see cref="TrySetElementAt"/>), and keeps it. An element without a cell holds the
    /// default value of <see cref="ItemType"/>, or a number, a <c>Boolean</c> or a <c>Date</c> in an array of <c>Variant</c>s
    /// (<see cref="TryReadVariantAt"/>). In an array of records it holds the record that the array's block holds at the element's offsets, whose fields of
    /// fixed-width types may have been written in place (<see cref="TryGetRecordField"/>). It holds no object, and nothing is bound to it: a caller that
    /// looks for the objects the elements hold, or for what is bound to them, walks these instead and makes no cell for the others.
    /// </para>
    /// <para>
    /// An element held as bytes (<see cref="ElementEncoding"/>) keeps no cell, so none is yielded for it: it holds what its bytes hold
    /// (<see cref="TryReadElementAt"/>), and no object.
    /// </para>
    /// <para>
    /// The elements come in increasing flat index, the column-major order <see cref="ElementAt"/> reads them in (<strong>MS-VBAL §5.4.2.4.1</strong>).
    /// A view of the array made with <c>with</c> yields the cells it was given in place of the shared ones (<see cref="TrySetElementAt"/>), and the shared
    /// cells at every other index.
    /// </para>
    /// <para>
    /// The walk is deferred: it reads each element when it reaches it. A cell made or replaced at an index the walk has not reached yet is the one it
    /// yields. One made or replaced at an index it has passed is not yielded. When no cell is made as the walk starts (its first step), it yields none,
    /// whatever cells are made while it runs.
    /// </para>
    /// </remarks>
    public IEnumerable<(int FlatIndex, IBindingHandle Cell)> MadeCells
    {
        get
        {
            if (!AnyMade)
            {
                yield break;
            }

            for (var index = 0; index < _length; index++)
            {
                if (MadeCell(index) is { } cell)
                {
                    yield return (index, cell);
                }
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="handle"/> is the cell of an element of this array: one <see cref="CellAt"/> or <see cref="GetElementHandle"/> gave, or one
    /// read where an element is in memory. It makes no cell.
    /// </summary>
    /// <remarks>
    /// An element held as bytes (<see cref="ElementEncoding"/>) keeps no cell, and each cell made of it is a <see cref="BlockBytesCell"/> of the block the
    /// array's elements are in: one is told by its block. Any other element's cell is one of <see cref="MadeCells"/>. The cell of a field of a record
    /// element is not the cell of an element. A runtime asks it to tell whether an element passed by reference locks this array (<strong>MS-VBAL
    /// §5.4.3.3</strong>, <strong>§5.4.3.4</strong>).
    /// </remarks>
    /// <param name="handle">The cell asked about.</param>
    /// <returns><see langword="true"/> when <paramref name="handle"/> reads and writes an element of this array.</returns>
    public bool IsCellOfAnElement(IBindingHandle handle)
    {
        if (_store.IsBytes)
        {
            return handle is BlockBytesCell cell && ReferenceEquals(cell.Block, _store.BlockOrNone);
        }

        foreach (var (_, cell) in MadeCells)
        {
            if (ReferenceEquals(cell, handle))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether this array and <paramref name="other"/> hold the same elements: one is the other, or a view of it made with <c>with</c>. A copy
    /// (<see cref="DataCopy"/>) holds elements of its own. It makes no cell.
    /// </summary>
    /// <remarks>
    /// A view that was given a cell in place of a shared one (<see cref="TrySetElementAt"/>) holds the array's elements too. A runtime asks it to tell
    /// whether a statement that resizes or frees an array (<strong>MS-VBAL §5.4.3.3</strong>, <strong>§5.4.3.4</strong>) acts on the array a running
    /// <c>For Each</c> or an open <c>With</c> block holds.
    /// </remarks>
    /// <param name="other">The array asked about.</param>
    /// <returns><see langword="true"/> when the two are views of one array's elements.</returns>
    public bool SharesElementsWith(VBArrayValue other) => ReferenceEquals(_store, other._store);

    /// <summary>
    /// Rebinds the element at a flat index, in the order <see cref="ElementAt"/> reads them, to <paramref name="value"/>: what writes an element at its
    /// address in memory, which is where it is in that order.
    /// </summary>
    /// <remarks>
    /// An element held as bytes (<see cref="ElementEncoding"/>) is not rebound: it is written what <paramref name="value"/> holds, where it is, and its cell
    /// reads it.
    /// </remarks>
    /// <param name="flatIndex">From 0 to <see cref="Length"/> - 1.</param>
    /// <param name="value">The element's new binding.</param>
    /// <returns><c>false</c> when there is no element at the index.</returns>
    public bool TrySetElementAt(int flatIndex, IBindingHandle value)
    {
        if (flatIndex < 0 || flatIndex >= _length)
        {
            return false;
        }

        SetOrWrite(flatIndex, value);
        return true;
    }

    /// <summary>
    /// Rebinds the element at the given subscripts to <paramref name="value"/>, in place: array element storage is mutable.
    /// </summary>
    /// <remarks>
    /// An element held as bytes (<see cref="ElementEncoding"/>) is written what <paramref name="value"/> holds, as <see cref="TrySetElementAt"/> writes it.
    /// </remarks>
    /// <param name="value">The element's new binding.</param>
    /// <param name="subscripts">One subscript per dimension of the array.</param>
    /// <returns><c>false</c> when the subscripts are out of bounds or their count does not match the array's rank.</returns>
    public bool TrySetElement(IBindingHandle value, params int[] subscripts)
    {
        var index = LinearIndex(subscripts);
        if (index < 0)
        {
            return false;
        }

        SetOrWrite(index, value);
        return true;
    }

    private void SetOrWrite(int index, IBindingHandle value)
    {
        if (_store.IsBytes)
        {
            WriteBytes(index, value);
        }
        else
        {
            SetCell(index, value);
        }
    }

    /// <summary>
    /// Reserves storage sized for this array's own slot through <paramref name="storage"/>, and returns
    /// a copy of this value bound to the resulting address. This is the array <em>variable's</em>
    /// identity, distinct from its element cells (which remain the same managed storage): a real
    /// address is what lets <c>ReDim</c>, <c>Erase</c>, and array-identity comparisons have something
    /// to point at, matching how a <c>SAFEARRAY</c> variable's own slot is a pointer, never the array's
    /// contents.
    /// </summary>
    /// <returns><c>false</c> if the underlying memory space is exhausted.</returns>
    public bool TryAllocateIn(ISessionStorage storage, [NotNullWhen(true)] out VBArrayValue? allocated)
    {
        if (!storage.TryAllocate(Size, InvalidBindingHandle.Default, out var address))
        {
            allocated = null;
            return false;
        }

        allocated = (VBArrayValue)WithRuntimeValue(new VBRuntimeReference(address));
        storage.TryRebind(address, allocated.Handle);
        return true;
    }

    /// <summary>
    /// The flat index of the element at the given subscripts, in the order <see cref="ElementAt"/> and <see cref="CellAt"/> read them; <c>-1</c> when any
    /// subscript is out of bounds or the subscript count does not match the array rank (<strong>MS-VBAL §5.6.13</strong>'s error 9, for the caller to
    /// raise).
    /// </summary>
    /// <remarks>
    /// For a caller that already has the subscripts as integers and reads or writes the element's cell itself, without the array of subscripts the
    /// <c>params</c> members are given.
    /// </remarks>
    /// <param name="subscripts">One subscript per dimension, outermost first.</param>
    public int IndexOf(ReadOnlySpan<int> subscripts) => LinearIndex(subscripts);

    private int LinearIndex(ReadOnlySpan<int> subscripts)
    {
        if (_length == 0 || subscripts.Length != Dimensions.Length)
        {
            return -1;
        }

        var index = 0;
        var stride = 1;
        for (var k = 0; k < Dimensions.Length; k++)
        {
            var dimension = Dimensions[k];
            var subscript = subscripts[k];
            if (subscript < dimension.LowerBound || subscript > dimension.UpperBound)
            {
                return -1;
            }

            index += (subscript - dimension.LowerBound) * stride;
            stride *= dimension.Length;
        }

        return index;
    }

    // the number of elements of the given dimensions: 0 for none, or where a dimension has none. A caller compares the bounds a program gives with the limit
    // of the element type first (MaximumLengthOf); more elements than any array has is not an array, rather than one of another length.
    private static int LengthOf(ImmutableArray<VBArrayDimension> dimensions) => CountOf(dimensions) is var total && total <= Array.MaxLength
        ? (int)total
        : throw new InsufficientMemoryException($"An array of more than {Array.MaxLength} elements cannot be made.");

    // the number of elements of the given dimensions, however many: no more than 2^31 is counted (TimesLength).
    private static long CountOf(ImmutableArray<VBArrayDimension> dimensions)
    {
        if (dimensions.Length == 0)
        {
            return 0;
        }

        var total = 1L;
        foreach (var dimension in dimensions)
        {
            total = TimesLength(total, dimension.LowerBound, dimension.UpperBound);
        }

        return total;
    }

    // the cells of an array and of the views a `with` makes of it, each made the first time it is needed, as the array's constructor was told to make
    // it: by elementCell where it was given one, holding the element type's default value. The elements of a fixed-width intrinsic type are bytes of one
    // block instead, made on the first write, and a cell of one of them is the cell of its bytes. The elements that are records are records of one block
    // too, laid end to end, each a view of the block in a cell of its own.
    private sealed class ElementStore(int length, VBType itemType, Func<VBTypedValue>? elementDefault, Func<IBindingHandle>? elementCell)
    {
        private IBindingHandle?[]? _made;
        private ValueBlock? _block;

        // how many elements there are: as many as the array was made with, whatever the bounds of a view say.
        public int Length => length;

        // whether elements of a type are held as these are, so that a view can be one of that type.
        public bool Holds(VBType type) => Equals(type, itemType) || (IsBytes && RecordShape.EncodingOf(type) == Encoding);

        // what makes an element beyond its type's default: the shape of an element that is a record and the record each starts as, or else elementCell,
        // which an array of records is never given. One field for either, so that an array of another type pays nothing for records.
        private object? _making = itemType is VBUserDefinedType record ? new RecordStart(RecordShape.Of(record)) : elementCell;

        // how an element is held as bytes; None for an element held in a cell, as an element that something other than its type's default starts as is.
        public RecordFieldEncoding Encoding { get; } = elementDefault is null ? RecordShape.EncodingOf(itemType) : RecordFieldEncoding.None;

        public int Width => RecordShape.WidthOf(Encoding);

        public bool IsBytes => Encoding != RecordFieldEncoding.None;

        // the shape of an element that is a record; null for an element of another type.
        public RecordShape? Records => (_making as RecordStart)?.Shape;

        // the block of the elements held as bytes, or of the records, made on first need: an array none of whose elements is written holds zero bytes, each
        // known.
        public ValueBlock Block => _block ?? MakeBlock();

        private ValueBlock MakeBlock() => _block = Records is { } shape ? new ValueBlock(shape, length) : new ValueBlock(length, Width);

        public ValueBlock? BlockOrNone => _block;

        // makes the block, unless its memory is not there.
        public bool TryMakeBlock()
        {
            try
            {
                return Block is not null;
            }
            catch (OutOfMemoryException)
            {
                return false;
            }
        }

        // whether the elements held as bytes were let go of (VBArrayValue.ForgetElements of a large array): there is no block, none is made, and no element is
        // known. Asked only where there is no block.
        public bool IsLetGo => _block is null && IsBytes && Unmade.IsForgotten;

        public void LetGo() => (_block, Unmade) = (null, new UnmadeKnowledge(IsForgotten: true, UnlessHolding: null));

        // how many bytes an element takes in the block, the references of a record's other fields included: none of an element held in a cell.
        public long BytesOfAnElement => Records is { } shape ? shape.ByteSize + (long)shape.SlotCount * IntPtr.Size : Width;

        // how many places, and how many bytes, the first count elements take in the block: none of an element held in a cell.
        public int PlacesOf(int count) => Records is { } shape ? count * shape.PlaceCount : IsBytes ? count : 0;

        public int BytesOf(int count) => Records is { } shape ? count * shape.ByteSize : count * Width;

        // the bytes of a plain field of the record at index, which has no cell (VBArrayValue.TryGetRecordField): the record each element starts as is of the
        // block's shape (RecordAt), the elements with no cell are known, and the field is known and nothing was made of it.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryGetRecordField(int index, int place, RecordFieldEncoding encoding, out Span<byte> bytes)
        {
            if (_making is RecordStart start && !Unmade.IsForgotten && start.IsInBlock(elementDefault)
                && start.Shape.IsBytesAt(place, encoding, out var offset) && Block is var block && block.IsPlain(index * start.Shape.PlaceCount + place))
            {
                bytes = block.Bytes.AsSpan(index * start.Shape.ByteSize + offset, RecordShape.WidthOf(encoding));
                return true;
            }

            bytes = default;
            return false;
        }

        // where the record at index, which has no cell, is: the block at its offsets, which its cell would be a view of (RecordAt), when the elements with no
        // cell are known, start as records of the block's shape, and are records of bytes alone. A record with reference fields fills them when its cell is
        // made (VBUserDefinedTypeValue.ElementOf), so they are not in the block before.
        public bool TryLocateUnmade(int index, out RecordLocation at)
        {
            if (_making is RecordStart { Shape: { SlotCount: 0 } shape } start && !Unmade.IsForgotten && start.IsInBlock(elementDefault))
            {
                at = new RecordLocation(Block, index * shape.ByteSize, 0, index * shape.PlaceCount);
                return true;
            }

            at = default;
            return false;
        }

        // the Variants held in place, by flat index, made on the first write of one: an element with no type is held in its cell, or holds the default where
        // it has none. An element never has both a cell and a value here.
        public VariantElement[]? Variants { get; private set; }

        public bool AnyVariant => Variants is not null;

        // the last type written that a Variant's element is held in place as, where Variants is made: an array's elements are mostly of one type.
        private VBType? _writtenType;

        public bool IsVariantAt(int index) => Variants?[index].Type is not null;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryWriteVariant(int index, VBType type, long bits)
        {
            if (!ReferenceEquals(type, _writtenType) && !TryHoldInPlace(type))
            {
                return false;
            }

            ref var element = ref Variants![index];
            if (!ReferenceEquals(element.Type, type))
            {
                element.Type = type;
            }

            element.Bits = bits;
            return true;
        }

        // the types whose values a Variant's element is held in place as, the most common first.
        private static readonly VBType[] HeldInPlace =
        [
            VBDoubleType.TypeInfo, VBLongType.TypeInfo, VBIntegerType.TypeInfo, VBDateType.TypeInfo, VBCurrencyType.TypeInfo, VBBooleanType.TypeInfo,
            VBSingleType.TypeInfo, VBByteType.TypeInfo, VBLongLongType.TypeInfo,
        ];

        // whether a Variant's element that holds a value of a type is held in place: the next one of that type is, with no look at it.
        private bool TryHoldInPlace(VBType type)
        {
            if (itemType is not VBVariantType)
            {
                return false;
            }

            foreach (var held in HeldInPlace)
            {
                if (ReferenceEquals(held, type))
                {
                    Variants ??= new VariantElement[length];
                    _writtenType = type;
                    return true;
                }
            }

            return false;
        }

        public void ClearVariants() => (Variants, _writtenType) = (null, null);

        // the first elements held in place as those of another store are: only of a store none of whose elements was used.
        public void VariantsFrom(ElementStore source, int count)
        {
            if (source.Variants is { } variants)
            {
                Variants = new VariantElement[length];
                Array.Copy(variants, Variants, count);
            }
        }

        // an element with no cell in either store let what the other holds: a value held in place, or the default.
        public void VariantFrom(ElementStore source, int index)
        {
            if (source.IsVariantAt(index))
            {
                (Variants ??= new VariantElement[length])[index] = source.Variants![index];
            }
            else if (Variants is not null)
            {
                Variants[index] = default;
            }
        }

        // the cell of an element held in place, which holds its value from now on.
        private IBindingHandle CellOfVariant(ref VariantElement element)
        {
            var type = element.Type!;
            var encoding = RecordShape.EncodingOf(type);
            Span<byte> bytes = stackalloc byte[sizeof(long)];
            BlockBytesCell.Write(bytes, encoding, element.Bits, BitConverter.Int64BitsToDouble(element.Bits));
            element = default;
            var value = new VBRuntimeVariantValue(type.VarType(), type.CreateValue(new ValueBindingHandle(BlockBytesCell.Decode(bytes, encoding))));
            if ((_making as Func<IBindingHandle>)?.Invoke() is not IKnowledgeBinding cell)
            {
                return new ValueBindingHandle(value);
            }

            cell.Store(value, isKnown: true);
            return cell;
        }

        // what is known of the elements not made yet, which a cell made from now on is told.
        public UnmadeKnowledge Unmade { get; set; } = UnmadeKnowledge.Known;

        public bool AnyMade => _made is not null;

        public IBindingHandle? MadeOrNone(int index) => _made?[index];

        public IBindingHandle Made(int index)
        {
            // an element held as bytes keeps no cell: each one made reads and writes the element where the block holds it.
            if (IsBytes)
            {
                return IsLetGo
                    ? BindingKnowledge.NewCell(itemType.DefaultValue.RuntimeValue, isKnown: false)
                    : new BlockBytesCell(Block, index * Width, index, Encoding);
            }

            var made = _made ??= new IBindingHandle?[length];
            if (made[index] is not { } cell)
            {
                if (IsVariantAt(index))
                {
                    return made[index] = CellOfVariant(ref Variants![index]);
                }

                cell = made[index] = Records is { } shape
                    ? RecordCell(RecordAt(index, shape), isKnown: true)
                    : (_making as Func<IBindingHandle>)?.Invoke() ?? CreateDefaultCell(itemType);
                if (Unmade.IsForgotten && IsForgotten(cell, Unmade.UnlessHolding) && cell is IKnowledgeBinding known)
                {
                    known.Forget();
                }
            }

            return cell;
        }

        // the record at an index, a view of the block, its fields as those of the record each element starts as. A record of another shape than the
        // element type's, which a start of a type equal by its declarations would be, is a record of its own.
        private VBUserDefinedTypeValue RecordAt(int index, RecordShape shape)
        {
            var start = ((RecordStart)_making!).StartOf(elementDefault);
            return start is null || ReferenceEquals(start.Shape, shape)
                ? VBUserDefinedTypeValue.ElementOf(Block, shape, index, start)
                : (VBUserDefinedTypeValue)elementDefault!.Invoke();
        }

        // an element that is a record is boxed as a variable stores one: its fields are written where they are, which an element built again at each read
        // would lose.
        private static ValueBindingHandle RecordCell(VBUserDefinedTypeValue record, bool isKnown)
            => BindingKnowledge.NewCell(new VBRuntimeValue<VBRuntimeUserDefinedTypeValue>(new VBRuntimeUserDefinedTypeValue(record)), isKnown);

        // keeps a cell made elsewhere as the one at an index: the copy of an element of another array.
        public void Adopt(int index, IBindingHandle cell)
        {
            (_made ??= new IBindingHandle?[length])[index] = cell;
            if (Variants is not null)
            {
                Variants[index] = default;
            }
        }

        // keeps a copy of the cell of another array's element as the one at an index, as DataValues.CopyCell makes it: a record of the source's shape is
        // copied into this store's block.
        public void AdoptCopyOf(int index, IBindingHandle cell)
            => Adopt(index, Records is { } shape && cell is IKnowledgeBinding { IsKnown: var isKnown } and not ICopyableBinding
                && cell.BindingCapabilities.HasFlag(BindingCapabilities.GetValue)
                && cell.Value is VBRuntimeValue<VBRuntimeUserDefinedTypeValue> { StoredValue.UserDefinedType: { } record }
                && ReferenceEquals(record.Shape, shape)
                    ? RecordCell(VBUserDefinedTypeValue.ElementCopyOf(Block, index, record), isKnown)
                    : DataValues.CopyCell(cell));

        // the elements held as bytes become a copy of another block's, which no cell is made of yet.
        public void BlockFrom(ValueBlock? block) => _block = block?.Copy();

        // a store of the same length and element type, none of whose cells is made, which knows of its elements what this one knows of those not made.
        public ElementStore Fresh() => new(length, itemType, elementDefault, _making as Func<IBindingHandle>) { Unmade = Unmade, _making = _making };
    }

    // a Variant held in place: its type, and its value as TryWriteVariantAt is given it. No type where the element is held otherwise.
    private struct VariantElement
    {
        public VBType? Type;
        public long Bits;
    }

    // the shape of an array's records, and the record each of them starts as (elementDefault), made once, when the first element is: an array's copies
    // share it, and start their records as it does.
    private sealed class RecordStart(RecordShape shape)
    {
        private VBUserDefinedTypeValue? _start;
        private bool _isMade;

        public RecordShape Shape { get; } = shape;

        public VBUserDefinedTypeValue? StartOf(Func<VBTypedValue>? elementDefault)
        {
            if (!_isMade)
            {
                (_start, _isMade) = (elementDefault?.Invoke() as VBUserDefinedTypeValue, true);
            }

            return _start;
        }

        // whether an element is a view of the block, its fields there before its cell is made: unless it starts as a record of another shape (RecordAt).
        public bool IsInBlock(Func<VBTypedValue>? elementDefault) => StartOf(elementDefault) is not { } start || ReferenceEquals(start.Shape, Shape);
    }

    // what is known of the elements whose cells are not made, all of which hold the same default value: each is known, or each is forgotten as
    // ForgetElements forgets a cell, unless it holds UnlessHolding where that is given. Known without making a cell, which is what tells the default.
    private readonly record struct UnmadeKnowledge(bool IsForgotten, IRuntimeValue? UnlessHolding)
    {
        public static UnmadeKnowledge Known => default;

        // what is known of them after ForgetElements(assigned): an element that holds a value no assignment differs from stays known.
        public UnmadeKnowledge Forget(IRuntimeValue? assigned) => this switch
        {
            { IsForgotten: false } => new(true, assigned),
            { UnlessHolding: { } kept } when assigned is not null && Equals(kept.BoxedValue, assigned.BoxedValue) => this,
            _ => new(true, null),
        };
    }

    // A fresh binding per cell so an element write never aliases another cell. Complex element types (Variant, Object) whose default value has no
    // readable binding get an inert cell, which a write replaces.
    private static IBindingHandle CreateDefaultCell(VBType itemType)
    {
        var defaultValue = itemType.DefaultValue;
        return defaultValue.Handle.BindingCapabilities.HasFlag(BindingCapabilities.GetValue)
            ? new ValueBindingHandle(defaultValue.RuntimeValue)
            : InvalidBindingHandle.Default;
    }

    /// <summary>
    /// The bounds of a single array dimension.
    /// </summary>
    /// <param name="LowerBound">The lower subscript bound, returned by <c>LBound</c>.</param>
    /// <param name="UpperBound">The upper subscript bound, returned by <c>UBound</c>.</param>
    public record class VBArrayDimension(int LowerBound, int UpperBound)
    {
        /// <summary>
        /// The number of elements in this dimension. <c>0</c> when the bounds are inverted.
        /// </summary>
        public int Length => IsInitialized ? UpperBound - LowerBound + 1 : 0;

        /// <summary>
        /// <c>true</c> when <see cref="LowerBound"/> is less than or equal to <see cref="UpperBound"/>.
        /// </summary>
        public bool IsInitialized => LowerBound <= UpperBound;

        /// <summary>
        /// Deconstructs this dimension into its lower and upper bounds:
        /// <c>var (lower, upper) = arrayValue.Dimensions[0];</c>
        /// </summary>
        public void Deconstruct(out int lBound, out int uBound)
        {
            lBound = LowerBound;
            uBound = UpperBound;
        }
    }
}
