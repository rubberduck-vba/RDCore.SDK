using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RDCore.SDK.Model.Values.Intrinsic;

/// <summary>
/// The storage of one record of a <see cref="VBUserDefinedType"/>, or of the elements of an array of a fixed-width intrinsic type or of a user-defined type:
/// the bytes of its fields or elements of fixed-width intrinsic types, the reference slots of a record's other fields, and whether each field or element is
/// known.
/// </summary>
/// <remarks>
/// <para>
/// A record's block is laid out as its <see cref="RecordShape"/> says. A <see cref="VBUserDefinedTypeValue"/> is a view of a block, at the offsets of the
/// record it is: the record itself, or a record it nests.
/// </para>
/// <para>
/// An array's block holds its elements side by side in the order <see cref="VBArrayValue.ElementAt"/> reads them. An element of a fixed-width intrinsic type
/// is the width of its encoding (<see cref="VBArrayValue.ElementEncoding"/>), and its place is its flat index. An element that is a record is laid out as its
/// shape says, at its flat index times the shape's <see cref="RecordShape.ByteSize"/>, <see cref="RecordShape.SlotCount"/> and
/// <see cref="RecordShape.PlaceCount"/>, and is a view of the block there.
/// </para>
/// <para>
/// A field's or a record element's cell, the binding a <c>ByRef</c> parameter given it is bound to (<strong>MS-VBAL §5.3.1.11</strong>), and the view of a
/// nested record are made on first need and kept for the block's life, so that every parameter given one field or element shares one cell. An element of an
/// array of a fixed-width intrinsic type keeps no cell (<see cref="VBArrayValue"/>): each cell made of it reads and writes its bytes, and a write through one
/// counts as a write of the block (<see cref="Version"/>), which every other one reads again.
/// </para>
/// </remarks>
public sealed class ValueBlock
{
    // whether the blocks made in the current flow of execution hold their bytes on the pinned object heap (PinsNewBlocks).
    private static readonly AsyncLocal<bool> s_pinsNewBlocks = new();

    private readonly int _placeCount;
    private object?[]? _made;
    private bool[]? _forgotten;

    /// <summary>
    /// A block for a record of <paramref name="shape"/>, its bytes zero and its slots empty.
    /// </summary>
    /// <param name="shape">The shape of the record.</param>
    public ValueBlock(RecordShape shape)
        : this(shape, NewBytes(shape.ByteSize), shape.SlotCount == 0 ? [] : new VBTypedValue[shape.SlotCount], shape.PlaceCount)
    {
    }

    // the block of the elements of an array, each one place of width bytes, all zero. An array whose bytes are more than an int counts is refused before
    // its block is made (VBArrayValue.MaximumLengthOf): the count is checked, so that a block is never shorter than its elements.
    internal ValueBlock(int length, int width)
        : this(null, NewBytes(checked(length * width)), [], length)
    {
        HoldsElements = true;
    }

    // the block of the elements of an array of records of shape, laid end to end: their bytes zero and their slots empty.
    internal ValueBlock(RecordShape shape, int length)
        : this(null, NewBytes(checked(length * shape.ByteSize)), shape.SlotCount == 0 ? [] : new VBTypedValue[checked(length * shape.SlotCount)],
            checked(length * shape.PlaceCount))
    {
    }

    private ValueBlock(RecordShape? shape, (byte[] Bytes, bool IsPinned) bytes, VBTypedValue[] slots, int placeCount)
    {
        Shape = shape;
        (Bytes, IsPinned) = bytes;
        Slots = slots;
        _placeCount = placeCount;
    }

