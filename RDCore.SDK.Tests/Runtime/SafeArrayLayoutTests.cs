using System.Collections.Immutable;
using System.Runtime.InteropServices;
using RDCore.SDK.Runtime.Shared;

namespace RDCore.Tests.Runtime;

/// <summary>
/// The <c>SAFEARRAY</c> descriptor's bytes: where each field is for a 4-byte and an 8-byte pointer, and that what is written is what is read.
/// </summary>
[TestClass]
public sealed class SafeArrayLayoutTests
{
    // each field a value of its own, so that two fields swapped, or one read from the wrong offset, is a different header.
    private static SafeArrayHeader HeaderOf(int dims, long address = 0x1122_3344L) => new(
        (short)dims,
        0x0881,
        0x0102_0304,
        0x0A0B_0C0D,
        new MemoryAddress(address),
        [.. Enumerable.Range(0, dims).Select(dimension => (Count: 100 + dimension, LowerBound: -5 - 10 * dimension))]);

    private static void AssertSame(SafeArrayHeader expected, SafeArrayHeader actual)
    {
        Assert.AreEqual(expected.Dims, actual.Dims);
        Assert.AreEqual(expected.Features, actual.Features);
        Assert.AreEqual(expected.ElementSize, actual.ElementSize);
        Assert.AreEqual(expected.Locks, actual.Locks);
        Assert.AreEqual(expected.Data, actual.Data);
        CollectionAssert.AreEqual(expected.Bounds.ToArray(), actual.Bounds.ToArray());
    }

    [TestMethod]
    [DataRow(4, 1)]
    [DataRow(4, 2)]
    [DataRow(4, 3)]
    [DataRow(8, 1)]
    [DataRow(8, 2)]
    [DataRow(8, 3)]
    public void AWrittenHeader_IsReadBackWithEveryField(int pointerWidth, int dims)
    {
        var header = HeaderOf(dims);
        var image = new byte[SafeArrayLayout.SizeFor(dims, pointerWidth)];

        SafeArrayLayout.Write(image, pointerWidth, header);

        Assert.IsTrue(SafeArrayLayout.TryRead(image, pointerWidth, out var read));
        AssertSame(header, read);
    }

    [TestMethod]
    public void On64Bits_EachFieldIsAtItsNativeOffset()
    {
        var image = new byte[SafeArrayLayout.SizeFor(2, 8)];

        SafeArrayLayout.Write(image, 8, HeaderOf(2, 0x0102_0304_0506_0708L));

        Assert.AreEqual(40, image.Length);
        Assert.AreEqual(2, BitConverter.ToInt16(image, 0), "cDims");
        Assert.AreEqual(0x0881, BitConverter.ToInt16(image, 2), "fFeatures");
        Assert.AreEqual(0x0102_0304, BitConverter.ToInt32(image, 4), "cbElements");
        Assert.AreEqual(0x0A0B_0C0D, BitConverter.ToInt32(image, 8), "cLocks");
        Assert.AreEqual(0, BitConverter.ToInt32(image, 12), "padding");
        Assert.AreEqual(0x0102_0304_0506_0708L, BitConverter.ToInt64(image, 16), "pvData");
        Assert.AreEqual(100, BitConverter.ToInt32(image, 24), "rgsabound[0].cElements");
        Assert.AreEqual(-5, BitConverter.ToInt32(image, 28), "rgsabound[0].lLbound");
        Assert.AreEqual(101, BitConverter.ToInt32(image, 32), "rgsabound[1].cElements");
        Assert.AreEqual(-15, BitConverter.ToInt32(image, 36), "rgsabound[1].lLbound");
    }

