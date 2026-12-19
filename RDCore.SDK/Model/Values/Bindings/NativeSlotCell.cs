using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;

namespace RDCore.SDK.Model.Values.Bindings;

/// <summary>
/// The cell of a variable of a fixed-width intrinsic type whose value lives in native memory: the bytes at an address of the process, which reading the
/// cell decodes and writing it encodes, as <see cref="BlockBytesCell"/> does for the bytes of a <see cref="ValueBlock"/>.
/// </summary>
/// <remarks>
/// <para>
/// A runtime whose session gives addresses that native code uses binds a variable to one when its value has to be at an address native code reads and
/// writes: a scalar that <c>VarPtr</c> is taken of, or a <c>ByRef</c> parameter of a procedure that native code calls through <c>AddressOf</c>. Such a
/// parameter is bound to the address of the caller's variable, so that a write by the procedure is a write of the caller's variable, and a write by native
/// code is read by the procedure.
/// </para>
/// <para>
/// Each read decodes the bytes at the address, so the cell reads what native code wrote there since. The cell neither allocates nor frees the memory: its
/// owner keeps the address valid and writable for <see cref="RecordShape.WidthOf"/> of the encoding bytes (1, 2, 4 or 8), for as long as the cell is used.
/// <strong>The cell reads and writes the process's own memory through a raw pointer</strong>, with the checks of <see cref="ProcessAddressSpace"/>: an
/// address that is not valid and writable is read and written as native code would, which can corrupt memory or end the process. A runtime creates one
/// only for a session it trusts with the process's memory.
/// </para>
/// <para>
/// The cell is not thread-safe: reads and writes of one cell, and of the bytes at its address, are the caller's to order.
/// </para>
/// </remarks>
public sealed unsafe class NativeSlotCell : IKnowledgeBinding
{
    private readonly void* _pointer;
    private readonly RecordFieldEncoding _encoding;
    private readonly int _width;
    private bool _isKnown = true;

    /// <summary>
    /// A cell of the value encoded as <paramref name="encoding"/> at <paramref name="address"/>.
    /// </summary>
    /// <param name="address">The address of the value's first byte, in the process's memory. The cell does not check that the memory at it is mapped
    /// or writable.</param>
    /// <param name="encoding">How the value is encoded, which gives its width in bytes: <see cref="RecordFieldEncoding.Int64"/> for a <c>LongLong</c> or
    /// a 64-bit <c>LongPtr</c>, <see cref="RecordFieldEncoding.Double"/> for a <c>Double</c> or a <c>Date</c>, <see cref="RecordFieldEncoding.Boolean"/>
    /// for a <c>Boolean</c> (two bytes, 0 or -1).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="encoding"/> is <see cref="RecordFieldEncoding.None"/>, or
    /// <paramref name="address"/> is <see cref="MemoryAddress.Zero"/> or does not fit a pointer of the process.</exception>
    public NativeSlotCell(MemoryAddress address, RecordFieldEncoding encoding)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(encoding, RecordFieldEncoding.None);
        if (!ProcessAddressSpace.TryGetPointer(address, out var pointer))
        {
            throw new ArgumentOutOfRangeException(nameof(address));
        }

        Address = address;
        _pointer = pointer;
        _encoding = encoding;
        _width = RecordShape.WidthOf(encoding);
    }

    /// <summary>
    /// The address of the value's first byte, in the process's memory: what <c>VarPtr</c> of the variable gives.
    /// </summary>
    public MemoryAddress Address { get; }

    private Span<byte> Bytes => new(_pointer, _width);

    /// <inheritdoc/>
    /// <remarks>
    /// The value the bytes at <see cref="Address"/> encode now: a <c>Boolean</c> as a <see cref="VBRuntimeBooleanValue"/>, a <c>Date</c> as its serial.
    /// </remarks>
    public IRuntimeValue Value => BlockBytesCell.Decode(Bytes, _encoding);

    /// <inheritdoc/>
    /// <remarks>
    /// Whether the value is known is the cell's own state: <see langword="true"/> when the cell is made, then as the last <see cref="Store"/> or
    /// <see cref="Forget"/> left it. A write of the bytes by native code does not change it.
    /// </remarks>
    public bool IsKnown => _isKnown;

    /// <inheritdoc/>
    public BindingCapabilities BindingCapabilities => BindingCapabilities.GetValue | BindingCapabilities.SetValue;

    /// <inheritdoc/>
    public IRuntimeValue GetValue(IRuntimeSymbolResolver resolver) => Value;

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is not a runtime value of the cell's encoding.</exception>
    public void SetValue(IRuntimeSymbolResolver resolver, IRuntimeValue value) => Store(value, isKnown: true);

    /// <inheritdoc/>
    /// <remarks>
    /// Encodes <paramref name="value"/> in the bytes at <see cref="Address"/>, where native code reads it.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is not a runtime value of the cell's encoding.</exception>
    public void Store(IRuntimeValue value, bool isKnown)
    {
        BlockBytesCell.Encode(value, Bytes, _encoding);
        _isKnown = isKnown;
    }

    /// <inheritdoc/>
    public void Forget() => _isKnown = false;

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">Always: a value of a fixed-width intrinsic type is not callable.</exception>
    public IRuntimeValue Invoke(IRuntimeSymbolResolver resolver, IRuntimeValue[] args) => throw new NotSupportedException();
}
