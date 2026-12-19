using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;
using System.Runtime.InteropServices;

namespace RDCore.Tests.Runtime;

/// <summary>
/// The process's address space reads and writes a range of its own memory at its raw address, any range but one at the null address.
/// </summary>
[TestClass]
public sealed unsafe class ProcessAddressSpaceTests
{
    private static readonly ISessionAddressSpace Space = ProcessAddressSpace.Instance;

    [TestMethod]
    public void ARange_IsWrittenAndReadAtItsAddress_FromAnyByteOfABuffer()
    {
        var buffer = (byte*)NativeMemory.AllocZeroed(16);
        try
        {
            var at = new MemoryAddress((nint)buffer) + 3;

            Assert.IsTrue(Space.TryWriteRange(at, [1, 2, 3, 4, 5]));
            CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 1, 2, 3, 4, 5, 0 }, new ReadOnlySpan<byte>(buffer, 9).ToArray(), "only the range is written");

            Span<byte> read = stackalloc byte[3];
            Assert.IsTrue(Space.TryReadRange(at + 1, read));
            CollectionAssert.AreEqual(new byte[] { 2, 3, 4 }, read.ToArray());
        }
        finally
        {
            NativeMemory.Free(buffer);
        }
    }

    [TestMethod]
    public void TheNullAddress_IsNeitherReadNorWritten_ButAnEmptyRangeIsAnywhere()
    {
        Span<byte> read = stackalloc byte[1];

        Assert.IsFalse(Space.TryReadRange(MemoryAddress.Zero, read));
        Assert.IsFalse(Space.TryWriteRange(MemoryAddress.Zero, [1]));
        Assert.IsTrue(Space.TryReadRange(MemoryAddress.Zero, []));
        Assert.IsTrue(Space.TryWriteRange(MemoryAddress.Zero, []));
    }
}
