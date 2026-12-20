using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Runtime.Shared;
using System.Runtime.InteropServices;

namespace RDCore.SDK.Model.Values.Bindings;

/// <summary>
/// A block of native memory, zeroed and 16-byte aligned, that owns the bytes of the <see cref="NativeSlotCell"/>s of a group of variables: a module's
/// variables, or the variables of one activation of a procedure.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="NativeSlotCell"/> neither allocates nor frees the memory it reads and writes: its owner keeps the address valid for as long as the cell is
/// used. A slab is that owner. A runtime that gives the variables of a module or of an activation addresses native code can use, such as the address
/// <c>VarPtr</c> gives, lays the variables out in one slab, takes the cell of each with <see cref="CellAt"/>, and disposes the slab when the module's
/// session or the activation ends.
/// </para>
/// <para>
/// The slab allocates once, zeroed, so every cell reads 0 (<c>False</c>, <c>0</c>, <c>0.0</c>) until something writes it, as a variable of a procedure
/// does at entry. The layout is the owner's: <see cref="CellAt"/> accepts any offset where the cell fits, aligned to its width or not, and cells may
/// overlap, in which case a write through one is seen through the other. <see cref="Start"/> is 16-byte aligned, so a cell whose offset is a multiple of
/// its width is aligned to its width too.
/// </para>
/// <para>
/// <strong>A cell is valid until its slab is disposed.</strong> <see cref="Dispose"/> frees the memory, and a cell given by <see cref="CellAt"/> that is
/// read or written afterwards reads or writes freed memory: the behaviour is undefined, and can corrupt memory or end the process. The slab cannot
/// invalidate the cells it gave, so the owner must stop using them, and must not hand them out beyond the slab's life. There is no finalizer: a slab
/// that is not disposed keeps its memory until the process ends.
/// </para>
/// <para>
/// The class is not thread-safe. <see cref="Dispose"/> running at the same time as <see cref="CellAt"/> or <see cref="Start"/>, or as a read or a write
/// of a cell, is the owner's bug.
/// </para>
/// </remarks>
public sealed unsafe class NativeSlab : IDisposable
{
    private void* _start;

    /// <summary>
    /// Allocates <paramref name="byteCount"/> bytes of native memory, 16-byte aligned, every byte 0.
    /// </summary>
    /// <param name="byteCount">The size of the slab in bytes, at least 1: a slab of no bytes has no address, and no cell fits it.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="byteCount"/> is 0 or negative.</exception>
    /// <exception cref="OutOfMemoryException">The process cannot allocate that many bytes.</exception>
    public NativeSlab(int byteCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(byteCount);

        _start = NativeMemory.AlignedAlloc((nuint)byteCount, 16);
        NativeMemory.Clear(_start, (nuint)byteCount);
        ByteCount = byteCount;
    }

    /// <summary>
    /// The size of the slab in bytes, as it was allocated. It stays the same after <see cref="Dispose"/>.
    /// </summary>
    public int ByteCount { get; }

    /// <summary>
    /// The address in the process of the slab's first byte, a multiple of 16. The address of the byte at an offset is <see cref="Start"/> plus the offset,
    /// and the <see cref="NativeSlotCell.Address"/> of the cell <see cref="CellAt"/> gives for it.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The slab is disposed: its memory is freed and no longer has an address.</exception>
    public MemoryAddress Start
    {
        get
        {
            ObjectDisposedException.ThrowIf(_start == null, this);
            return new MemoryAddress((long)_start);
        }
    }

    /// <summary>
    /// The cell of a value encoded as <paramref name="encoding"/> in the bytes at <paramref name="offset"/> of the slab: reading it decodes those bytes,
    /// writing it encodes them, as <see cref="NativeSlotCell"/> does at any address.
    /// </summary>
    /// <param name="offset">The offset in bytes from <see cref="Start"/> of the value's first byte. It does not have to be a multiple of the value's
    /// width. The value's whole width must lie inside the slab.</param>
    /// <param name="encoding">How the value is encoded, which gives its width in bytes: 1 for <see cref="RecordFieldEncoding.Byte"/>, 2 for
    /// <see cref="RecordFieldEncoding.Int16"/> and <see cref="RecordFieldEncoding.Boolean"/>, 4 for <see cref="RecordFieldEncoding.Int32"/> and
    /// <see cref="RecordFieldEncoding.Single"/>, 8 for <see cref="RecordFieldEncoding.Int64"/>, <see cref="RecordFieldEncoding.Double"/> and
    /// <see cref="RecordFieldEncoding.Currency"/>.</param>
    /// <returns>A new cell on every call. Two cells at the same offset, or at offsets whose bytes overlap, read and write the same bytes. The cell is
    /// valid until the slab is disposed.</returns>
    /// <exception cref="ObjectDisposedException">The slab is disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="encoding"/> is <see cref="RecordFieldEncoding.None"/>, or
    /// <paramref name="offset"/> is negative, or the bytes of the value, from <paramref name="offset"/> for the width of <paramref name="encoding"/>,
    /// do not all lie inside the <see cref="ByteCount"/> bytes of the slab.</exception>
    public NativeSlotCell CellAt(int offset, RecordFieldEncoding encoding)
    {
        ObjectDisposedException.ThrowIf(_start == null, this);
        ArgumentOutOfRangeException.ThrowIfEqual(encoding, RecordFieldEncoding.None);
        var width = RecordShape.WidthOf(encoding);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, ByteCount - width);

        return new NativeSlotCell(new MemoryAddress((long)_start + offset), encoding);
    }

    /// <summary>
    /// Frees the slab's memory. Calling it again does nothing. Every cell <see cref="CellAt"/> gave is invalid from now on: see the remarks of the class.
    /// </summary>
    public void Dispose()
    {
        var start = _start;
        _start = null;
        if (start != null)
        {
            NativeMemory.AlignedFree(start);
        }
    }
}