    [TestMethod]
    public void On32Bits_EachFieldIsAtItsNativeOffset()
    {
        var image = new byte[SafeArrayLayout.SizeFor(2, 4)];

        SafeArrayLayout.Write(image, 4, HeaderOf(2, 0xF102_0304L));

        Assert.AreEqual(32, image.Length);
        Assert.AreEqual(2, BitConverter.ToInt16(image, 0), "cDims");
        Assert.AreEqual(0x0881, BitConverter.ToInt16(image, 2), "fFeatures");
        Assert.AreEqual(0x0102_0304, BitConverter.ToInt32(image, 4), "cbElements");
        Assert.AreEqual(0x0A0B_0C0D, BitConverter.ToInt32(image, 8), "cLocks");
        Assert.AreEqual(0xF102_0304u, BitConverter.ToUInt32(image, 12), "pvData");
        Assert.AreEqual(100, BitConverter.ToInt32(image, 16), "rgsabound[0].cElements");
        Assert.AreEqual(-5, BitConverter.ToInt32(image, 20), "rgsabound[0].lLbound");
        Assert.AreEqual(101, BitConverter.ToInt32(image, 24), "rgsabound[1].cElements");
        Assert.AreEqual(-15, BitConverter.ToInt32(image, 28), "rgsabound[1].lLbound");
    }

    [TestMethod]
    [DataRow(4, 1, 12, 16, 24)]
    [DataRow(4, 3, 12, 16, 40)]
    [DataRow(8, 1, 16, 24, 32)]
    [DataRow(8, 3, 16, 24, 48)]
    public void TheOffsetsAndTheSize_AreThoseOfTheNativeStructure(int pointerWidth, int rank, int data, int bounds, int size)
    {
        Assert.AreEqual(data, SafeArrayLayout.DataOffset(pointerWidth));
        Assert.AreEqual(bounds, SafeArrayLayout.BoundsOffset(pointerWidth));
        Assert.AreEqual(size, SafeArrayLayout.SizeFor(rank, pointerWidth));
    }

    [TestMethod]
    public void TheFirstBound_IsTheRightmostDimension_AsTheCallerGivesIt()
    {
        // Dim a(1 To 2, 3 To 7): memory has 3 To 7 first. The layout does not reorder; the header's Bounds are the memory's.
        ImmutableArray<(int Count, int LowerBound)> memoryOrder = [(5, 3), (2, 1)];
        var image = new byte[SafeArrayLayout.SizeFor(2, 8)];

        SafeArrayLayout.Write(image, 8, new SafeArrayHeader(2, 0x80, 4, 0, new MemoryAddress(0x1000), memoryOrder));

        Assert.AreEqual(5, BitConverter.ToInt32(image, 24));
        Assert.AreEqual(3, BitConverter.ToInt32(image, 28));
        Assert.AreEqual(2, BitConverter.ToInt32(image, 32));
        Assert.AreEqual(1, BitConverter.ToInt32(image, 36));
    }

    [TestMethod]
    public void Write_ZeroesThePaddingAndLeavesWhatFollowsTheDescriptor()
    {
        var image = new byte[SafeArrayLayout.SizeFor(1, 8) + 3];
        Array.Fill(image, (byte)0xEE);

        SafeArrayLayout.Write(image, 8, HeaderOf(1));

        CollectionAssert.AreEqual(new byte[4], image[12..16]);
        CollectionAssert.AreEqual(new byte[] { 0xEE, 0xEE, 0xEE }, image[^3..]);
    }

    [TestMethod]
    [DataRow(4)]
    [DataRow(8)]
    public void TryRead_RefusesBytesShorterThanTheDescriptorTheySay(int pointerWidth)
    {
        var image = new byte[SafeArrayLayout.SizeFor(2, pointerWidth)];
        SafeArrayLayout.Write(image, pointerWidth, HeaderOf(2));

        Assert.IsTrue(SafeArrayLayout.TryRead(image, pointerWidth, out _));
        Assert.IsFalse(SafeArrayLayout.TryRead(image.AsSpan(0, image.Length - 1), pointerWidth, out var header), "one byte short of its last bound");
        Assert.AreEqual(default(SafeArrayHeader), header);
        Assert.IsFalse(SafeArrayLayout.TryRead(image.AsSpan(0, SafeArrayLayout.BoundsOffset(pointerWidth) - 1), pointerWidth, out _), "not even the fixed fields");
        Assert.IsFalse(SafeArrayLayout.TryRead([], pointerWidth, out _));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(short.MinValue)]
    public void TryRead_RefusesADimensionCountBelowOne(int dims)
    {
        var image = new byte[SafeArrayLayout.SizeFor(1, 8)];
        SafeArrayLayout.Write(image, 8, HeaderOf(1));
        BitConverter.TryWriteBytes(image.AsSpan(0, 2), (short)dims);

        Assert.IsFalse(SafeArrayLayout.TryRead(image, 8, out _));
    }