    /// <summary>
    /// Whether the blocks made from now on in the current flow of execution hold their <see cref="Bytes"/> on the pinned object heap, where the garbage
    /// collector never moves them, so that the address of a byte of a block stays the same for the block's life.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A runtime whose session gives addresses that native code reads and writes sets it before the session makes any value, and every block the session
    /// makes is then pinned: a record's, an array's, and the copy of one. Pinning keeps the bytes where they are, so an address taken of a byte of a block
    /// (<see cref="Bytes"/>) is still that byte's address after any garbage collection. A copy is a new block, pinned when this is set where the copy is
    /// made, whether the block it copies is pinned or not.
    /// </para>
    /// <para>
    /// The setting is per flow of execution, not per thread and not process-wide: it is held in an <see cref="AsyncLocal{T}"/>. Code that sets it and
    /// then calls another method, awaits (it is still set after the <see langword="await"/>, on whatever thread the method resumes), or starts a task or
    /// a thread, sees it set there. A flow that never set it, such as another thread's own, sees <see langword="false"/>. A change made inside an
    /// <see langword="async"/> method is not seen by its caller once the method returns, so a method that is awaited and sets it does not set it for the
    /// code that awaited it: set it in the flow that runs the program, before the first value is made, with <see cref="PinNewBlocks"/>, whose scope sets
    /// it back when the program ends. It is <see langword="false"/> until it is set, and a block made while it is <see langword="false"/> is the same as
    /// one made by a runtime that never sets it. Every reader and writer of a block works the same on a pinned block.
    /// </para>
    /// </remarks>
    public static bool PinsNewBlocks
    {
        get => s_pinsNewBlocks.Value;
        set => s_pinsNewBlocks.Value = value;
    }

    /// <summary>
    /// Whether the block was made while <see cref="PinsNewBlocks"/> was set: its <see cref="Bytes"/>, if any, are on the pinned object heap and never move.
    /// </summary>
    /// <remarks>
    /// A block with no bytes holds the shared empty array, which has no address worth keeping, and is pinned all the same when it was made while
    /// <see cref="PinsNewBlocks"/> was set.
    /// </remarks>
    public bool IsPinned { get; }

    /// <summary>
    /// Sets <see cref="PinsNewBlocks"/> in the current flow of execution until the returned scope is disposed, which sets it back to what it was before.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This method is not <see langword="async"/>, so the setting it makes is its caller's: it holds in the caller, in each method the caller calls and each
    /// task it starts, and after each <see langword="await"/> of the caller, until the scope is disposed. Disposing the scope where it was made (a
    /// <see langword="using"/> in the method that runs the program) ends it there, so that the flow that ran the program makes no pinned block after the
    /// program ends: a host that runs one program after another, such as a REPL, pins the blocks of a program that gives addresses and of no other.
    /// </para>
    /// <para>
    /// Scopes nest: an inner scope disposed sets back the value the outer one set. A task started inside a scope keeps the value it started with after the
    /// scope is disposed; one started after sees the value set back. A scope disposed in another flow of execution, in an <see langword="async"/> method
    /// the caller awaits for instance, sets the value back in that flow only, and the flow that made the scope keeps what the scope set. Disposing a
    /// scope twice sets back the same value twice; disposing the default <see cref="PinningScope"/> does nothing.
    /// </para>
    /// </remarks>
    /// <returns>The scope, which a <see langword="using"/> disposes.</returns>
    public static PinningScope PinNewBlocks()
    {
        var scope = new PinningScope(PinsNewBlocks);
        PinsNewBlocks = true;
        return scope;
    }

    /// <summary>
    /// The address in the process of the byte at <paramref name="offset"/> of the block's <see cref="Bytes"/>, which native code reads and writes: the
    /// address stays the byte's for the block's life.
    /// </summary>
    /// <remarks>
    /// Only a pinned block's bytes have an address (<see cref="IsPinned"/>): the garbage collector moves the bytes of any other block. The address is valid
    /// while the block is reachable, and does not keep it so: a caller that hands the address to native code keeps the block. A writer at the address
    /// writes the block's bytes behind the cells made of them, which read what was written once <see cref="Written"/> is called.
    /// </remarks>
    /// <param name="offset">The byte's offset in <see cref="Bytes"/>.</param>
    /// <param name="address">The byte's address; <see cref="MemoryAddress.Zero"/> when there is none.</param>
    /// <returns>
    /// <see langword="false"/> when the block is not pinned, has no bytes, or <paramref name="offset"/> is not the offset of one of its bytes.
    /// </returns>
    public bool TryGetAddress(int offset, out MemoryAddress address)
    {
        if (!IsPinned || (uint)offset >= (uint)Bytes.Length)
        {
            address = MemoryAddress.Zero;
            return false;
        }

        address = new MemoryAddress((long)Marshal.UnsafeAddrOfPinnedArrayElement(Bytes, offset));
        return true;
    }

