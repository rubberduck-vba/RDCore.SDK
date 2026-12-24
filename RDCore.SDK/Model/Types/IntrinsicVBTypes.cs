using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Intrinsic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace RDCore.SDK.Model.Types;

/// <summary>
/// The MS-VBAL 3.3.2 reserved data-type names and 3.3.1 type-declaration characters, each mapped to
/// its singleton <see cref="VBType"/>. This is the intrinsic-only fallback every component shares
/// when binding a declared type from a bare name without a project or library resolver: the
/// language server's AST symbol provider and the environment host's <c>rdcore/host/symbols/define</c>
/// handler resolve intrinsics identically from here, so a type that is <c>VBUnknownType</c> on one
/// side is <c>VBUnknownType</c> on the other.
/// </summary>
/// <remarks>
/// The type <c>LongPtr</c> names depends on the bitness of the environment (<c>RuntimeEnvironmentProfile.Is64Bit</c>), so <see cref="LongPtrOf"/> and
/// <see cref="TryResolve"/> are given it.
/// </remarks>
public static class IntrinsicVBTypes
{
    private static readonly ImmutableDictionary<string, VBType> _byName = new Dictionary<string, VBType>(StringComparer.OrdinalIgnoreCase)
    {
        [VBTypeNames.VBBoolean] = VBBooleanType.TypeInfo,
        [VBTypeNames.VBByte] = VBByteType.TypeInfo,
        [VBTypeNames.VBCurrency] = VBCurrencyType.TypeInfo,
        [VBTypeNames.VBDate] = VBDateType.TypeInfo,
        [VBTypeNames.VBDecimal] = VBDecimalType.TypeInfo,
        [VBTypeNames.VBDouble] = VBDoubleType.TypeInfo,
        [VBTypeNames.VBInteger] = VBIntegerType.TypeInfo,
        [VBTypeNames.VBLong] = VBLongType.TypeInfo,
        [VBTypeNames.VBLongLong] = VBLongLongType.TypeInfo,
        [VBTypeNames.VBObject] = VBObjectType.TypeInfo,
        [VBTypeNames.VBSingle] = VBSingleType.TypeInfo,
        [VBTypeNames.VBString] = VBStringType.TypeInfo,
        [VBTypeNames.VBVariant] = VBVariantType.TypeInfo,
    }.ToImmutableDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly ImmutableDictionary<string, VBType> _byTypeHint = new Dictionary<string, VBType>
    {
        ["%"] = VBIntegerType.TypeInfo,
        ["&"] = VBLongType.TypeInfo,
        ["^"] = VBLongLongType.TypeInfo,
        ["!"] = VBSingleType.TypeInfo,
        ["#"] = VBDoubleType.TypeInfo,
        ["@"] = VBCurrencyType.TypeInfo,
        ["$"] = VBStringType.TypeInfo,
    }.ToImmutableDictionary();

    /// <summary>
    /// The declared type <c>LongPtr</c> names in an environment of the given bitness: <c>LongLong</c> in a 64-bit one, <c>Long</c> in a 32-bit one
    /// (<strong>MS-VBAL §2.2</strong>).
    /// </summary>
    /// <remarks>
    /// The type is equal to the type the alias stands for: a semantic with a rule for <c>LongLong</c> or <c>Long</c> needs none for <c>LongPtr</c>.
    /// <see cref="VBType.IsLongPtr"/> tells it from that type, for tooling that reports what a declaration names.
    /// </remarks>
    /// <param name="is64Bit">Whether the environment is 64-bit.</param>
    /// <returns><see cref="VBLongLongType.LongPtr"/> or <see cref="VBLongType.LongPtr"/>.</returns>
    public static VBType LongPtrOf(bool is64Bit) => is64Bit ? VBLongLongType.LongPtr : VBLongType.LongPtr;

