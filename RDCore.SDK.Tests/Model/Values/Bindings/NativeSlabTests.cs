using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;
using System.Runtime.InteropServices;

namespace RDCore.Tests.Model.Values.Bindings;

/// <summary>
/// A slab is a zeroed, 16-byte aligned block of native memory that gives a <see cref="NativeSlotCell"/> for the bytes of any offset where the value fits,
/// and refuses every offset where it does not, and the cells of a disposed slab.
/// </summary>
[TestClass]
public sealed class NativeSlabTests
{
    private static readonly RecordFieldEncoding[] AllEncodings =
    [
        RecordFieldEncoding.Byte, RecordFieldEncoding.Int16, RecordFieldEncoding.Boolean, RecordFieldEncoding.Int32,
        RecordFieldEncoding.Single, RecordFieldEncoding.Int64, RecordFieldEncoding.Double, RecordFieldEncoding.Currency,
    ];

    // fails when the slab is not cleared: the memory a slab gets is first dirtied and freed, so that an allocation that skips the clearing is likely to
    // get those bytes back.
    [TestMethod]
    public void EveryByteOfANewSlab_IsZero()
    {
        for (var round = 0; round < 8; round++)
        {
            using var dirty = new NativeSlab(4096);
            for (var i = 0; i < 4096; i += 8)
            {
                dirty.CellAt(i, RecordFieldEncoding.Int64).Store(new VBLongLongValue(-1L).RuntimeValue, isKnown: true);
            }
        }

        using var slab = new NativeSlab(4096);
        for (var i = 0; i < 4096; i++)
        {
            Assert.AreEqual((byte)0, Marshal.ReadByte((nint)slab.Start.Value + i), $"byte {i}");
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(7)]
    [DataRow(16)]
    [DataRow(17)]
    [DataRow(100)]
    [DataRow(4096)]
    public void TheStartOfASlab_IsAligned_AndByteCountIsWhatWasAsked(int byteCount)
    {
        using var slab = new NativeSlab(byteCount);

        Assert.AreEqual(byteCount, slab.ByteCount);
        Assert.AreEqual(0L, slab.Start.Value % 16, "the address is a multiple of 16");
        Assert.AreNotEqual(0L, slab.Start.Value);
    }

    [TestMethod]
    public void TwoSlabs_AreTwoBlocks()
    {
        using var a = new NativeSlab(32);
        using var b = new NativeSlab(32);

        a.CellAt(0, RecordFieldEncoding.Int32).Store(new VBLongValue(7).RuntimeValue, isKnown: true);

        Assert.AreNotEqual(a.Start, b.Start);
        Assert.AreEqual(0, Marshal.ReadInt32((nint)b.Start.Value), "a write of one slab is not seen in the other");
    }

    [TestMethod]
    public void ACell_WritesAndReadsTheBytesAtItsOffset_SeenAtTheRawAddress()
    {
        using var slab = new NativeSlab(32);
        var cell = slab.CellAt(12, RecordFieldEncoding.Int32);

        cell.SetValue(null!, new VBLongValue(0x01020304).RuntimeValue);

        Assert.AreEqual(0x01020304, Marshal.ReadInt32((nint)slab.Start.Value + 12), "written at Start + offset");
        Assert.AreEqual((nint)slab.Start.Value + 12, (nint)cell.Address.Value);
        Marshal.WriteInt32((nint)slab.Start.Value + 12, 0x0A0B0C0D);
        Assert.AreEqual(0x0A0B0C0D, cell.Value.BoxedValue, "reads what was written at the address");
    }

    [TestMethod]
    public void CellsOfOtherWidthsAtTheSameOffset_ShareTheBytes_LittleEndian()
    {
        using var slab = new NativeSlab(16);
        var wide = slab.CellAt(4, RecordFieldEncoding.Int32);
        var first = slab.CellAt(4, RecordFieldEncoding.Byte);
        var last = slab.CellAt(7, RecordFieldEncoding.Byte);
        var low = slab.CellAt(4, RecordFieldEncoding.Int16);

        wide.SetValue(null!, new VBLongValue(0x01020304).RuntimeValue);

        Assert.AreEqual((byte)0x04, first.Value.BoxedValue, "the lowest byte of the Long");
        Assert.AreEqual((byte)0x01, last.Value.BoxedValue, "the highest byte of the Long");
        Assert.AreEqual((short)0x0304, low.Value.BoxedValue);
    }

    [TestMethod]
    public void NeighbouringCells_AreIndependent()
    {
        using var slab = new NativeSlab(16);
        var a = slab.CellAt(0, RecordFieldEncoding.Int32);
        var b = slab.CellAt(4, RecordFieldEncoding.Int32);
        var c = slab.CellAt(8, RecordFieldEncoding.Int64);

        a.SetValue(null!, new VBLongValue(-1).RuntimeValue);
        c.SetValue(null!, new VBLongLongValue(long.MinValue).RuntimeValue);

        Assert.AreEqual(0, b.Value.BoxedValue, "the cell between two written ones is untouched");
        Assert.AreEqual(-1, a.Value.BoxedValue);
        Assert.AreEqual(long.MinValue, c.Value.BoxedValue);
        Assert.AreEqual(-1, Marshal.ReadInt32((nint)slab.Start.Value));
        Assert.AreEqual(0, Marshal.ReadInt32((nint)slab.Start.Value + 4));
    }

    // an offset that is not a multiple of the width is accepted: fails when CellAt demands alignment.
    [TestMethod]
    public void ACell_AtAnOffsetThatIsNotAMultipleOfItsWidth_IsGiven()
    {
        using var slab = new NativeSlab(16);
        var cell = slab.CellAt(3, RecordFieldEncoding.Int64);

        cell.SetValue(null!, new VBLongLongValue(0x0102030405060708).RuntimeValue);

        Assert.AreEqual(0x0102030405060708, Marshal.ReadInt64((nint)slab.Start.Value + 3));
        Assert.AreEqual((nint)slab.Start.Value + 3, (nint)cell.Address.Value);
    }

    // the cell at the end of the slab fits (the bound is inclusive), and the byte after the value is not written: fails when the bound is off by one in
    // either direction, or when the cell is written wider than its encoding.
    [TestMethod]
    public void ACell_WhoseLastByteIsTheLastByteOfTheSlab_IsGiven_AndWritesOnlyItsBytes()
    {
        foreach (var encoding in AllEncodings)
        {
            var width = RecordShape.WidthOf(encoding);
            using var slab = new NativeSlab(width + 4);
            var cell = slab.CellAt(4, encoding);
            Assert.AreEqual((nint)slab.Start.Value + 4, (nint)cell.Address.Value, $"{encoding}");
            cell.SetValue(null!, encoding switch
            {
                RecordFieldEncoding.Byte => new VBByteValue(0xFF).RuntimeValue,
                RecordFieldEncoding.Int16 => new VBIntegerValue(-1).RuntimeValue,
                RecordFieldEncoding.Boolean => new VBBooleanValue(true).RuntimeValue,
                RecordFieldEncoding.Int32 => new VBLongValue(-1).RuntimeValue,
                RecordFieldEncoding.Single => new VBSingleValue(1.5f).RuntimeValue,
                RecordFieldEncoding.Int64 => new VBLongLongValue(-1).RuntimeValue,
                RecordFieldEncoding.Double => new VBDoubleValue(1.5).RuntimeValue,
                _ => new VBCurrencyValue(-1.5m).RuntimeValue,
            });

            for (var i = 0; i < 4; i++)
            {
                Assert.AreEqual((byte)0, Marshal.ReadByte((nint)slab.Start.Value + i), $"{encoding}: byte {i} before the cell");
            }

            Assert.AreNotEqual((byte)0, Marshal.ReadByte((nint)slab.Start.Value + width + 3), $"{encoding}: the last byte of the cell is the last byte of the slab");
        }
    }

    [TestMethod]
    [DataRow(-1, RecordFieldEncoding.Byte)]
    [DataRow(int.MinValue, RecordFieldEncoding.Byte)]
    [DataRow(16, RecordFieldEncoding.Byte)]
    [DataRow(15, RecordFieldEncoding.Int16)]
    [DataRow(13, RecordFieldEncoding.Int32)]
    [DataRow(9, RecordFieldEncoding.Int64)]
    [DataRow(9, RecordFieldEncoding.Double)]
    [DataRow(9, RecordFieldEncoding.Currency)]
    [DataRow(15, RecordFieldEncoding.Boolean)]
    [DataRow(13, RecordFieldEncoding.Single)]
    [DataRow(int.MaxValue, RecordFieldEncoding.Int64)]
    public void ACell_OutsideTheSlab_IsRefused(int offset, RecordFieldEncoding encoding)
    {
        using var slab = new NativeSlab(16);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => slab.CellAt(offset, encoding));
    }

    [TestMethod]
    public void ACell_WithNoEncoding_IsRefused()
    {
        using var slab = new NativeSlab(16);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => slab.CellAt(0, RecordFieldEncoding.None));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void ASlabOfNoBytes_OrANegativeCount_IsRefused(int byteCount)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new NativeSlab(byteCount));
    }

    [TestMethod]
    public void ADisposedSlab_GivesNoCell_AndNoStart()
    {
        var slab = new NativeSlab(16);
        var size = slab.ByteCount;
        slab.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => slab.CellAt(0, RecordFieldEncoding.Int32));
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = slab.Start);
        Assert.AreEqual(size, slab.ByteCount, "the size is what was asked, still");
    }

    // what is observable of "frees once": a second Dispose neither throws nor frees again. A double free is not observable without a hook on the
    // allocator, so that it does not happen is not claimed by a row: the field is set to null before the free, which the disposed rows above show.
    [TestMethod]
    public void DisposingTwice_DoesNotThrow()
    {
        var slab = new NativeSlab(16);

        slab.Dispose();
        slab.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = slab.Start);
    }
}
