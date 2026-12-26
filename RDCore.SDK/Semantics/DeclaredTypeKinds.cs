using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;

namespace RDCore.SDK.Semantics;

/// <summary>
/// The <see cref="DeclaredTypeKind"/> of a declared type.
/// </summary>
public static class DeclaredTypeKinds
{
    /// <summary>
    /// The kind of a declared type, and whether it is an array: for an array, the kind of its elements' type (<strong>MS-VBAL §2.1</strong>).
    /// </summary>
    /// <param name="type">The declared type of a declaration or of an expression.</param>
    /// <returns>
    /// The kind, and whether the type is an array. The kind is <see langword="null"/> for no type, the unknown type, and a type no value has: that of a
    /// module or a project named as a qualifier, or of a call of a <c>Sub</c>. The <c>Empty</c> and <c>Null</c> literals are
    /// <see cref="DeclaredTypeKind.Variant"/>, their declared type (<strong>MS-VBAL §3.3.5.2</strong>).
    /// </returns>
    public static (DeclaredTypeKind? Kind, bool IsArray) Of(VBType? type) => type switch
    {
        VBArrayType array => (Of(array.ItemType).Kind, true),
        null or VBUnknownType or VBStdModuleType => (null, false),
        VBVariantType or VBEmptyType or VBNullType => (DeclaredTypeKind.Variant, false),
        VBClassType => (DeclaredTypeKind.Class, false),
        VBObjectType => (DeclaredTypeKind.Object, false),
        VBUserDefinedType => (DeclaredTypeKind.UserDefinedType, false),
        VBEnumType => (DeclaredTypeKind.Enum, false),
        VBIntrinsicType => (DeclaredTypeKind.Intrinsic, false),
        _ => (null, false),
    };

    /// <summary>
    /// Whether a declared type, or the type of an array's elements, is declared <c>LongPtr</c> (<strong>MS-VBAL §2.2</strong>): an alias of
    /// <c>LongLong</c> in a 64-bit environment and of <c>Long</c> in a 32-bit one.
    /// </summary>
    /// <remarks>
    /// The <c>IsLongPtr</c> members of the facts are this answer. <see cref="VBType.IsLongPtr"/> says how <c>LongPtr</c> compares with the type it stands
    /// for, and <see cref="ModuleSemanticModel.Is64Bit"/> which of the two that is.
    /// </remarks>
    /// <param name="type">The declared type of a declaration or of an expression.</param>
    /// <returns>
    /// <see langword="true"/> for <c>LongPtr</c>; <see langword="false"/> for any other type that resolved, among them an <c>Enum</c> or a class of a
    /// project that is named <c>LongPtr</c>; <see langword="null"/>, which means not known and never "no", for no type, a type that did not resolve, and
    /// a type no value has (<see cref="Of"/>).
    /// </returns>
    public static bool? IsLongPtr(VBType? type)
        => type is VBArrayType array ? IsLongPtr(array.ItemType)
            : Of(type).Kind is null ? null
            : type!.IsLongPtr;

    /// <summary>
    /// Whether a declared type is a fixed-size array, declared with bounds, as opposed to a resizable one, declared with an empty list of them
    /// (<strong>MS-VBAL §5.2.3.1.3</strong>).
    /// </summary>
    /// <param name="type">The declared type of a declaration or of an expression.</param>
    /// <returns><see langword="true"/> for a fixed-size array; <see langword="false"/> for a resizable array and for a type that is not an array.</returns>
    public static bool IsFixedSize(VBType? type) => type is VBFixedSizeArrayType;

    /// <summary>
    /// The name a declared type travels with, beside its kind (<see cref="Of"/>): for an array, the name of its elements' type, as <c>As</c> names it in
    /// the declaration (<strong>MS-VBAL §5.2.3.1.3</strong>); whether it is an array travels apart.
    /// </summary>
    /// <param name="type">The declared type of a declaration or of an expression.</param>
    /// <returns>The name of the type, or of its elements' type for an array; <see langword="null"/> for no type.</returns>
    public static string? NameOf(VBType? type) => (type is VBArrayType array ? array.ItemType : type)?.Name;

    /// <summary>
    /// The library that declares the class a declared type names, or its elements' type for an array: <c>Scripting</c> for a <c>Dictionary</c>. For a
    /// class of a referenced project, the name of that project.
    /// </summary>
    /// <param name="type">The declared type of a declaration or of an expression.</param>
    /// <returns>
    /// The name of the library or of the referenced project; <see langword="null"/> for a class of the project itself, for a type that is not a class, for
    /// one that did not resolve, and for no type.
    /// </returns>
    public static string? LibraryOf(VBType? type)
        => type is VBArrayType array ? LibraryOf(array.ItemType)
            : type is VBClassType { Symbol: var classModule } && classModule.GetProperty(SymbolProperties.Library) is { Length: > 0 } library ? library
            : null;

    /// <summary>
    /// A declared type that travels as a name and whether it is an array, written as the <c>As</c> clause of a function's result writes it: <c>Long()</c>
    /// for an array of <c>Long</c> (<strong>MS-VBAL §5.3.1.4</strong>). A signature writes a function's result with it
    /// (<see cref="RDCore.SDK.Model.Symbols.AsClauses.OfResult"/>).
    /// </summary>
    /// <param name="name">The name of the type, or of its elements' type for an array (<see cref="NameOf"/>).</param>
    /// <param name="isArray">Whether it is an array.</param>
    /// <returns>The name, followed by <c>()</c> for an array.</returns>
    public static string Written(string name, bool isArray) => isArray ? $"{name}()" : name;
}