    /// <summary>
    /// Resolves an intrinsic type by its reserved name (case-insensitive), <c>LongPtr</c> among them, as an environment of the given bitness has it
    /// (<see cref="LongPtrOf"/>).
    /// </summary>
    /// <remarks>
    /// MS-VBAL §2.2: "an implementation-defined LongPtr type alias is also defined", a <c>Long</c> on a 32-bit implementation and a <c>LongLong</c> on a
    /// 64-bit one, so only an environment can resolve the name.
    /// <para>
    /// An analyzer reads the bitness of the code from <see cref="RDCore.SDK.Semantics.ModuleSemanticModel.Is64Bit"/>. When that does not say, the analyzer
    /// reports nothing that depends on the bitness. Where the answer cannot change what is reported (whether the name is an intrinsic type, which literal
    /// writes its default value), either value will do. <c>LongPtr</c> is the one name the bitness changes the answer for.
    /// </para>
    /// </remarks>
    /// <param name="typeName">The name.</param>
    /// <param name="is64Bit">Whether the environment is 64-bit.</param>
    /// <param name="type">The type.</param>
    public static bool TryResolve(string typeName, bool is64Bit, [NotNullWhen(true)] out VBType? type)
    {
        if (string.Equals(typeName, VBTypeNames.VBLongPtr, StringComparison.OrdinalIgnoreCase))
        {
            type = LongPtrOf(is64Bit);
            return true;
        }

        return _byName.TryGetValue(typeName, out type);
    }

    /// <summary>
    /// The type that <paramref name="type"/> is an alias of, under its own name: for a <c>LongPtr</c>, <see cref="VBLongLongType.TypeInfo"/> in a 64-bit
    /// environment and <see cref="VBLongType.TypeInfo"/> in a 32-bit one. Any other type is itself.
    /// </summary>
    /// <remarks>
    /// <strong>MS-VBAL §2.2</strong>: "The LongPtr type alias is valid anywhere its underlying declared type is valid." The declared type
    /// <see cref="LongPtrOf"/> gives is equal to the type it stands for, and a semantic treats it as that type without asking for it here. This method is
    /// for what needs the shared instance or the name of the type itself, such as the type of a value, and for <see cref="VBLongPtrType_x64"/> and
    /// <see cref="VBLongPtrType_x86"/>, the types of a <see cref="VBLongPtrValue"/>, which are equal to neither. It loses <see cref="VBType.IsLongPtr"/>: it is
    /// not for a declared type that tooling reads.
    /// </remarks>
    /// <param name="type">The type.</param>
    /// <returns>
    /// The shared instance of <see cref="VBLongLongType"/> or <see cref="VBLongType"/> for a <c>LongPtr</c> and for that type itself;
    /// <paramref name="type"/> otherwise.
    /// </returns>
    public static VBType AliasedTypeOf(VBType type) => type switch
    {
        VBLongLongType or VBLongPtrType_x64 => VBLongLongType.TypeInfo,
        VBLongType or VBLongPtrType_x86 => VBLongType.TypeInfo,
        _ => type,
    };

    /// <summary>
    /// Whether <paramref name="typeName"/> is the name of an intrinsic type, whatever the bitness of the environment: <c>LongPtr</c> is one in every environment.
    /// </summary>
    /// <param name="typeName">The name.</param>
    public static bool IsIntrinsic(string typeName) => TryResolve(typeName, is64Bit: true, out _);

    /// <summary>
    /// Resolves the intrinsic type named by an MS-VBAL 3.3.1 type-declaration character
    /// (<c>%</c>, <c>&amp;</c>, <c>^</c>, <c>!</c>, <c>#</c>, <c>@</c>, <c>$</c>).
    /// </summary>
    /// <param name="typeHint">The character.</param>
    /// <param name="type">The type.</param>
    public static bool TryResolveTypeHint(string typeHint, [NotNullWhen(true)] out VBType? type)
        => _byTypeHint.TryGetValue(typeHint, out type);

