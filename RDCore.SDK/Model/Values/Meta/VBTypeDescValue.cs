using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Model.Types.Meta;
using RDCore.SDK.Model.Values.Abstract;

namespace RDCore.SDK.Model.Values.Meta;

/// <summary>
/// Describes a specified <see cref="VBType"/> for a specified symbol.
/// </summary>
/// <param name="Target">The described type.</param>
public record class VBTypeDescValue(VBType Target) : VBTypedValue(VBTypeDesc.TypeInfo)
{
    private static readonly Lazy<VBTypeDescValue> _defaultValue = new(() => new(VBVoidType.TypeInfo), LazyThreadSafetyMode.PublicationOnly);
    /// <summary>
    /// Gets a <c>VBTypeDescValue</c> describing a <c>VBUnknownType</c>.
    /// </summary>
    public static VBTypedValue DefaultValue => _defaultValue.Value;

    public override int Size => sizeof(int);
}
