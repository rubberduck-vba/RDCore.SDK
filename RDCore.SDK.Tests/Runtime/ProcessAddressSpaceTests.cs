using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;
using System.Runtime.InteropServices;

namespace RDCore.Tests.Runtime;

/// <summary>
/// The process's address space reads and writes a range of its own memory at its raw address, any range but one at the null address.
/// </summary>
[TestClass]
public sealed unsafe partial class ProcessAddressSpaceTests
{
    private static readonly ISessionAddressSpace Space = ProcessAddressSpace.Instance;

    [TestMethod]
    public void AMappedRead_OfAReadableRange_CopiesItsBytes()
    {
        var buffer = (byte*)NativeMemory.Alloc(16);
        try
        {
            for (var i = 0; i < 16; i++)
            {
                buffer[i] = (byte)(i + 1);
            }

            Span<byte> read = stackalloc byte[5];
            Assert.IsTrue(ProcessAddressSpace.Instance.TryReadMappedRange(new MemoryAddress((nint)buffer) + 3, read));
            CollectionAssert.AreEqual(new byte[] { 4, 5, 6, 7, 8 }, read.ToArray());
        }
        finally
        {
            NativeMemory.Free(buffer);
        }
    }

    [TestMethod]
    public void AMappedRead_OfTheNullAddressIsFalse_ButOfAnEmptyRangeIsTrue()
    {
        Span<byte> read = stackalloc byte[1];

        Assert.IsFalse(ProcessAddressSpace.Instance.TryReadMappedRange(MemoryAddress.Zero, read));
        Assert.IsTrue(ProcessAddressSpace.Instance.TryReadMappedRange(MemoryAddress.Zero, []));
    }

    [TestMethod]
    public void AMappedRead_OfAnUnmappedAddress_IsFalse()
    {
        Span<byte> read = stackalloc byte[4];

        Assert.IsFalse(ProcessAddressSpace.Instance.TryReadMappedRange(new MemoryAddress(1), read));
    }

    [TestMethod]
    public void AMappedRead_ThatRunsIntoAnInaccessiblePage_IsFalse()
    {
        var page = Environment.SystemPageSize;
        var pages = ReadableThenInaccessiblePage(page);
        try
        {
            var lastFour = new MemoryAddress((nint)pages) + (page - 4);
            Span<byte> upToTheEdge = stackalloc byte[4];
            Span<byte> overTheEdge = stackalloc byte[5];

            Assert.IsTrue(ProcessAddressSpace.Instance.TryReadMappedRange(lastFour, upToTheEdge), "the first page is readable to its last byte");
            Assert.IsFalse(ProcessAddressSpace.Instance.TryReadMappedRange(lastFour, overTheEdge));
        }
        finally
        {
            FreePages(pages, page);
        }
    }

    // two adjacent pages of the process, the second one reserved so that nothing else can be put there, and unreadable.
    private static void* ReadableThenInaccessiblePage(int page)
    {
        if (OperatingSystem.IsWindows())
        {
            const uint Commit = 0x1000, Reserve = 0x2000, NoAccess = 0x01, ReadWrite = 0x04;
            var reserved = VirtualAlloc(null, (nuint)(2 * page), Reserve, NoAccess);
            Assert.IsTrue(reserved is not null && VirtualAlloc(reserved, (nuint)page, Commit, ReadWrite) is not null, "no pages");
            return reserved;
        }

        const int NoProtection = 0, Read = 1, Write = 2, Private = 0x02;
        var anonymous = OperatingSystem.IsMacOS() ? 0x1000 : 0x20;
        var mapped = mmap(null, (nuint)(2 * page), Read | Write, Private | anonymous, -1, 0);
        Assert.IsTrue((nint)mapped != -1 && mprotect((byte*)mapped + page, (nuint)page, NoProtection) == 0, "no pages");
        return mapped;
    }

    private static void FreePages(void* pages, int page)
    {
        if (OperatingSystem.IsWindows())
        {
            const uint Release = 0x8000;
            VirtualFree(pages, 0, Release);
        }
        else
        {
            munmap(pages, (nuint)(2 * page));
        }
    }

    [LibraryImport("kernel32")]
    private static partial void* VirtualAlloc(void* address, nuint size, uint allocationType, uint protect);

    [LibraryImport("kernel32")]
    private static partial int VirtualFree(void* address, nuint size, uint freeType);

    [LibraryImport("libc")]
    private static partial void* mmap(void* address, nuint length, int protection, int flags, int file, nint offset);

    [LibraryImport("libc")]
    private static partial int mprotect(void* address, nuint length, int protection);

    [LibraryImport("libc")]
    private static partial int munmap(void* address, nuint length);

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