    [TestMethod]
    public void TryRead_RefusesADimensionCountThatTheBytesCannotHold()
    {
        var image = new byte[SafeArrayLayout.SizeFor(1, 8)];
        SafeArrayLayout.Write(image, 8, HeaderOf(1));
        BitConverter.TryWriteBytes(image.AsSpan(0, 2), short.MaxValue);

        Assert.IsFalse(SafeArrayLayout.TryRead(image, 8, out _));
    }

    [TestMethod]
    public void TryRead_RefusesACountAboveIntMaxValue_ButNotALowerBoundBelowZero()
    {
        var image = new byte[SafeArrayLayout.SizeFor(1, 4)];
        SafeArrayLayout.Write(image, 4, HeaderOf(1));

        Assert.IsTrue(SafeArrayLayout.TryRead(image, 4, out var read));
        Assert.AreEqual(-5, read.Bounds[0].LowerBound);

        BitConverter.TryWriteBytes(image.AsSpan(16, 4), 0x8000_0000u);
        Assert.IsFalse(SafeArrayLayout.TryRead(image, 4, out _));
    }

    [TestMethod]
    public void TryRead_ReadsAnAddressOf4BytesAsUnsigned()
    {
        var image = new byte[SafeArrayLayout.SizeFor(1, 4)];
        SafeArrayLayout.Write(image, 4, HeaderOf(1, 0xFFFF_FFF0L));

        Assert.IsTrue(SafeArrayLayout.TryRead(image, 4, out var read));
        Assert.AreEqual(0xFFFF_FFF0L, read.Data.Value);
    }

    [TestMethod]
    public void Write_RefusesADestinationThatIsTooSmall()
    {
        var image = new byte[SafeArrayLayout.SizeFor(2, 8) - 1];

        Assert.ThrowsExactly<ArgumentException>(() => SafeArrayLayout.Write(image, 8, HeaderOf(2)));
    }

    [TestMethod]
    public void Write_RefusesBoundsThatAreNotItsDimensions()
    {
        var image = new byte[SafeArrayLayout.SizeFor(3, 8)];
        var twoBounds = HeaderOf(2) with { Dims = 3 };
        var threeBounds = HeaderOf(3) with { Dims = 2 };

        Assert.ThrowsExactly<ArgumentException>(() => SafeArrayLayout.Write(image, 8, twoBounds));
        Assert.ThrowsExactly<ArgumentException>(() => SafeArrayLayout.Write(image, 8, threeBounds));
        Assert.ThrowsExactly<ArgumentException>(() => SafeArrayLayout.Write(image, 8, HeaderOf(2) with { Bounds = default }));
    }

