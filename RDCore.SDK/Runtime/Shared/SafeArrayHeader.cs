using System.Collections.Immutable;

namespace RDCore.SDK.Runtime.Shared;

/// <summary>
/// The fixed part of a <c>SAFEARRAY</c> descriptor, as <see cref="SafeArrayLayout"/> reads and writes it: how many dimensions, which features, how wide an
/// element is, how many locks, where the elements are, and each dimension's count and lower bound.
/// </summary>
/// <remarks>
/// <para>
/// The bounds are in <strong>memory order</strong>: a <c>SAFEARRAY</c> lists the <em>rightmost</em> dimension of the array first (its
/// <c>rgsabound[0]</c>), so <c>Bounds[0]</c> is the last subscript of a VB declaration such as <c>Dim a(1 To 2, 3 To 7)</c>, which is the <c>3 To 7</c> one,
/// and <c>Bounds[^1]</c> is the first. Code that has the dimensions in VB's order reverses them on the way in and out.
/// </para>
/// <para>
/// Two headers are equal only when their <see cref="Bounds"/> are the same array instance, which is how <see cref="ImmutableArray{T}"/> compares; compare
/// the bounds element by element where two headers read from different bytes have to be compared.
/// </para>
/// </remarks>
/// <param name="Dims">How many dimensions the descriptor has (<c>cDims</c>, 16 bits); 1 or more.</param>
/// <param name="Features">
/// The <c>FADF_*</c> flags (<c>fFeatures</c>, 16 bits), as the <c>SafeArrayLayout.Fadf*</c> constants name them; bits that have no constant are kept as they are.
/// </param>
/// <param name="ElementSize">How many bytes an element is (<c>cbElements</c>).</param>
/// <param name="Locks">How many times the array is locked (<c>cLocks</c>).</param>
/// <param name="Data">
/// Where the elements are (<c>pvData</c>); <see cref="MemoryAddress.Zero"/> for an array that has none.
/// <see cref="SafeArrayLayout.TryRead"/> returns a negative address for an 8-byte <c>pvData</c> with its high bit set, and <see cref="SafeArrayLayout.Write"/>
/// accepts only addresses of 0 or more (up to <see cref="uint.MaxValue"/> with 4-byte pointers).
/// </param>
/// <param name="Bounds">
/// Each dimension's number of elements (<c>cElements</c>) and lower bound (<c>lLbound</c>), in memory order (the rightmost dimension of the array first);
/// <see cref="Dims"/> items.
/// </param>
public readonly record struct SafeArrayHeader(
    short Dims,
    short Features,
    int ElementSize,
    int Locks,
    MemoryAddress Data,
    ImmutableArray<(int Count, int LowerBound)> Bounds);
