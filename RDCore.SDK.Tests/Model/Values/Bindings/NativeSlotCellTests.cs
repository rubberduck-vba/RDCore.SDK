using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Runtime.Shared;
using System.Runtime.InteropServices;

namespace RDCore.Tests.Model.Values.Bindings;

/// <summary>
/// A cell whose value lives in native memory reads, at every read, the value the bytes at its address encode, as the element of an array of its type
/// holding the same bytes reads it, and writes a value there as that element holds it: for every fixed-width intrinsic type.
/// </summary>
[TestClass]
public sealed unsafe class NativeSlotCellTests
{
    // the bytes of a value of each fixed-width type other than its default, little-endian, and the type.
    private static (VBType Type, byte[] Bytes) Case(string type) => type switch
    {
        "Byte" => (VBByteType.TypeInfo, [0xC8]),
        "Integer" => (VBIntegerType.TypeInfo, [0x2E, 0xFB]),
        "Long" => (VBLongType.TypeInfo, [0xEB, 0x32, 0xA4, 0xF8]),
        "LongLong" => (VBLongLongType.TypeInfo, [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x88]),
        "LongPtr" => (VBLongPtrType_x64.TypeInfo, [0x18, 0x00, 0x34, 0x12, 0xF6, 0x7F, 0x00, 0x00]),
        "Single" => (VBSingleType.TypeInfo, BitConverter.GetBytes(1.5f)),
        "Double" => (VBDoubleType.TypeInfo, BitConverter.GetBytes(-2.25)),
        "Currency" => (VBCurrencyType.TypeInfo, BitConverter.GetBytes(123456L)),
        "Date" => (VBDateType.TypeInfo, BitConverter.GetBytes(45000.5)),
        "Boolean" => (VBBooleanType.TypeInfo, [0xFF, 0xFF]),
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    // what an element of an array of the type reads of the bytes: the value the cell's own encoding is checked against.
    private static (RecordFieldEncoding Encoding, VBTypedValue Value) AsAnElement(VBType type, byte[] bytes)
    {
        var array = new VBFixedSizeArrayValue([(0, 0)], type);
        Assert.IsTrue(array.TryLetElementBytesFrom(bytes), "the premise: the type is held as bytes");
        return (array.ElementEncoding, array.ElementAt(0)!);
    }

    private static void WithSlot(int width, Action<nint> use)
    {
        // a slot with a guard byte after it, which no read or write of the slot touches.
        var slot = (byte*)NativeMemory.AllocZeroed((nuint)width + 1);
        try
        {
            slot[width] = 0xA5;
            use((nint)slot);
            Assert.AreEqual(0xA5, slot[width], "the byte after the slot is not written");
        }
        finally
        {
            NativeMemory.Free(slot);
        }
    }

    [TestMethod]
    [DataRow("Byte")]
    [DataRow("Integer")]
    [DataRow("Long")]
    [DataRow("LongLong")]
    [DataRow("LongPtr")]
    [DataRow("Single")]
    [DataRow("Double")]
    [DataRow("Currency")]
    [DataRow("Date")]
    [DataRow("Boolean")]
    public void TheCell_ReadsWhatNativeCodeWrote_AndWritesWhatNativeCodeReads(string type)
    {
        var (vbType, bytes) = Case(type);
        var (encoding, element) = AsAnElement(vbType, bytes);
        WithSlot(bytes.Length, slot =>
        {
            var cell = new NativeSlotCell(new MemoryAddress(slot), encoding);
            Assert.AreEqual(AsAnElement(vbType, new byte[bytes.Length]).Value.RuntimeValue.BoxedValue, cell.Value.BoxedValue, "the zero slot reads as zero bytes");

            Marshal.Copy(bytes, 0, slot, bytes.Length);
            Assert.AreEqual(element.RuntimeValue.BoxedValue, cell.Value.BoxedValue, "the cell reads the bytes native code wrote, as an element does");
            Assert.AreEqual(element.RuntimeValue.GetType(), cell.Value.GetType());

            new Span<byte>((void*)slot, bytes.Length).Clear();
            cell.SetValue(null!, element.RuntimeValue);
            CollectionAssert.AreEqual(bytes, new ReadOnlySpan<byte>((void*)slot, bytes.Length).ToArray(), "the cell writes the bytes native code reads");
            Assert.AreEqual(slot, (nint)cell.Address.Value);
        });
    }

    // a value read from the cell and assigned elsewhere is a copy of what the cell held then: a later write of the slot is not seen in it, as with any cell.
    [TestMethod]
    public void AValueCopiedFromTheCell_IsNotChangedByALaterWriteOfTheSlot()
    {
        WithSlot(4, slot =>
        {
            var cell = new NativeSlotCell(new MemoryAddress(slot), RecordFieldEncoding.Int32);
            Marshal.WriteInt32(slot, 5);
            var copy = DataValues.Copy(new VBLongValue(0) with { Handle = cell });

            Marshal.WriteInt32(slot, 6);

            Assert.AreEqual(5, copy.RuntimeValue.BoxedValue);
            Assert.AreEqual(6, cell.Value.BoxedValue);
        });
    }

    [TestMethod]
    public void WhetherTheValueIsKnown_IsTheCellsOwn()
    {
        WithSlot(4, slot =>
        {
            var cell = new NativeSlotCell(new MemoryAddress(slot), RecordFieldEncoding.Int32);
            Assert.IsTrue(cell.IsKnown);

            cell.Forget();
            Assert.IsFalse(cell.IsKnown);

            cell.Store(new VBLongValue(3).RuntimeValue, isKnown: true);
            Assert.IsTrue(cell.IsKnown);
            Assert.AreEqual(3, Marshal.ReadInt32(slot));
        });
    }

    [TestMethod]
    public void AValueOfAnotherType_IsNotWritten()
    {
        WithSlot(4, slot =>
        {
            var cell = new NativeSlotCell(new MemoryAddress(slot), RecordFieldEncoding.Int32);

            Assert.ThrowsExactly<InvalidOperationException>(() => cell.Store(new VBDoubleValue(1).RuntimeValue, isKnown: true));
            Assert.AreEqual(0, Marshal.ReadInt32(slot));
        });
    }

    [TestMethod]
    public void TheNullAddress_OrNoEncoding_MakesNoCell()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new NativeSlotCell(MemoryAddress.Zero, RecordFieldEncoding.Int32));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new NativeSlotCell(new MemoryAddress(0x1000), RecordFieldEncoding.None));
    }
}
