using RDCore.SDK.Model.Types.Abstract;

namespace RDCore.SDK.Semantics;

/// <summary>
/// A declared type as a fact reports it where its name alone does not say enough: the name of an array's type is <c>Array</c>, whatever its elements are.
/// </summary>
/// <param name="Name">
/// The name of the type, or of its elements' type for an array (<see cref="DeclaredTypeKinds.NameOf"/>); <see langword="null"/> when not known.
/// </param>
/// <param name="IsArray">Whether the type is an array; <see langword="null"/> when not known, which is never "no".</param>
/// <param name="IsLongPtr">
/// Whether the type, or its elements' type for an array, is <c>LongPtr</c> (<see cref="DeclaredTypeKinds.IsLongPtr"/>, <strong>MS-VBAL §2.2</strong>);
/// <see langword="null"/> when not known, which is never "no".
/// </param>
public sealed record class DeclaredTypeFact(string? Name, bool? IsArray, bool? IsLongPtr)
{
    /// <summary>
    /// The fact of a declared type.
    /// </summary>
    /// <param name="type">The declared type of a declaration or of an expression.</param>
    /// <returns>
    /// The fact. Nothing is known of no type, of a type that did not resolve, and of a type no value has (<see cref="DeclaredTypeKinds.Of"/>); an array whose
    /// elements' type did not resolve is known to be an array.
    /// </returns>
    public static DeclaredTypeFact Of(VBType? type)
    {
        var (kind, isArray) = DeclaredTypeKinds.Of(type);
        return new(kind is null ? null : DeclaredTypeKinds.NameOf(type), kind is null && !isArray ? null : isArray, DeclaredTypeKinds.IsLongPtr(type));
    }
}
