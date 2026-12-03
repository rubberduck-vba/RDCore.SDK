using System.Collections.Immutable;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Semantics;

namespace RDCore.SDK.Model.Symbols;

/// <summary>
/// The declared type of a declaration as code writes it: <c>As Long</c> after a variable's name, an array's bounds and element type
/// <c>(1 To 3, 1 To 3) As GridState</c>, a fixed-length string's length <c>As String * 10</c>, and a function's array result <c>As Long()</c>.
/// </summary>
/// <remarks>
/// An array type (<see cref="VBArrayType"/>) is named <c>Array</c>, which no declaration writes. A declaration writes an array as its element type, with the
/// bounds of each dimension after the name it declares (<strong>MS-VBAL §5.2.3.1.3</strong>), empty for a resizable array and for an array parameter
/// (<strong>§5.3.1.5</strong>), and a function or a property writes its array result as its element type followed by <c>()</c> (<strong>§5.3.1.4</strong>).
/// A fixed-length string type (<see cref="VBFixedStringType"/>) is named <c>String</c>, as every string type is: a declaration writes its length after it
/// (<strong>MS-VBAL §5.2.3.1.4</strong>).
/// </remarks>
public static class AsClauses
{
    /// <summary>
    /// What a declaration writes after the name of what it declares: <c>As Long</c>, <c>(1 To 3) As GridState</c>, <c>() As Long</c>.
    /// </summary>
    /// <param name="symbol">A variable, a constant, a field of a user-defined type or a parameter.</param>
    /// <returns>
    /// The text, with a leading space when it is an <c>As</c> clause alone; empty for a symbol that has no type, or whose type is not known. The bounds of a
    /// fixed-size array are those the declaration writes (<see cref="SymbolProperties.ArrayBounds"/>).
    /// </returns>
    public static string Of(Symbol symbol)
        => symbol is ITypedSymbol { ResolvedType: { } type } && type is not VBUnknownType
            ? OfDeclarator(type, symbol.TryGetProperty(SymbolProperties.ArrayBounds, out var bounds) ? bounds : default)
            : string.Empty;

    /// <summary>
    /// What a declaration of a type writes after the name of what it declares.
    /// </summary>
    /// <param name="type">The declared type.</param>
    /// <param name="bounds">
    /// The bounds of each dimension of a fixed-size array, outermost first, as the declaration writes them; none for any other type. A bound read without its
    /// text (<see cref="ArrayDimensionBound.UpperBound"/> empty) is written <c>…</c>.
    /// </param>
    /// <returns>
    /// <c> As Long</c> for a type that is not an array, <c> As String * 10</c> for a fixed-length string. For an array, its dimensions and its element
    /// type: <c>(1 To 3, 5) As GridState</c>, and <c>() As Long</c> for one with no bounds; <c>()</c> alone when its element type is not known.
    /// </returns>
    public static string OfDeclarator(VBType type, ImmutableArray<ArrayDimensionBound> bounds = default)
    {
        if (type is not VBArrayType array)
        {
            return $" As {TypeSpecOf(type)}";
        }

        var dimensions = bounds.IsDefaultOrEmpty ? string.Empty : string.Join(", ", bounds.Select(DimensionOf));
        return array.ItemType is VBUnknownType ? $"({dimensions})" : $"({dimensions}) As {TypeSpecOf(array.ItemType)}";
    }

    /// <summary>
    /// What a function or a property writes after its parameters for the type of its result: <c>As Long</c>, and <c>As Long()</c> for an array, as
    /// <see cref="DeclaredTypeKinds.Written"/> writes the name a declared type travels with (<see cref="DeclaredTypeKinds.NameOf"/>).
    /// </summary>
    /// <param name="type">The type of the result.</param>
    /// <returns>The text, with a leading space; empty for an array whose element type is not known.</returns>
    public static string OfResult(VBType type) => type is VBArrayType { ItemType: VBUnknownType }
        ? string.Empty
        : $" As {DeclaredTypeKinds.Written(DeclaredTypeKinds.NameOf(type)!, type is VBArrayType)}";

    // a type-spec as written (MS-VBAL §5.2.3.1.4): a fixed-length-string-spec, String * 10, or the name of the type (DeclaredTypeKinds.NameOf).
    private static string TypeSpecOf(VBType type)
        => type is VBFixedStringType fixedLength ? $"{VBTypeNames.VBString} * {fixedLength.Length}" : DeclaredTypeKinds.NameOf(type)!;

    // a dim-spec as written (MS-VBAL §5.2.3.1.3): [<lower-bound> To] <upper-bound>.
    private static string DimensionOf(ArrayDimensionBound bound) => bound switch
    {
        { UpperBound.Length: 0 } => "…",
        { LowerBound: { Length: > 0 } lower } => $"{lower} To {bound.UpperBound}",
        _ => bound.UpperBound,
    };
}
