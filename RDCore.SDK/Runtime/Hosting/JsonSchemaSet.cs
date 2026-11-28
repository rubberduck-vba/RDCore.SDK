using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Runtime.StdLib;
using RDCore.SDK.Semantics;
using System.Text;
using System.Text.Json.Nodes;

namespace RDCore.SDK.Runtime.Hosting;

/// <summary>
/// The JSON Schemas (draft 2020-12, the dialect of OpenAPI 3.1) of the JSON values the declared types of a program take where a host passes arguments
/// (<see cref="ProgramInvocation.Arguments"/>) and receives a returned value
/// (<see cref="RDCore.SDK.Platform.Protocol.ProgramInvocationResult.Value"/>). Each class of the workspace that a schema reaches has one definition
/// (<see cref="Definitions"/>), which the schemas refer to.
/// </summary>
/// <remarks>
/// <para>A schema states the JSON a value of the type converts to, which is also the JSON to give a parameter of the type:</para>
/// <list type="table">
/// <listheader><term>Declared type</term><description>Schema</description></listheader>
/// <item><term><c>Boolean</c></term><description><c>boolean</c>.</description></item>
/// <item>
/// <term><c>Byte</c>, <c>Integer</c>, <c>Long</c>, <c>LongLong</c>, <c>LongPtr</c>, an <c>Enum</c></term>
/// <description>
/// <c>integer</c>, from the type's least value to its greatest (an <c>Enum</c> is a <c>Long</c>, and a <c>LongPtr</c> a <c>LongLong</c> in a 64-bit
/// environment and a <c>Long</c> in a 32-bit one); format <c>int32</c>, or <c>int64</c>.
/// </description>
/// </item>
/// <item><term><c>Single</c>, <c>Double</c></term><description><c>number</c>, format <c>float</c> or <c>double</c>.</description></item>
/// <item><term><c>Currency</c>, <c>Decimal</c></term><description><c>number</c>: every digit converts.</description></item>
/// <item>
/// <term><c>Date</c></term>
/// <description>A <c>string</c> of ISO 8601 to the second with no offset (no format: <c>date-time</c> has an offset).</description>
/// </item>
/// <item><term><c>String</c>, a fixed-length <c>String</c></term><description><c>string</c>.</description></item>
/// <item><term><c>Variant</c></term><description>Any JSON value: the empty schema.</description></item>
/// <item><term><c>Object</c>, <c>Scripting.Dictionary</c></term><description>An <c>object</c> of any members, or <c>null</c>.</description></item>
/// <item><term><c>Collection</c></term><description>An <c>array</c> of any values, or <c>null</c>.</description></item>
/// <item><term>A class of the workspace</term><description>Its definition, or <c>null</c>.</description></item>
/// <item><term>Another class</term><description><c>null</c>: <c>Nothing</c> is the only value that converts.</description></item>
/// <item><term>A dynamic array</term><description>An <c>array</c> of its elements' schema.</description></item>
/// <item>
/// <term>A UDT, a fixed-size array, an array of UDTs, and any other type</term>
/// <description>None (<see cref="SchemaOf"/> is <see langword="null"/>): no JSON value converts to it.</description>
/// </item>
/// </list>
/// <para>
/// The definition of a class is an <c>object</c> of the members its JSON has (<see cref="ClassMemberFact.IsWrittenToJson"/>) and those a key gives a value
/// (<see cref="ClassMemberFact.IsGivenAValueFromJson"/>), named as the class declares them, in that order: <c>readOnly</c> for a member only written,
/// <c>writeOnly</c> for one only given a value. A member whose type has no schema is not one of them. Other keys are allowed, since a host ignores them.
/// </para>
/// </remarks>
/// <param name="classModuleOf">
/// The class module of the program that declares a class type, with its members as the binding has them; <see langword="null"/> for a class that no module
/// of the program declares.
/// </param>
/// <param name="referencePrefix">
/// What a reference to a definition is, before the definition's name: <c>#/$defs/</c> for a schema whose <c>$defs</c> are <see cref="Definitions"/>,
/// <c>#/components/schemas/</c> for an OpenAPI document whose schemas they are.
/// </param>
public sealed class JsonSchemaSet(Func<VBClassType, VBClassModuleSymbol?> classModuleOf, string referencePrefix = "#/$defs/")
{
    // the library classes that a JSON object and a JSON array convert to, by their libraries and names.
    private const string ScriptingLibrary = "Scripting";
    private const string DictionaryClass = "Dictionary";
    private const string CollectionClass = "Collection";

