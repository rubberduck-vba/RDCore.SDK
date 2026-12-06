using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Runtime.Abstract.Execution;

namespace RDCore.SDK.Model.Values.Bindings;

/// <summary>
/// Represents a handle to an internally addressed, writable <see cref="IRuntimeValue"/>.
/// </summary>
/// <remarks>
/// A <c>String</c> written with <see cref="StoreText"/> is held as its text, and the <see cref="IRuntimeValue"/> that holds it is made the first time
/// <see cref="Value"/> is read after the write. That value is the <c>String</c>'s identity: the same object at each read until the next write, and another
/// after it, as <strong>MS-VBA</strong> makes one <c>BSTR</c> per assignment. A write that nothing reads as a value makes none.
/// </remarks>
public record class ValueBindingHandle : IKnowledgeBinding
{
    // null while the handle holds a text written by StoreText whose value is not made yet.
    private IRuntimeValue? _value;
    private string? _text;
    private bool _isKnown = true;

    public ValueBindingHandle(IRuntimeValue value)
    {
        _value = value;
    }

    /// <summary>
    /// The value held: for a text written by <see cref="StoreText"/>, the <see cref="VBRuntimeValue{T}"/> of <see cref="string"/> that holds it, made at
    /// the first read after the write and the same object at every read until the next.
    /// </summary>
    public IRuntimeValue Value => _value ??= new VBRuntimeValue<string>(_text!);

    /// <inheritdoc/>
    public bool IsKnown => _isKnown;

    public BindingCapabilities BindingCapabilities => BindingCapabilities.GetValue | BindingCapabilities.SetValue;

    public IRuntimeValue GetValue(IRuntimeSymbolResolver resolver) => Value;

    /// <summary>
    /// Stores <paramref name="text"/>, a known <c>String</c>, as its text: the value that holds it is made only when <see cref="Value"/> is read (MS-VBAL
    /// §5.4.3.8). The <c>String</c> stored is one of its own, whose identity is another than the one the handle held, as <see cref="Store"/> makes it.
    /// </summary>
    /// <param name="text">The text; <see langword="null"/> for <c>vbNullString</c>.</param>
    public void StoreText(string? text)
    {
        _value = null;
        _text = text;
        _isKnown = true;
    }

    /// <summary>
    /// The text the handle holds, without making the value that holds it: one written by <see cref="StoreText"/>, or the one a
    /// <see cref="VBRuntimeValue{T}"/> of <see cref="string"/> holds.
    /// </summary>
    /// <param name="text">The text; <see langword="null"/> for <c>vbNullString</c>, and when the handle holds no such text.</param>
    /// <returns>Whether the handle holds a text written by <see cref="StoreText"/> or a <see cref="VBRuntimeValue{T}"/> of <see cref="string"/>; a
    /// <c>String</c> held as bytes (<see cref="VBRuntimeByteStringValue"/>) and any value of another type is not one.</returns>
    public bool TryGetText(out string? text)
    {
        switch (_value)
        {
            case null:
                text = _text;
                return true;
            case VBRuntimeValue<string> held:
                text = held.StoredValue;
                return true;
            default:
                text = null;
                return false;
        }
    }

    /// <summary>
    /// Whether <paramref name="other"/> is a handle of the same kind that holds an equal value and is as known: a text written by <see cref="StoreText"/>
    /// is equal to a <see cref="VBRuntimeValue{T}"/> of <see cref="string"/> that holds the same text, whether or not its value is made.
    /// </summary>
    /// <param name="other">The handle to compare with.</param>
    /// <returns><see langword="true"/> when the two hold equal values.</returns>
    public virtual bool Equals(ValueBindingHandle? other)
        => ReferenceEquals(this, other)
            || other is not null && EqualityContract == other.EqualityContract && _isKnown == other._isKnown
                && (_value is null ? other.Holds(_text)
                    : other._value is null ? Holds(other._text)
                    : EqualityComparer<IRuntimeValue>.Default.Equals(_value, other._value));

    /// <inheritdoc/>
    // the hash of a VBRuntimeValue<string> is its text's, so a text whose value is not made yet hashes as the value made of it will.
    public override int GetHashCode()
        => HashCode.Combine(EqualityContract, _isKnown,
            _value is null ? EqualityComparer<string>.Default.GetHashCode(_text!) : EqualityComparer<IRuntimeValue>.Default.GetHashCode(_value));

    // whether the handle holds text, as a VBRuntimeValue<string> that holds it is equal to one that holds the same text.
    private bool Holds(string? text) => TryGetText(out var held) && string.Equals(held, text, StringComparison.Ordinal);

    /// <remarks>
    /// Stores a value that is known: a write that may be of one that is not says so with <see cref="Store"/>.
    /// </remarks>
    /// <param name="resolver">Unused: the value is held by the handle.</param>
    /// <param name="value">The value to store.</param>
    public void SetValue(IRuntimeSymbolResolver resolver, IRuntimeValue value) => Store(value, isKnown: true);

    /// <inheritdoc/>
    /// <remarks>
    /// A <c>String</c> stored where it already is, <c>s = s</c>, is stored as a copy: a <c>String</c> assigned to a variable is one of its own, whose
    /// characters are elsewhere than the ones it held (<strong>MS-VBA</strong> makes another <c>BSTR</c> for any assignment, recorded in Excel), and what holds
    /// a <c>String</c> is told from what holds another by the very value.
    /// </remarks>
    public void Store(IRuntimeValue value, bool isKnown)
    {
        // vbNullString has no characters to be elsewhere: it is stored as it is.
        _value = ReferenceEquals(value, _value) && value is IRuntimeValue<string> { BoxedValue: not null }
            ? VBRuntimeByteStringValue.FromBytes(VBRuntimeByteStringValue.BytesOf(value))
            : value;
        _text = null;
        _isKnown = isKnown;
    }

    /// <inheritdoc/>
    public void Forget() => _isKnown = false;

    public IRuntimeValue Invoke(IRuntimeSymbolResolver resolver, IRuntimeValue[] args) => throw new NotSupportedException();
}
