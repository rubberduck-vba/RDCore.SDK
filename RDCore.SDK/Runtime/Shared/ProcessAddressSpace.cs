using RDCore.SDK.Runtime.Abstract.Execution;

namespace RDCore.SDK.Runtime.Shared;

/// <summary>
/// The memory of the process itself, read and written at its raw addresses: the address space of a session whose native calls run in the process.
/// </summary>
/// <remarks>
/// <para>
/// <strong>This reads and writes arbitrary memory of the process.</strong> Nothing is checked but the null address and an address wider than a pointer of
/// the process: a range that is not mapped, or not writable, is read or written as native code would, which can corrupt the process's memory or end the
/// process. The caller answers for the range, as a <c>Declare</c>d procedure given an address does. A runtime hands this to a session only when it trusts
/// the session's code with the whole process, and to no other.
/// </para>
/// <para>
/// Reads and writes are not synchronized with the code that owns the memory.
/// </para>
/// </remarks>
public sealed unsafe class ProcessAddressSpace : ISessionAddressSpace
{
    private ProcessAddressSpace() { }

    /// <summary>
    /// The process's memory: there is one.
    /// </summary>
    public static ProcessAddressSpace Instance { get; } = new();

    /// <inheritdoc/>
    /// <returns><see langword="false"/> when the range is not empty and <paramref name="address"/> is <see cref="MemoryAddress.Zero"/> or does not fit
    /// a pointer of the process (a value above <see cref="int.MaxValue"/> in a 32-bit process). Otherwise <see langword="true"/>, whether the memory
    /// there is valid or not, and always for an empty range.</returns>
    public bool TryReadRange(MemoryAddress address, Span<byte> destination)
    {
        if (destination.IsEmpty)
        {
            return true;
        }

        if (!TryGetPointer(address, out var pointer))
        {
            return false;
        }

        new ReadOnlySpan<byte>(pointer, destination.Length).CopyTo(destination);
        return true;
    }

    /// <inheritdoc/>
    /// <returns><see langword="false"/> when the range is not empty and <paramref name="address"/> is <see cref="MemoryAddress.Zero"/> or does not fit
    /// a pointer of the process (a value above <see cref="int.MaxValue"/> in a 32-bit process). Otherwise <see langword="true"/>, whether the memory
    /// there is valid or not, and always for an empty range.</returns>
    public bool TryWriteRange(MemoryAddress address, ReadOnlySpan<byte> source)
    {
        if (source.IsEmpty)
        {
            return true;
        }

        if (!TryGetPointer(address, out var pointer))
        {
            return false;
        }

        source.CopyTo(new Span<byte>(pointer, source.Length));
        return true;
    }

    // the pointer an address is in the process: none for the null address, or for one wider than a pointer of the process (a 32-bit process).
    internal static bool TryGetPointer(MemoryAddress address, out void* pointer)
    {
        var value = (nint)address.Value;
        pointer = value == address.Value ? (void*)value : null;
        return pointer is not null;
    }
}