    private const string DatePattern = @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}$";

    private readonly OrderedDictionary<string, JsonObject> _definitions = new(StringComparer.Ordinal);

    // the name of each class's definition, by the class module's full address: Uri.Equals ignores the fragment, which is where a module's address is.
    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);

    /// <summary>
    /// The definition of each class of the workspace that a schema refers to, by name, in the order the schemas reached them. The name is the class's,
    /// each character other than an ASCII letter, a digit, <c>.</c>, <c>-</c> and <c>_</c> written <c>_</c> (the names OpenAPI allows a component); a name
    /// that another class has already is followed by <c>_2</c>, <c>_3</c>, and so on.
    /// </summary>
    public IReadOnlyDictionary<string, JsonObject> Definitions => _definitions;

    /// <summary>
    /// The schema of the JSON values of a declared type, a new object at each call; a class it reaches is added to <see cref="Definitions"/>.
    /// </summary>
    /// <param name="declaredType">A declared type: a parameter's, a variable's, or what a function returns.</param>
    /// <returns>The schema; <see langword="null"/> for a type that no JSON value converts to.</returns>
    public JsonObject? SchemaOf(VBType declaredType) => declaredType switch
    {
        VBVariantType => new JsonObject(),
        VBBooleanType => Typed("boolean"),
        VBByteType => Integer(byte.MinValue, byte.MaxValue, "int32"),
        VBIntegerType => Integer(short.MinValue, short.MaxValue, "int32"),
        VBLongType or VBEnumType => Integer(int.MinValue, int.MaxValue, "int32"),
        VBLongLongType or VBLongPtrType_x64 => Integer(long.MinValue, long.MaxValue, "int64"),
        VBLongPtrType_x86 => Integer(int.MinValue, int.MaxValue, "int32"),
        VBSingleType => Formatted("number", "float"),
        VBDoubleType => Formatted("number", "double"),
        VBCurrencyType or VBDecimalType => Typed("number"),
        VBDateType => new JsonObject { ["type"] = "string", ["pattern"] = DatePattern },
        VBStringType => Typed("string"),
        VBObjectType => Nullable("object"),
        VBClassType type => ClassSchemaOf(type),
        VBResizableArrayType { ItemType: not VBUserDefinedType and var item } when SchemaOf(item) is { } items
            => new JsonObject { ["type"] = "array", ["items"] = items },
        _ => null,
    };

    private JsonObject ClassSchemaOf(VBClassType type)
    {
        var classModule = classModuleOf(type) ?? type.Symbol;
        if (IsLibraryClass(classModule, ScriptingLibrary, DictionaryClass))
        {
            return Nullable("object");
        }

        if (IsLibraryClass(classModule, StandardLibrary.LibraryName, CollectionClass))
        {
            return new JsonObject { ["type"] = new JsonArray("array", "null"), ["items"] = new JsonObject() };
        }

        return DeclaredClassFact.WorkspaceClassOf(type, classModuleOf) is { } workspaceClass
            ? new JsonObject { ["anyOf"] = new JsonArray(new JsonObject { ["$ref"] = referencePrefix + DefinitionOf(workspaceClass) }, Typed("null")) }
            : Typed("null");
    }

    private static bool IsLibraryClass(VBClassModuleSymbol classModule, string library, string name)
        => string.Equals(classModule.GetProperty(SymbolProperties.Library), library, StringComparison.OrdinalIgnoreCase)
            && string.Equals(classModule.Name, name, StringComparison.OrdinalIgnoreCase);

    // the class's definition is named before its members' schemas are made, so that a member of its own class refers to it.
    private string DefinitionOf(VBClassModuleSymbol classModule)
    {
        if (_names.TryGetValue(classModule.Uri.AbsoluteUri, out var known))
        {
            return known;
        }

        var name = NameOf(classModule.Name);
        _names[classModule.Uri.AbsoluteUri] = name;
        var definition = new JsonObject { ["type"] = "object" };
        _definitions[name] = definition;

        var properties = new JsonObject();
        foreach (var (member, memberType) in DeclaredClassFact.MembersOf(classModule, classModuleOf))
        {
            if ((member.IsWrittenToJson || member.IsGivenAValueFromJson) && memberType is not null && SchemaOf(memberType) is { } schema)
            {
                if (!member.IsGivenAValueFromJson)
                {
                    schema["readOnly"] = true;
                }
                else if (!member.IsWrittenToJson)
                {
                    schema["writeOnly"] = true;
                }

                properties[member.Name] = schema;
            }
        }

        definition["properties"] = properties;
        return name;
    }

    private string NameOf(string className)
    {
        var name = new StringBuilder(className.Length);
        foreach (var character in className)
        {
            name.Append(char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_' ? character : '_');
        }

        var unique = name.ToString();
        for (var suffix = 2; _definitions.ContainsKey(unique); suffix++)
        {
            unique = $"{name}_{suffix}";
        }

        return unique;
    }

    private static JsonObject Typed(string type) => new() { ["type"] = type };

    private static JsonObject Formatted(string type, string format) => new() { ["type"] = type, ["format"] = format };

    private static JsonObject Nullable(string type) => new() { ["type"] = new JsonArray(type, "null") };

    private static JsonObject Integer(long minimum, long maximum, string format)
        => new() { ["type"] = "integer", ["format"] = format, ["minimum"] = minimum, ["maximum"] = maximum };
}
