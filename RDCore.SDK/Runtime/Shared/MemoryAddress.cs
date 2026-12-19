namespace RDCore.SDK.Runtime.Shared;

/// <summary>
/// Represents an address in program/session memory.
/// </summary>
/// <remarks>
/// An address is 64 bits wide, so that it holds an address of the process's own memory on every platform as well as one of a session's memory space. An
/// <see cref="int"/> converts to it implicitly where a constructor or an offset takes a <see cref="long"/>; nothing converts it back to an
/// <see cref="int"/> implicitly.
/// </remarks>
/// <param name="Value">The address value.</param>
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