    [TestMethod]
    public void Write_RefusesWhatTryReadWouldNotGiveBack()
    {
        var image = new byte[SafeArrayLayout.SizeFor(1, 4)];

        Assert.ThrowsExactly<ArgumentException>(() => SafeArrayLayout.Write(image, 4, HeaderOf(1, 0x1_0000_0000L)), "an address beyond 4 bytes");
        Assert.ThrowsExactly<ArgumentException>(() => SafeArrayLayout.Write(image, 4, HeaderOf(1, -1)), "a negative address");
        Assert.ThrowsExactly<ArgumentException>(() => SafeArrayLayout.Write(image, 4, HeaderOf(1) with { Bounds = [(-1, 0)] }), "a negative count");
        Assert.ThrowsExactly<ArgumentException>(() => SafeArrayLayout.Write(image, 4, HeaderOf(1) with { Dims = 0, Bounds = [] }), "no dimension");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    [DataRow(16)]
    public void APointerWidthThatIsNot4Or8_IsRefusedEverywhere(int pointerWidth)
    {
        var bytes = new byte[64];

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SafeArrayLayout.SizeFor(1, pointerWidth));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SafeArrayLayout.DataOffset(pointerWidth));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SafeArrayLayout.BoundsOffset(pointerWidth));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SafeArrayLayout.TryRead(bytes, pointerWidth, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SafeArrayLayout.Write(bytes, pointerWidth, HeaderOf(1)));
    }

    [TestMethod]
    public void ARankBelowZero_HasNoSize()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SafeArrayLayout.SizeFor(-1, 8));
    }

    [TestMethod]
    [DataRow((short)0x0102, (byte)0x02, (byte)0x01)]
    [DataRow(unchecked((short)0x8003), (byte)0x03, (byte)0x80)]
    public void WriteVarType_WritesTheLast4BytesOfThePrefix_AndNoOther(short varType, byte low, byte high)
    {
        var prefix = new byte[SafeArrayLayout.PrefixSize];
        Array.Fill(prefix, (byte)0xEE);

        SafeArrayLayout.WriteVarType(prefix, varType);

        byte[] expected = [0xEE, 0xEE, 0xEE, 0xEE, 0xEE, 0xEE, 0xEE, 0xEE, 0xEE, 0xEE, 0xEE, 0xEE, low, high, 0, 0];
        CollectionAssert.AreEqual(expected, prefix);
    }

    [TestMethod]
    public void WriteVarType_RefusesFewerThan4Bytes()
    {
        Assert.ThrowsExactly<ArgumentException>(() => SafeArrayLayout.WriteVarType(new byte[3], 3));
    }

    // OLE's own reader, so that where the VARTYPE goes is not only this layout's idea of it. It reads the memory and allocates nothing.
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [DataRow((short)3, (short)0)]
    [DataRow((short)7, (short)0)]
    [DataRow((short)8, SafeArrayLayout.FadfBstr)]
    [DataRow((short)12, SafeArrayLayout.FadfVariant)]
    public unsafe void OnWindows_OleReadsTheVarTypeThatWasWrittenBeforeTheDescriptor(short varType, short elementFeatures)
    {
        var length = SafeArrayLayout.PrefixSize + SafeArrayLayout.SizeFor(1, IntPtr.Size);
        var block = (byte*)NativeMemory.AllocZeroed((nuint)length);
        try
        {
            var memory = new Span<byte>(block, length);
            var features = (short)(SafeArrayLayout.FadfHaveVarType | elementFeatures);
            SafeArrayLayout.WriteVarType(memory[..SafeArrayLayout.PrefixSize], varType);
            SafeArrayLayout.Write(memory[SafeArrayLayout.PrefixSize..], IntPtr.Size,
                new SafeArrayHeader(1, features, 4, 0, new MemoryAddress(0), [(0, 0)]));

            var result = SafeArrayGetVartype(block + SafeArrayLayout.PrefixSize, out var read);

            Assert.AreEqual(0, result, "HRESULT");
            Assert.AreEqual((ushort)varType, read);
        }
        finally
        {
            NativeMemory.Free(block);
        }
    }

    [DllImport("oleaut32.dll", ExactSpelling = true)]
    private static extern unsafe int SafeArrayGetVartype(byte* array, out ushort varType);

    [TestMethod]
    public void TheFeatureFlags_AreTheNativeBits()
    {
        short[] flags =
        [
            SafeArrayLayout.FadfAuto, SafeArrayLayout.FadfStatic, SafeArrayLayout.FadfEmbedded, SafeArrayLayout.FadfFixedSize, SafeArrayLayout.FadfHaveIid,
            SafeArrayLayout.FadfHaveVarType, SafeArrayLayout.FadfBstr, SafeArrayLayout.FadfUnknown, SafeArrayLayout.FadfDispatch, SafeArrayLayout.FadfVariant,
        ];

        CollectionAssert.AreEqual(new short[] { 0x1, 0x2, 0x4, 0x10, 0x40, 0x80, 0x100, 0x200, 0x400, 0x800 }, flags);
    }
}