    /// <summary>
    /// The scope of a <see cref="PinNewBlocks"/>: disposing it sets <see cref="PinsNewBlocks"/> back to what it was when the scope was made.
    /// </summary>
    public readonly struct PinningScope : IDisposable
    {
        private readonly bool _made;
        private readonly bool _was;

        internal PinningScope(bool was) => (_made, _was) = (true, was);

        /// <summary>
        /// Sets <see cref="PinsNewBlocks"/> back to what it was when the scope was made, in the current flow of execution.
        /// </summary>
        public void Dispose()
        {
            if (_made)
            {
                PinsNewBlocks = _was;
            }
        }
    }

    // count zero bytes, pinned when the flow says so. A block of no bytes holds the empty array, which has no address worth keeping.
    private static (byte[], bool) NewBytes(int count) => PinsNewBlocks
        ? (count == 0 ? [] : GC.AllocateArray<byte>(count, pinned: true), true)
        : (count == 0 ? [] : new byte[count], false);

    /// <summary>
    /// The shape of the record the block holds; <see langword="null"/> for the block of an array's elements.
    /// </summary>
    public RecordShape? Shape { get; }

    // whether the block holds the elements of an array of a fixed-width intrinsic type, which keep no cell: a write through a cell of one is counted
    // (Version), so that every other cell of it reads the write. The block of an array of records has no Shape either, and its fields keep their cells.
    internal bool HoldsElements { get; private init; }

    /// <summary>
    /// The bytes of the record's bytes fields, or of the array's elements, little-endian, each at its offset.
    /// </summary>
    /// <remarks>
    /// A caller that writes these bytes other than through a field's or an element's cell calls <see cref="Written"/> afterwards, so that each cell reads
    /// what was written.
    /// </remarks>
    public byte[] Bytes { get; }

    /// <summary>
    /// The values of the reference fields of the record, or of the array's records, each in the slot its shape gives it; none in the block of an array of a
    /// fixed-width intrinsic type.
    /// </summary>
    public VBTypedValue[] Slots { get; }

    /// <summary>
    /// How many times the bytes were written other than through a field's cell: every write of an element of an array of a fixed-width intrinsic type
    /// counts, through a cell of it or not.
    /// </summary>
    public int Version { get; private set; }

    /// <summary>
    /// Says the bytes were written other than through a field's or an element's cell: each cell reads its field or element again.
    /// </summary>
    public void Written() => Version++;

    /// <summary>
    /// Whether the field or element at <paramref name="place"/> is known: a bytes field or an element is, until it is told to forget it.
    /// </summary>
    /// <param name="place">The field's place in the block, or the element's flat index.</param>
    /// <returns><see langword="false"/> when the value is not known.</returns>
    public bool IsKnown(int place) => _forgotten is null || !_forgotten[place];

    // true when no field or element was ever told to forget its value, so all are known; false does not say that one is not known now.
    internal bool IsAllKnown => _forgotten is null;

    internal void Know(int place, bool isKnown)
    {
        if (!isKnown)
        {
            (_forgotten ??= new bool[_placeCount])[place] = true;
        }
        else if (_forgotten is not null)
        {
            _forgotten[place] = false;
        }
    }

    // what is made of the fields, on first need: a block whose fields are not read one by one makes none of it.
    internal object? MadeAt(int place) => _made?[place];

    // whether the field or element at place is known and nothing was made of it: its bytes are all there is of it, and writing them is all a write does.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool IsPlain(int place) => (_forgotten is null || !_forgotten[place]) && (_made is null || _made[place] is null);

    internal void Keep(int place, object made) => (_made ??= new object?[_placeCount])[place] = made;

