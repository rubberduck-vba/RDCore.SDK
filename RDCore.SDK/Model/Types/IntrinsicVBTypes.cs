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
/// <c>LongPtr</c> is deliberately absent: its width depends on the host bitness
/// (<c>IRuntimeEnvironmentProfile.Is64Bit</c>), so a resolver that knows the profile must bind it.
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
    /// Resolves an intrinsic type by its reserved name (case-insensitive).
    /// </summary>
    public static bool TryResolve(string typeName, [NotNullWhen(true)] out VBType? type)
        => _byName.TryGetValue(typeName, out type);

    /// <summary>
    /// Resolves an intrinsic type by its reserved name (case-insensitive), <c>LongPtr</c> among them, as an environment of the given bitness has it.
    /// </summary>
    /// <remarks>
    /// MS-VBAL §2.2: "an implementation-defined LongPtr type alias is also defined", a <c>Long</c> on a 32-bit implementation and a <c>LongLong</c> on a 64-bit one -
    /// which is why it is a name only an environment can resolve.
    /// </remarks>
    /// <param name="typeName">The name.</param>
    /// <param name="is64Bit">Whether the environment is 64-bit.</param>
    /// <param name="type">The type.</param>
    public static bool TryResolve(string typeName, bool is64Bit, [NotNullWhen(true)] out VBType? type)
    {
        if (string.Equals(typeName, VBTypeNames.VBLongPtr, StringComparison.OrdinalIgnoreCase))
        {
            type = is64Bit ? VBLongPtrType_x64.TypeInfo : VBLongPtrType_x86.TypeInfo;
            return true;
        }

        return TryResolve(typeName, out type);
    }

    /// <summary>
    /// The type that <paramref name="type"/> is an alias of: for a <c>LongPtr</c>, <c>LongLong</c> in a 64-bit environment
    /// (<see cref="VBLongPtrType_x64"/>) and <c>Long</c> in a 32-bit one (<see cref="VBLongPtrType_x86"/>). Any other type is itself.
    /// </summary>
    /// <remarks>
    /// <strong>MS-VBAL §2.2</strong>: "The LongPtr type alias is valid anywhere its underlying declared type is valid." An operator, a conversion or a
    /// <c>For</c> loop does with a <c>LongPtr</c> what it does with that type, so a semantic with a rule for each numeric type asks for the aliased
    /// type first instead of adding a <c>LongPtr</c> rule of its own. A declaration keeps its <c>LongPtr</c>: the alias is the type it is converted
    /// and operated on as, and a value of it is still a <see cref="VBLongPtrValue"/>, as wide as the environment's pointer.
    /// </remarks>
    /// <param name="type">The type.</param>
    /// <returns><see cref="VBLongLongType"/> or <see cref="VBLongType"/> for a <c>LongPtr</c>; <paramref name="type"/> itself otherwise.</returns>
    public static VBType AliasedTypeOf(VBType type) => type switch
    {
        VBLongPtrType_x64 => VBLongLongType.TypeInfo,
        VBLongPtrType_x86 => VBLongType.TypeInfo,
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
    /// <see cref="TryResolve(string, out VBType)"/> resolves by name. The values that have no declarable type (a
    /// <see cref="VBEmptyValue"/>, a <see cref="VBMissingValue"/>, a <see cref="VBErrorValue"/>) are
    /// subtypes a <c>Variant</c> holds rather than types anything is declared as, and resolve here no
    /// more than <c>Dim x As Empty</c> compiles. <c>LongPtr</c> is absent for the same reason it is
    /// absent by name: its width depends on the host bitness.
    /// </para>
    /// </remarks>
    /// <param name="valueType">The <see cref="VBTypedValue"/> implementation to resolve the type of.</param>
    /// <param name="type">The intrinsic type whose values are of that implementation.</param>
    public static bool TryResolveValueType(Type valueType, [NotNullWhen(true)] out VBType? type)
        => _byValueType.TryGetValue(valueType, out type);
}
