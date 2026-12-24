using System.Buffers.Binary;
using System.Collections.Immutable;

namespace RDCore.SDK.Runtime.Shared;

/// <summary>
/// The bytes of a <c>SAFEARRAY</c> descriptor, the structure that an array, and a <c>Variant</c> holding an array, points to in a program that runs as MS-VBA
/// does: where each field is for a pointer width of 4 or 8 bytes, and <see cref="TryRead"/> and <see cref="Write"/> for the descriptor as a whole.
/// </summary>
/// <remarks>
/// <para>
/// The layout is the native one, little-endian: <c>cDims</c> (2 bytes), <c>fFeatures</c> (2), <c>cbElements</c> (4), <c>cLocks</c> (4), then
/// <c>pvData</c> (a pointer wide, at the next offset that is a multiple of its width: 12 in a 32-bit session, 16 in a 64-bit one), then
/// <c>rgsabound</c>: one <c>{cElements, lLbound}</c> pair of 4 bytes each per dimension, the rightmost dimension of the array first
/// (see <see cref="SafeArrayHeader"/>).
/// </para>
/// <para>
/// Nothing here allocates a descriptor, finds one in memory or reads an array's elements; it is the one place that knows where each field is.
/// </para>
/// <para>
/// OLE keeps more about some arrays in the <see cref="PrefixSize"/> bytes right before the descriptor, at both pointer widths, and the descriptor's flags
/// alone tell it to read them there: the <c>VARTYPE</c> when <see cref="FadfHaveVarType"/> is set (see <see cref="WriteVarType"/>), or the interface
/// identifier when <see cref="FadfHaveIid"/> is. A descriptor with either flag that native code is given needs that room before it, in the same block.
/// </para>
/// </remarks>
public static class SafeArrayLayout
{
    /// <summary>
    /// <c>FADF_AUTO</c>: the array is allocated on the stack.
    /// </summary>
    public const short FadfAuto = 0x0001;

    /// <summary>
    /// <c>FADF_STATIC</c>: the array is statically allocated.
    /// </summary>
    public const short FadfStatic = 0x0002;

    /// <summary>
    /// <c>FADF_EMBEDDED</c>: the array is embedded in a structure.
    /// </summary>
    public const short FadfEmbedded = 0x0004;

    /// <summary>
    /// <c>FADF_FIXEDSIZE</c>: the array may not be resized or reallocated.
    /// </summary>
    public const short FadfFixedSize = 0x0010;

    /// <summary>
    /// <c>FADF_HAVEIID</c>: the array has an interface identifier (the elements are interface pointers).
    /// </summary>
    public const short FadfHaveIid = 0x0040;

    /// <summary>
    /// <c>FADF_HAVEVARTYPE</c>: the array has a <c>VARTYPE</c> that says what its elements are.
    /// </summary>
    public const short FadfHaveVarType = 0x0080;

    /// <summary>
    /// <c>FADF_BSTR</c>: an array of <c>BSTR</c>s.
    /// </summary>
    public const short FadfBstr = 0x0100;

    /// <summary>
    /// <c>FADF_UNKNOWN</c>: an array of <c>IUnknown</c> pointers.
    /// </summary>
    public const short FadfUnknown = 0x0200;

    /// <summary>
    /// <c>FADF_DISPATCH</c>: an array of <c>IDispatch</c> pointers.
    /// </summary>
    public const short FadfDispatch = 0x0400;

    /// <summary>
    /// <c>FADF_VARIANT</c>: an array of <c>VARIANT</c>s.
    /// </summary>
    public const short FadfVariant = 0x0800;

    /// <summary>
    /// How many bytes to reserve right before a descriptor for what OLE keeps there: 16, the size of an interface identifier, at both pointer widths.
    /// The descriptor begins this many bytes into the block that holds it, so the block is freed by its own address, not the descriptor's.
    /// <see cref="SizeFor"/> does not count these bytes.
    /// </summary>
    public const int PrefixSize = 16;

    // cDims, fFeatures, cbElements, cLocks: where pvData would begin were a pointer 1 byte wide.
    private const int FixedFieldsSize = 12;

    // one SAFEARRAYBOUND: cElements and lLbound.
    private const int BoundSize = 2 * sizeof(int);