    // a block of an array's elements that holds the bytes this one holds, and knows what it knows; its slots empty, and nothing made of it. It holds
    // elements that keep no cell when this one does, and is pinned as any new block is (PinsNewBlocks), whether this one is or not.
    internal ValueBlock Copy()
    {
        var copy = new ValueBlock(Shape, NewBytes(Bytes.Length), Slots.Length == 0 ? [] : new VBTypedValue[Slots.Length], _placeCount)
        {
            HoldsElements = HoldsElements,
        };
        Bytes.CopyTo(copy.Bytes, 0);
        copy._forgotten = _forgotten is null ? null : [.. _forgotten];
        return copy;
    }

    // the first places of an array's block, and their first bytes, let what those of another hold: each cell reads its element again.
    internal void LetFrom(ValueBlock source, int places, int bytes)
    {
        source.Bytes.AsSpan(0, bytes).CopyTo(Bytes);
        for (var place = 0; place < places; place++)
        {
            Know(place, source.IsKnown(place));
        }

        Written();
    }

    // the first places of an array's block let the bytes of source, and known: each cell reads its element again.
    internal void LetBytes(ReadOnlySpan<byte> source, int places)
    {
        source.CopyTo(Bytes);
        if (_forgotten is not null)
        {
            Array.Clear(_forgotten, 0, places);
        }

        Written();
    }

    // the first places of an array's block, and its first bytes, zero and known: each cell reads its default again.
    internal void Clear(int places, int bytes)
    {
        Array.Clear(Bytes, 0, bytes);
        if (_forgotten is not null)
        {
            Array.Clear(_forgotten, 0, places);
        }

        Written();
    }
}

/// <summary>
/// The cell of a bytes field of a record, or of an element of an array of a fixed-width type: what it holds is the bytes of its
/// <see cref="ValueBlock"/> at its offset, which reading the cell decodes and writing it encodes.
/// </summary>
public sealed class BlockBytesCell : IKnowledgeBinding
{
    private IRuntimeValue? _read;
    private int _readVersion;

    internal BlockBytesCell(ValueBlock block, int offset, int place, RecordFieldEncoding encoding)
    {
        Block = block;
        Offset = offset;
        Place = place;
        Encoding = encoding;
    }

    /// <summary>
    /// The block the field's or the element's bytes are in.
    /// </summary>
    public ValueBlock Block { get; }

    /// <summary>
    /// The offset of the field's or the element's bytes in the block.
    /// </summary>
    public int Offset { get; }

    /// <summary>
    /// The field's place in the block, or the element's flat index.
    /// </summary>
    public int Place { get; }

    /// <summary>
    /// How the value is encoded.
    /// </summary>
    public RecordFieldEncoding Encoding { get; }

    /// <inheritdoc/>
    public IRuntimeValue Value
    {
        get
        {
            if (_read is null || _readVersion != Block.Version)
            {
                (_read, _readVersion) = (Decode(Block.Bytes.AsSpan(Offset), Encoding), Block.Version);
            }

            return _read;
        }
    }

    /// <inheritdoc/>
    public bool IsKnown => Block.IsKnown(Place);

    /// <inheritdoc/>
    public BindingCapabilities BindingCapabilities => BindingCapabilities.GetValue | BindingCapabilities.SetValue;

    /// <inheritdoc/>
    public IRuntimeValue GetValue(IRuntimeSymbolResolver resolver) => Value;

    /// <inheritdoc/>
    public void SetValue(IRuntimeSymbolResolver resolver, IRuntimeValue value) => Store(value, isKnown: true);

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is not a runtime value of the field's type.</exception>
    public void Store(IRuntimeValue value, bool isKnown)
    {
        Encode(value, Block.Bytes.AsSpan(Offset), Encoding);

        // an element keeps no cell, so another cell of it may have read it: the write is counted before this cell reads it. A field has one cell.
        if (Block.HoldsElements)
        {
            Block.Written();
        }

        (_read, _readVersion) = (value, Block.Version);
        Block.Know(Place, isKnown);
    }

    /// <inheritdoc/>
    public void Forget() => Block.Know(Place, isKnown: false);

    // the field's bytes were written other than through this cell: it decodes them on its next read.
    internal void Reread() => _read = null;

