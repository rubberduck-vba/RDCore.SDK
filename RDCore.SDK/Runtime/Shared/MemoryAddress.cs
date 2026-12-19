namespace RDCore.SDK.Runtime.Shared;

/// <summary>
/// Represents an address in program/session memory.
/// </summary>
/// <remarks>
/// <para>
/// An address is a 64-bit integer, the same pointer-sized width as a <c>LongPtr</c> in a 64-bit session, whatever the width of <c>LongPtr</c> in the
/// session that holds it. It is wide enough for an address of the process's own memory on every platform as well as for one of a session's memory space.
/// Offsets and distances between addresses are counted in bytes.
/// </para>
/// <para>
/// <see cref="Value"/> is a <see cref="long"/>. An <see cref="int"/> widens to a <see cref="long"/> where the constructor or an offset operator takes one,
/// and nothing converts an address, or its <see cref="Value"/>, back to an <see cref="int"/>: code that needs an <see cref="int"/>, such as the offset
/// of an address inside one allocation, casts it where it knows the value fits.
/// </para>
/// </remarks>
/// <param name="Value">The address as a signed 64-bit integer: the position of a byte in the memory the address belongs to.</param>
public record struct MemoryAddress(long Value)
{
    /// <summary>
    /// The address 0, which no allocation has.
    /// </summary>
    public static MemoryAddress Zero => new();

    /// <summary>
    /// The address <paramref name="offset"/> bytes after <paramref name="address"/>.
    /// </summary>
    /// <param name="address">The address to start from.</param>
    /// <param name="offset">How many bytes to move; a negative offset moves before <paramref name="address"/>.</param>
    /// <returns>The address that far from <paramref name="address"/>, wrapping around at the 64-bit limits.</returns>
    public static MemoryAddress operator +(MemoryAddress address, long offset) => new(address.Value + offset);

    /// <summary>
    /// The address <paramref name="offset"/> bytes before <paramref name="address"/>.
    /// </summary>
    /// <param name="address">The address to start from.</param>
    /// <param name="offset">How many bytes to move; a negative offset moves after <paramref name="address"/>.</param>
    /// <returns>The address that far from <paramref name="address"/>, wrapping around at the 64-bit limits.</returns>
    public static MemoryAddress operator -(MemoryAddress address, long offset) => new(address.Value - offset);

    /// <summary>
    /// The address in hexadecimal, without a prefix: a negative address as its 64-bit two's complement.
    /// </summary>
    /// <returns>The hexadecimal digits of <see cref="Value"/>.</returns>
    public override readonly string ToString() => Value.ToString("X");
}
