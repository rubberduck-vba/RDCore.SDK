using RDCore.SDK.Runtime.Shared;

namespace RDCore.SDK.Runtime.Abstract.Execution;

/// <summary>
/// The memory a session's addresses point into, read and written a range of bytes at a time: what native code, or code that copies memory as native code
/// does, sees at an address the session gave.
/// </summary>
/// <remarks>
/// <para>
/// A session whose native calls run in the process gives addresses of the process's own memory (<see cref="ProcessAddressSpace"/>). Any other session gives
/// addresses of its own memory space, which its runtime implements over what it binds at each address; there, writing a range changes the values whose
/// bytes it covers, so that code that copies memory (a native <c>CopyMemory</c>, say) changes the variables it copies to.
/// </para>
/// <para>
/// Addresses are <see cref="MemoryAddress"/> values and lengths are counts of bytes. A range need not start at the start of a variable or an allocation,
/// nor stop at its end.
/// </para>
/// </remarks>
public interface ISessionAddressSpace
{
    /// <summary>
    /// Copies the bytes from <paramref name="address"/> on, as many as <paramref name="destination"/> holds, into <paramref name="destination"/>.
    /// </summary>
    /// <param name="address">The address of the first byte to read.</param>
    /// <param name="destination">Where the bytes are copied to; its length, in bytes, is the length of the range.</param>
    /// <returns><see langword="false"/> when the space cannot read the whole range, in which case what <paramref name="destination"/> holds is
    /// unspecified.</returns>
    bool TryReadRange(MemoryAddress address, Span<byte> destination);

    /// <summary>
    /// Copies <paramref name="source"/> to the bytes from <paramref name="address"/> on.
    /// </summary>
    /// <param name="address">The address of the first byte to write.</param>
    /// <param name="source">The bytes to write; its length, in bytes, is the length of the range.</param>
    /// <returns><see langword="false"/> when the space cannot write the whole range, in which case it writes none of it.</returns>
    bool TryWriteRange(MemoryAddress address, ReadOnlySpan<byte> source);
}
