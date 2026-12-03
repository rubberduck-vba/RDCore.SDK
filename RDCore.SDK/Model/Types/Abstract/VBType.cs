using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Bindings;
using System.Text;

namespace RDCore.SDK.Model.Types.Abstract;

/// <summary>
/// A base abstract class representing any representable data type.
/// </summary>
public abstract record class VBType
{
    /// <summary>
    /// Creates a data type.
    /// </summary>
    /// <param name="name">The symbolic name of the type, as it is used in code.</param>
    /// <param name="isHidden"><see langword="true"/> for a type with no specified semantics (an internal type).</param>
    protected VBType(string name, bool isHidden = false)
    {
        Name = name;
        IsHidden = isHidden;
    }

    /// <summary>
    /// The symbolic name of the type, as it is used in code.
    /// </summary>
    /// <remarks>
    /// For module types, this value is determined by a <c>VB_Name</c> attribute.
    /// </remarks>
    public string Name { get; init; }

    /// <summary>
    /// <c>true</c> for any implementation that has no specified semantics (internal types).
    /// </summary>
    /// <remarks>
    /// These types are semantically hidden from user code, but still discoverable in the program memory space if they're allocated.
    /// </remarks>
    public bool IsHidden { get; init; }

    /// <summary>
    /// Gets the default value for this data type.
    /// </summary>
    /// <remarks>
    /// ⚠️ <strong>Derived types must</strong> back the implementation of this property with a thread-safe <c>private static readonly Lazy&lt;T&gt;</c>. 
    /// Failure to do so would lock up the static context initialization of the <c>StaticSymbol</c> symbols.
    /// </remarks>
    public abstract VBTypedValue DefaultValue { get; }

    /// <summary>
    /// Creates a value of this type bound to <paramref name="handle"/>.
    /// </summary>
    /// <remarks>
    /// The base implementation throws: only types that can hold a runtime value override this
    /// (matches the intent of the removed <c>VBTypedValueFactory.CreateValue(VBType)</c> switch,
    /// which returned <c>null</c> for the rest).
    /// </remarks>
    public virtual VBTypedValue CreateValue(IBindingHandle handle)
        => throw new NotSupportedException($"A value of type '{Name}' cannot be constructed from a binding handle.");

    /// <summary>
    /// Creates a value of this type that is not known (<see cref="VBTypedValue.IsIndeterminate"/>), and which assumes this type's
    /// <see cref="DefaultValue"/>.
    /// </summary>
    /// <remarks>
    /// What an analysis knows of a value that is not a constant is its declared type: the value is indeterminate, and assumes a value of that type
    /// so that the semantics that evaluate it can. A <c>Variant</c>'s subtype is not known either (<see cref="VBTypedValue.AsAssumed"/>).
    /// </remarks>
    public VBTypedValue CreateIndeterminateValue() => DefaultValue.AsAssumed();

    /// <summary>
    /// Prints this <c>VBType</c>'s members for <see cref="object.ToString"/>.
    /// </summary>
    /// <remarks>
    /// Deliberately omits <see cref="DefaultValue"/>: every <c>VBTypedValue</c> carries its own
    /// <c>TypeInfo</c> pointing back at the <c>VBType</c> that produced it, so printing
    /// <c>DefaultValue</c> here and letting the compiler-generated <c>ToString</c> take its usual
    /// course would recurse between the two <c>PrintMembers</c> implementations forever.
    /// </remarks>
    protected virtual bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Name = ").Append(Name);
        builder.Append(", IsHidden = ").Append(IsHidden);
        return true;
    }
}