    /// <summary>
    /// The literal or constant that writes the value a variable of <paramref name="type"/> is initialized to (<strong>MS-VBAL §2.3</strong>), as code
    /// says it: <c>0</c> for a number, an enum or a <c>LongPtr</c>, <c>vbNullString</c> for a <c>String</c>, <c>False</c>, the date literal of midnight
    /// for a <c>Date</c>, <c>Empty</c> for a <c>Variant</c>, and <c>Nothing</c> for an object.
    /// </summary>
    /// <remarks>
    /// A fix writes it where a value has to be stated that the code leaves to the default: the value of a <c>Const</c>, or the assignment that makes a
    /// variable's first value explicit. A type whose default no literal writes has none: a fixed-length string (filled with U+0000 characters,
    /// <strong>MS-VBAL §3.1</strong>), a user-defined type, an array.
    /// </remarks>
    /// <param name="type">The declared type of the variable.</param>
    /// <returns>The literal or constant, or <see langword="null"/> when none writes the default value of the type.</returns>
    public static string? DefaultLiteralOf(VBType type) => type switch
    {
        INumericType or VBLongPtrType_x64 or VBLongPtrType_x86 or Complex.VBEnumType => "0",
        VBFixedStringType => null,
        VBStringType => "vbNullString",
        VBBooleanType => "False",
        VBDateType => "#12:00:00 AM#",
        VBVariantType => "Empty",
        VBObjectType or Complex.VBClassType => "Nothing",
        _ => null,
    };

    private static readonly ImmutableDictionary<Type, VBType> _byValueType = new Dictionary<Type, VBType>
    {
        [typeof(VBBooleanValue)] = VBBooleanType.TypeInfo,
        [typeof(VBByteValue)] = VBByteType.TypeInfo,
        [typeof(VBCurrencyValue)] = VBCurrencyType.TypeInfo,
        [typeof(VBDateValue)] = VBDateType.TypeInfo,
        [typeof(VBDecimalValue)] = VBDecimalType.TypeInfo,
        [typeof(VBDoubleValue)] = VBDoubleType.TypeInfo,
        [typeof(VBIntegerValue)] = VBIntegerType.TypeInfo,
        [typeof(VBLongValue)] = VBLongType.TypeInfo,
        [typeof(VBLongLongValue)] = VBLongLongType.TypeInfo,
        [typeof(VBObjectValue)] = VBObjectType.TypeInfo,
        [typeof(VBSingleValue)] = VBSingleType.TypeInfo,
        [typeof(VBStringValue)] = VBStringType.TypeInfo,
        [typeof(VBVariantValue)] = VBVariantType.TypeInfo,
        // `Variant()` - an array parameter declared with empty parentheses and no bounds
        // (MS-VBAL 5.3.1.5), as `Strings.Join(SourceArray() As Variant, ...)` takes. An array of any other
        // element type has no single value implementation to name it by, and is declared by building the
        // VBResizableArrayType for that element type instead.
        [typeof(VBResizableArrayValue)] = VBResizableArrayType.TypeInfo,
    }.ToImmutableDictionary();

    /// <summary>
    /// Resolves the intrinsic type whose run-time values are of the given <see cref="VBTypedValue"/>
    /// implementation - the reverse of <see cref="VBType.CreateValue"/>.
    /// </summary>
    /// <remarks>
    /// This is how a declaration written in C# states an intrinsic VBA type: naming the value a member
    /// produces or a parameter accepts names the type, without restating it. The standard library's
    /// interfaces are declared that way.
    /// <para>
    /// The mapping covers exactly the intrinsics a declaration can name, which is the same set
    /// <see cref="TryResolve"/> resolves by name, but for <c>LongPtr</c>. The values that have no declarable type (a
    /// <see cref="VBEmptyValue"/>, a <see cref="VBMissingValue"/>, a <see cref="VBErrorValue"/>) are
    /// subtypes a <c>Variant</c> holds rather than types anything is declared as, and resolve here no
    /// more than <c>Dim x As Empty</c> compiles. <see cref="VBLongPtrValue"/> is absent: the type
    /// <c>LongPtr</c> names depends on the bitness of the environment (<see cref="LongPtrOf"/>).
    /// </para>
    /// </remarks>
    /// <param name="valueType">The <see cref="VBTypedValue"/> implementation to resolve the type of.</param>
    /// <param name="type">The intrinsic type whose values are of that implementation.</param>
    public static bool TryResolveValueType(Type valueType, [NotNullWhen(true)] out VBType? type)
        => _byValueType.TryGetValue(valueType, out type);
}