    /// <summary>
    /// The payload <paramref name="bytes"/> encode as <paramref name="encoding"/>, little-endian: an integer, a <c>Boolean</c> as its -1 or 0 and a
    /// <c>Currency</c> as its ten-thousandths in <paramref name="integral"/>; a <c>Single</c>, a <c>Double</c> or the serial of a <c>Date</c> in
    /// <paramref name="floating"/>, the other being 0.
    /// </summary>
    /// <remarks>
    /// The payload of a field's bytes that <see cref="VBUserDefinedTypeValue.TryGetPlainField"/> gives, read with no value boxed: what
    /// <see cref="VBUserDefinedTypeValue.TryReadBytesField"/> reads.
    /// </remarks>
    /// <param name="bytes">The field's or the element's bytes, from its offset.</param>
    /// <param name="encoding">How the value is encoded.</param>
    /// <param name="integral">The payload of an encoding of an integer, a <c>Boolean</c> or a <c>Currency</c>.</param>
    /// <param name="floating">The payload of an encoding of a <c>Single</c> or a <c>Double</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="encoding"/> is <see cref="RecordFieldEncoding.None"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Read(ReadOnlySpan<byte> bytes, RecordFieldEncoding encoding, out long integral, out double floating)
    {
        (integral, floating) = encoding switch
        {
            RecordFieldEncoding.Byte => ((long)bytes[0], 0d),
            RecordFieldEncoding.Int16 or RecordFieldEncoding.Boolean => ((long)BinaryPrimitives.ReadInt16LittleEndian(bytes), 0d),
            RecordFieldEncoding.Int32 => ((long)BinaryPrimitives.ReadInt32LittleEndian(bytes), 0d),
            RecordFieldEncoding.Int64 or RecordFieldEncoding.Currency => (BinaryPrimitives.ReadInt64LittleEndian(bytes), 0d),
            RecordFieldEncoding.Single => (0L, (double)BinaryPrimitives.ReadSingleLittleEndian(bytes)),
            RecordFieldEncoding.Double => (0L, BinaryPrimitives.ReadDoubleLittleEndian(bytes)),
            _ => throw new ArgumentOutOfRangeException(nameof(encoding)),
        };
    }

