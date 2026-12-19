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
/// writes: a scalar that <c>VarPtr</c> is taken of, or a <c>ByRef</c> parameter of a procedure that native code calls through <c>AddressOf</c>, which is
/// given the address of the caller's variable (<em>Native addresses and callbacks</em> design note, §3 "Cells" and §5).
/// </para>
/// <para>
/// Each read decodes the bytes at the address, so the cell reads what native code wrote there since. The cell neither allocates nor frees the memory: its
/// owner keeps the address valid and writable, for <see cref="RecordShape.WidthOf"/> the encoding's bytes, for as long as the cell is used. An address that
/// is not is read and written as native code would, which can end the process.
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
    /// <param name="address">The address of the value's first byte, in the process's memory.</param>
    /// <param name="encoding">How the value is encoded: <see cref="RecordFieldEncoding.Int64"/> for a 64-bit <c>LongPtr</c>,
    /// <see cref="RecordFieldEncoding.Double"/> for a <c>Date</c>.</param>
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
    /// Whether the value is known is the cell's own: native code that writes the bytes makes nothing known or not.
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