    /// <summary>
    /// How many bytes a descriptor of <paramref name="rank"/> dimensions occupies: <see cref="BoundsOffset"/> plus 8 bytes for each dimension.
    /// </summary>
    /// <param name="rank">How many dimensions the descriptor has room for; 0 or more.</param>
    /// <param name="pointerWidth">How wide a pointer is in the session, in bytes: 4 or 8.</param>
    /// <returns>The size in bytes: 24 + 8 * <paramref name="rank"/> for 8-byte pointers, 16 + 8 * <paramref name="rank"/> for 4-byte ones.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rank"/> is negative, or <paramref name="pointerWidth"/> is not 4 or 8.</exception>
    public static int SizeFor(int rank, int pointerWidth)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rank);
        return BoundsOffset(pointerWidth) + rank * BoundSize;
    }

    /// <summary>
    /// Where the address of the elements (<c>pvData</c>) is in a descriptor.
    /// </summary>
    /// <param name="pointerWidth">How wide a pointer is in the session, in bytes: 4 or 8.</param>
    /// <returns>12 for 4-byte pointers, 16 for 8-byte ones (the pointer is aligned to its own width, after 4 bytes of padding in the 64-bit layout).</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pointerWidth"/> is not 4 or 8.</exception>
    public static int DataOffset(int pointerWidth)
    {
        CheckWidth(pointerWidth);
        return (FixedFieldsSize + pointerWidth - 1) / pointerWidth * pointerWidth;
    }

    /// <summary>
    /// Where the dimensions' counts and lower bounds (<c>rgsabound</c>) begin in a descriptor: right after the address of the elements.
    /// </summary>
    /// <param name="pointerWidth">How wide a pointer is in the session, in bytes: 4 or 8.</param>
    /// <returns>16 for 4-byte pointers, 24 for 8-byte ones.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pointerWidth"/> is not 4 or 8.</exception>
    public static int BoundsOffset(int pointerWidth) => DataOffset(pointerWidth) + pointerWidth;

    /// <summary>
    /// Reads the descriptor that <paramref name="bytes"/> begin with.
    /// </summary>
    /// <param name="bytes">The bytes of the descriptor; more bytes than it takes are ignored.</param>
    /// <param name="pointerWidth">How wide a pointer is in the session, in bytes: 4 or 8.</param>
    /// <param name="header">The descriptor's fields, in the order the memory has them; the default value when this returns <see langword="false"/>.</param>
    /// <returns>
    /// <see langword="false"/> when <paramref name="bytes"/> are fewer than <see cref="SizeFor"/> says the descriptor they begin with occupies (which includes
    /// fewer than <see cref="BoundsOffset"/>, where <c>cDims</c> cannot be told), when <c>cDims</c> is less than 1 (it is 16 bits, so more than 32767 is
    /// taken for negative: no array has either), or when a dimension's <c>cElements</c> is more than <see cref="int.MaxValue"/>; otherwise <see langword="true"/>.
    /// A 4-byte <c>pvData</c> is read as unsigned. An 8-byte one is read as signed, so one with its high bit set gives a negative
    /// <see cref="SafeArrayHeader.Data"/>, which <see cref="Write"/> refuses. Nothing else is checked: an address, a lock count or an element size that makes no sense is the caller's to judge.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pointerWidth"/> is not 4 or 8.</exception>
    public static bool TryRead(ReadOnlySpan<byte> bytes, int pointerWidth, out SafeArrayHeader header)
    {
        header = default;
        var boundsAt = BoundsOffset(pointerWidth);
        if (bytes.Length < boundsAt)
        {
            return false;
        }

        var dims = BinaryPrimitives.ReadInt16LittleEndian(bytes);
        if (dims < 1 || bytes.Length < SizeFor(dims, pointerWidth))
        {
            return false;
        }

        var bounds = ImmutableArray.CreateBuilder<(int Count, int LowerBound)>(dims);
        for (var dimension = 0; dimension < dims; dimension++)
        {
            var at = boundsAt + dimension * BoundSize;
            var count = BinaryPrimitives.ReadInt32LittleEndian(bytes[at..]);
            if (count < 0)
            {
                return false;
            }

            bounds.Add((count, BinaryPrimitives.ReadInt32LittleEndian(bytes[(at + sizeof(int))..])));
        }

        var data = bytes[DataOffset(pointerWidth)..];
        header = new SafeArrayHeader(
            dims,
            BinaryPrimitives.ReadInt16LittleEndian(bytes[2..]),
            BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]),
            BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]),
            new MemoryAddress(pointerWidth == sizeof(int) ? BinaryPrimitives.ReadUInt32LittleEndian(data) : BinaryPrimitives.ReadInt64LittleEndian(data)),
            bounds.MoveToImmutable());
        return true;
    }

    /// <summary>
    /// Writes <paramref name="header"/> as the descriptor that begins <paramref name="destination"/>. It sets the first <see cref="SizeFor"/> bytes for
    /// <see cref="SafeArrayHeader.Dims"/> dimensions, with the padding of the 64-bit layout as zeros; the bytes that follow are left as they are.
    /// Nothing is written when an exception is thrown.
    /// </summary>
    /// <param name="destination">Where the descriptor goes.</param>
    /// <param name="pointerWidth">How wide a pointer is in the session, in bytes: 4 or 8.</param>
    /// <param name="header">The descriptor's fields; its <see cref="SafeArrayHeader.Bounds"/> in memory order (the rightmost dimension of the array first).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pointerWidth"/> is not 4 or 8.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="destination"/> is shorter than <see cref="SizeFor"/> of <see cref="SafeArrayHeader.Dims"/>; <see cref="SafeArrayHeader.Dims"/> is less than 1;
    /// <see cref="SafeArrayHeader.Bounds"/> is the default value, has not <see cref="SafeArrayHeader.Dims"/> items, or has an item with a negative count; or
    /// <see cref="SafeArrayHeader.Data"/> is a negative address (with either pointer width, so the negative address that
    /// <see cref="TryRead"/> returns for an 8-byte <c>pvData</c> with its high bit set is refused) or, with 4-byte pointers, an address above
    /// <see cref="uint.MaxValue"/>.
    /// </exception>
    public static void Write(Span<byte> destination, int pointerWidth, SafeArrayHeader header)
    {
        CheckWidth(pointerWidth);
        if (header.Dims < 1)
        {
            throw new ArgumentException("A descriptor has at least one dimension.", nameof(header));
        }

        if (header.Bounds.IsDefault || header.Bounds.Length != header.Dims)
        {
            throw new ArgumentException($"The descriptor has {header.Dims} dimensions and {(header.Bounds.IsDefault ? 0 : header.Bounds.Length)} bounds.", nameof(header));
        }

        if (destination.Length < SizeFor(header.Dims, pointerWidth))
        {
            throw new ArgumentException($"A descriptor of {header.Dims} dimensions takes {SizeFor(header.Dims, pointerWidth)} bytes.", nameof(destination));
        }

        var address = header.Data.Value;
        if (address < 0 || (pointerWidth == sizeof(int) && address > uint.MaxValue))
        {
            throw new ArgumentException($"The address {address} is not one that a {pointerWidth}-byte pointer holds.", nameof(header));
        }

        if (header.Bounds.Any(bound => bound.Count < 0))
        {
            throw new ArgumentException("A dimension has a negative count.", nameof(header));
        }

        var dataAt = DataOffset(pointerWidth);
        destination[..SizeFor(header.Dims, pointerWidth)].Clear();
        BinaryPrimitives.WriteInt16LittleEndian(destination, header.Dims);
        BinaryPrimitives.WriteInt16LittleEndian(destination[2..], header.Features);
        BinaryPrimitives.WriteInt32LittleEndian(destination[4..], header.ElementSize);
        BinaryPrimitives.WriteInt32LittleEndian(destination[8..], header.Locks);
        if (pointerWidth == sizeof(int))
        {
            BinaryPrimitives.WriteUInt32LittleEndian(destination[dataAt..], (uint)address);
        }
        else
        {
            BinaryPrimitives.WriteInt64LittleEndian(destination[dataAt..], address);
        }

        for (var dimension = 0; dimension < header.Dims; dimension++)
        {
            var at = BoundsOffset(pointerWidth) + dimension * BoundSize;
            BinaryPrimitives.WriteInt32LittleEndian(destination[at..], header.Bounds[dimension].Count);
            BinaryPrimitives.WriteInt32LittleEndian(destination[(at + sizeof(int))..], header.Bounds[dimension].LowerBound);
        }
    }

    /// <summary>
    /// Writes the <c>VARTYPE</c> of an array's elements where OLE's <c>SafeArrayGetVartype</c> reads it when the descriptor has
    /// <see cref="FadfHaveVarType"/>: in the 4 bytes right before the descriptor, as a 32-bit value whose upper half is zero.
    /// </summary>
    /// <param name="prefix">
    /// The bytes that end where the descriptor begins, normally <see cref="PrefixSize"/> of them. Only the last 4 are written; the others are left as they are.
    /// </param>
    /// <param name="varType">The <c>VARTYPE</c> of the elements, without <c>VT_ARRAY</c>: 3 (<c>VT_I4</c>) for an array of 32-bit integers.</param>
    /// <remarks>
    /// This does not set <see cref="FadfHaveVarType"/>: that is in <see cref="SafeArrayHeader.Features"/>, which <see cref="Write"/> puts in the descriptor.
    /// An array with <see cref="FadfHaveIid"/> has no <c>VARTYPE</c>: its interface identifier takes these bytes.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="prefix"/> is shorter than 4 bytes.</exception>
    public static void WriteVarType(Span<byte> prefix, short varType)
    {
        if (prefix.Length < sizeof(int))
        {
            throw new ArgumentException($"A VARTYPE takes the {sizeof(int)} bytes before the descriptor.", nameof(prefix));
        }

        BinaryPrimitives.WriteUInt32LittleEndian(prefix[^sizeof(int)..], (ushort)varType);
    }

    private static void CheckWidth(int pointerWidth)
    {
        if (pointerWidth is not (sizeof(int) or sizeof(long)))
        {
            throw new ArgumentOutOfRangeException(nameof(pointerWidth), pointerWidth, "A pointer is 4 or 8 bytes wide.");
        }
    }
}