    /// <summary>
    /// Writes a payload to <paramref name="bytes"/>, encoded as <paramref name="encoding"/>, as <see cref="Read"/> reads it.
    /// </summary>
    /// <remarks>
    /// Only the bytes are written. Written in the bytes <see cref="VBUserDefinedTypeValue.TryGetPlainField"/> gives, a payload of the field's type is a Let
    /// of the field, as <see cref="VBUserDefinedTypeValue.TryWriteBytesField"/> writes it.
    /// </remarks>
    /// <param name="bytes">The field's or the element's bytes, from its offset.</param>
    /// <param name="encoding">How the value is encoded.</param>
    /// <param name="integral">The payload of an encoding of an integer, a <c>Boolean</c> or a <c>Currency</c>.</param>
    /// <param name="floating">The payload of an encoding of a <c>Single</c> or a <c>Double</c>.</param>
    /// <exception cref="OverflowException"><paramref name="integral"/> is out of the range of <paramref name="encoding"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="encoding"/> is <see cref="RecordFieldEncoding.None"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Write(Span<byte> bytes, RecordFieldEncoding encoding, long integral, double floating)
    {
        switch (encoding)
        {
            case RecordFieldEncoding.Byte:
                bytes[0] = checked((byte)integral);
                break;
            case RecordFieldEncoding.Int16 or RecordFieldEncoding.Boolean:
                BinaryPrimitives.WriteInt16LittleEndian(bytes, checked((short)integral));
                break;
            case RecordFieldEncoding.Int32:
                BinaryPrimitives.WriteInt32LittleEndian(bytes, checked((int)integral));
                break;
            case RecordFieldEncoding.Int64 or RecordFieldEncoding.Currency:
                BinaryPrimitives.WriteInt64LittleEndian(bytes, integral);
                break;
            case RecordFieldEncoding.Single:
                BinaryPrimitives.WriteSingleLittleEndian(bytes, (float)floating);
                break;
            case RecordFieldEncoding.Double:
                BinaryPrimitives.WriteDoubleLittleEndian(bytes, floating);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(encoding));
        }
    }

    /// <inheritdoc/>
    public IRuntimeValue Invoke(IRuntimeSymbolResolver resolver, IRuntimeValue[] args) => throw new NotSupportedException();

    /// <summary>
    /// The runtime value that <paramref name="bytes"/> encode as <paramref name="encoding"/>.
    /// </summary>
    /// <param name="bytes">The field's bytes, from its offset.</param>
    /// <param name="encoding">How the field's value is encoded.</param>
    /// <returns>The field's value.</returns>
    public static IRuntimeValue Decode(ReadOnlySpan<byte> bytes, RecordFieldEncoding encoding) => encoding switch
    {
        RecordFieldEncoding.Byte => new VBRuntimeValue<byte>(bytes[0]),
        RecordFieldEncoding.Int16 => new VBRuntimeValue<short>(BinaryPrimitives.ReadInt16LittleEndian(bytes)),
        RecordFieldEncoding.Boolean => new VBRuntimeBooleanValue(BinaryPrimitives.ReadInt16LittleEndian(bytes)),
        RecordFieldEncoding.Int32 => new VBRuntimeValue<int>(BinaryPrimitives.ReadInt32LittleEndian(bytes)),
        RecordFieldEncoding.Int64 => new VBRuntimeValue<long>(BinaryPrimitives.ReadInt64LittleEndian(bytes)),
        RecordFieldEncoding.Single => new VBRuntimeValue<float>(BinaryPrimitives.ReadSingleLittleEndian(bytes)),
        RecordFieldEncoding.Double => new VBRuntimeValue<double>(BinaryPrimitives.ReadDoubleLittleEndian(bytes)),
        RecordFieldEncoding.Currency => new VBRuntimeValue<VBRuntimeCurrencyValue>(new VBRuntimeCurrencyValue(BinaryPrimitives.ReadInt64LittleEndian(bytes))),
        _ => throw new ArgumentOutOfRangeException(nameof(encoding)),
    };

    /// <summary>
    /// Writes <paramref name="value"/> to <paramref name="bytes"/>, encoded as <paramref name="encoding"/>.
    /// </summary>
    /// <param name="value">A runtime value of the field's type.</param>
    /// <param name="bytes">The field's bytes, from its offset.</param>
    /// <param name="encoding">How the field's value is encoded.</param>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is not a runtime value of the field's type.</exception>
    public static void Encode(IRuntimeValue value, Span<byte> bytes, RecordFieldEncoding encoding)
    {
        switch (encoding, value)
        {
            case (RecordFieldEncoding.Byte, VBRuntimeValue<byte> number):
                bytes[0] = number.Value;
                break;
            case (RecordFieldEncoding.Int16, VBRuntimeValue<short> number):
                BinaryPrimitives.WriteInt16LittleEndian(bytes, number.Value);
                break;
            case (RecordFieldEncoding.Boolean, VBRuntimeBooleanValue truth):
                BinaryPrimitives.WriteInt16LittleEndian(bytes, truth.StoredValue);
                break;
            case (RecordFieldEncoding.Int32, VBRuntimeValue<int> number):
                BinaryPrimitives.WriteInt32LittleEndian(bytes, number.Value);
                break;
            case (RecordFieldEncoding.Int64, VBRuntimeValue<long> number):
                BinaryPrimitives.WriteInt64LittleEndian(bytes, number.Value);
                break;
            case (RecordFieldEncoding.Single, VBRuntimeValue<float> number):
                BinaryPrimitives.WriteSingleLittleEndian(bytes, number.Value);
                break;
            case (RecordFieldEncoding.Double, VBRuntimeValue<double> number):
                BinaryPrimitives.WriteDoubleLittleEndian(bytes, number.Value);
                break;
            case (RecordFieldEncoding.Currency, VBRuntimeValue<VBRuntimeCurrencyValue> amount):
                BinaryPrimitives.WriteInt64LittleEndian(bytes, amount.Value.StoredValue);
                break;
            default:
                throw new InvalidOperationException($"a {value.GetType().Name} is no {encoding} value of a record field.");
        }
    }
}
