using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Runtime.Hosting;
using RDCore.SDK.Runtime.StdLib;
using System.Text.Json.Nodes;

namespace RDCore.Tests.Runtime;

/// <summary>
/// <see cref="JsonSchemaSet"/>: the JSON Schema of each declared type a host converts to and from JSON, and the definitions of the classes they reach.
/// </summary>
[TestClass]
public sealed class JsonSchemaSetTests
{
    private static readonly Uri Root = new("file:///c:/workspace/");
    private static readonly Uri Library = new("file:///c:/libraries/");

    private static SourceRange Line(int line) => new(line, 0, line, 10);

    private static readonly VBClassModuleSymbol PersonModule = new(Root, Root, "Person");
    private static readonly VBClassModuleSymbol TeamModule = new(Root, Root, "Team");
    private static readonly VBClassModuleSymbol OtherTeamModule = new(Root, new Uri("file:///c:/workspace/other/"), "Team");
    private static readonly VBClassModuleSymbol AccentedModule = new(Root, Root, "Équipe");

    private static VBClassModuleSymbol LibraryClass(string library, string name)
        => (VBClassModuleSymbol)new VBClassModuleSymbol(Library, Library, name).With(SymbolProperties.Library, library);

    private static VBParameterSymbol Parameter(Uri procedure, string name, VBType type)
        => new(Root, procedure, name, Line(0), Line(0), ParameterKind.ExplicitByVal, type);

    private static VBInstanceFieldVariableMemberSymbol Field(VBClassModuleSymbol owner, string name, int line, VBType type,
        AccessModifier access = AccessModifier.Public)
        => new(Root, owner.Uri, name, Line(line), Line(line), type, access);

    private static VBPropertyGetMemberSymbol Get(VBClassModuleSymbol owner, string name, int line, VBType type)
        => new(Root, owner.Uri, ScopeKind.Instance, name, Line(line), Line(line), AccessModifier.Public) { ResolvedType = type };

    private static VBPropertyLetMemberSymbol Let(VBClassModuleSymbol owner, string name, int line, params VBParameterSymbol[] parameters)
        => new(Root, owner.Uri, name, ScopeKind.Instance, SymbolKindExt.Property, VBVoidType.TypeInfo, Line(line), Line(line), AccessModifier.Public)
        {
            Parameters = [.. parameters],
        };

    private static VBPropertySetMemberSymbol Set(VBClassModuleSymbol owner, string name, int line, VBType type)
        => new(Root, owner.Uri, name, ScopeKind.Instance, SymbolKindExt.Property, VBVoidType.TypeInfo, Line(line), Line(line), AccessModifier.Public)
        {
            Parameters = [Parameter(owner.Uri, "value", type)],
        };

    // Name and Age are variables; Badge a Get alone; Pin a Let alone; Slot a Let with an index; Code is Friend; Greet and Score are methods.
    private static VBClassModuleSymbol Person => PersonModule with
    {
        DefaultInterfaceMembers =
        [
            Field(PersonModule, "Name", 1, VBStringType.TypeInfo),
            Field(PersonModule, "Age", 2, VBLongType.TypeInfo),
            Field(PersonModule, "Hidden", 3, VBLongType.TypeInfo, AccessModifier.Private),
            Get(PersonModule, "Badge", 4, VBStringType.TypeInfo),
            Let(PersonModule, "Pin", 5, Parameter(PersonModule.Uri, "value", VBIntegerType.TypeInfo)),
            Let(PersonModule, "Slot", 6,
                Parameter(PersonModule.Uri, "index", VBLongType.TypeInfo), Parameter(PersonModule.Uri, "value", VBDoubleType.TypeInfo)),
            new VBPropertyLetMemberSymbol(Root, PersonModule.Uri, "Code", ScopeKind.Instance, SymbolKindExt.Property, VBVoidType.TypeInfo, Line(7), Line(7),
                AccessModifier.Friend) { Parameters = [Parameter(PersonModule.Uri, "value", VBLongType.TypeInfo)] },
            new VBProcedureMemberSymbol(Root, PersonModule.Uri, "Greet", ScopeKind.Instance, SymbolKindExt.Procedure, VBVoidType.TypeInfo, Line(8), Line(8),
                AccessModifier.Public),
            new VBFunctionMemberSymbol(Root, PersonModule.Uri, "Score", ScopeKind.Instance, SymbolKindExt.Function, VBDoubleType.TypeInfo, Line(9), Line(9),
                AccessModifier.Implicit),
        ],
    };

    // Lead has a Get and a Set; Members a Get of an array of Person; Parent is a Team; Lookup a Dictionary; Tags a Variant; Shape a UDT.
    private static VBClassModuleSymbol Team => TeamModule with
    {
        DefaultInterfaceMembers =
        [
            Get(TeamModule, "Lead", 1, VBClassType.FromClassModule(PersonModule)),
            Set(TeamModule, "Lead", 2, VBClassType.FromClassModule(PersonModule)),
            Get(TeamModule, "Members", 3, new VBResizableArrayType(VBClassType.FromClassModule(PersonModule))),
            Field(TeamModule, "Parent", 4, VBClassType.FromClassModule(TeamModule)),
            Field(TeamModule, "Lookup", 5, VBClassType.FromClassModule(LibraryClass("Scripting", "Dictionary"))),
            Field(TeamModule, "Tags", 6, VBVariantType.TypeInfo),
            Field(TeamModule, "Shape", 7, Point),
        ],
    };

    private static VBUserDefinedType Point
    {
        get
        {
            var uri = new Uri("file:///c:/workspace/#Point");
            return new VBUserDefinedType(
                new VBUserDefinedTypeMemberSymbol(uri, uri, "Point", ScopeKind.Module, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public), []);
        }
    }

    private static VBClassModuleSymbol? ClassModuleOf(VBClassType type) => type.Symbol.Uri.AbsoluteUri switch
    {
        var address when address == PersonModule.Uri.AbsoluteUri => Person,
        var address when address == TeamModule.Uri.AbsoluteUri => Team,
        var address when address == OtherTeamModule.Uri.AbsoluteUri => OtherTeamModule,
        var address when address == AccentedModule.Uri.AbsoluteUri => AccentedModule,
        _ => null,
    };

    private static JsonObject? SchemaOf(VBType type) => new JsonSchemaSet(ClassModuleOf).SchemaOf(type);

    private static void AreSame(string expected, JsonNode? actual)
        => Assert.IsTrue(JsonNode.DeepEquals(JsonNode.Parse(expected), actual), $"expected {expected}, was {actual?.ToJsonString() ?? "null"}");

    public static IEnumerable<object[]> IntrinsicTypes =>
    [
        [VBBooleanType.TypeInfo, """{"type":"boolean"}"""],
        [VBByteType.TypeInfo, """{"type":"integer","format":"int32","minimum":0,"maximum":255}"""],
        [VBIntegerType.TypeInfo, """{"type":"integer","format":"int32","minimum":-32768,"maximum":32767}"""],
        [VBLongType.TypeInfo, """{"type":"integer","format":"int32","minimum":-2147483648,"maximum":2147483647}"""],
        [VBLongLongType.TypeInfo, """{"type":"integer","format":"int64","minimum":-9223372036854775808,"maximum":9223372036854775807}"""],
        [VBLongPtrType_x64.TypeInfo, """{"type":"integer","format":"int64","minimum":-9223372036854775808,"maximum":9223372036854775807}"""],
        [VBLongPtrType_x86.TypeInfo, """{"type":"integer","format":"int32","minimum":-2147483648,"maximum":2147483647}"""],
        [VBSingleType.TypeInfo, """{"type":"number","format":"float"}"""],
        [VBDoubleType.TypeInfo, """{"type":"number","format":"double"}"""],
        [VBCurrencyType.TypeInfo, """{"type":"number"}"""],
        [VBDecimalType.TypeInfo, """{"type":"number"}"""],
        [VBDateType.TypeInfo, """{"type":"string","pattern":"^\\d{4}-\\d{2}-\\d{2}T\\d{2}:\\d{2}:\\d{2}$"}"""],
        [VBStringType.TypeInfo, """{"type":"string"}"""],
        [new VBFixedStringType(8), """{"type":"string"}"""],
        [VBVariantType.TypeInfo, "{}"],
        [VBObjectType.TypeInfo, """{"type":["object","null"]}"""],
        [new VBResizableArrayType(VBIntegerType.TypeInfo), """{"type":"array","items":{"type":"integer","format":"int32","minimum":-32768,"maximum":32767}}"""],
        [new VBResizableArrayType(VBVariantType.TypeInfo), """{"type":"array","items":{}}"""],
    ];

    [TestMethod]
    [DynamicData(nameof(IntrinsicTypes))]
    public void AnIntrinsicType_HasTheSchemaOfItsJson(VBType type, string expected) => AreSame(expected, SchemaOf(type));

    [TestMethod]
    public void AnEnum_IsALong()
    {
        var symbol = new VBEnumMemberSymbol(Root, Root, "Colour", ScopeKind.Module, SymbolKindExt.Enum, VBUnknownType.TypeInfo, SourceRange.Empty,
            SourceRange.Empty, AccessModifier.Public);

        AreSame(SchemaOf(VBLongType.TypeInfo)!.ToJsonString(), SchemaOf(new VBEnumType(symbol)));
    }

    [TestMethod]
    public void ADictionary_IsAnObjectOrNull_AndACollection_AnArrayOrNull()
    {
        AreSame("""{"type":["object","null"]}""", SchemaOf(VBClassType.FromClassModule(LibraryClass("Scripting", "Dictionary"))));
        AreSame("""{"type":["array","null"],"items":{}}""", SchemaOf(VBClassType.FromClassModule(LibraryClass(StandardLibrary.LibraryName, "Collection"))));
    }

    [TestMethod]
    public void AnotherLibraryClass_IsOnlyNull()
        => AreSame("""{"type":"null"}""", SchemaOf(VBClassType.FromClassModule(LibraryClass("Scripting", "FileSystemObject"))));

    public static IEnumerable<object[]> TypesNoJsonConvertsTo =>
    [
        [Point],
        [new VBFixedSizeArrayType(VBLongType.TypeInfo)],
        [new VBResizableArrayType(Point)],
        [new VBUnresolvedType("Missing")],
    ];

    [TestMethod]
    [DynamicData(nameof(TypesNoJsonConvertsTo))]
    public void ATypeNoJsonConvertsTo_HasNoSchema(VBType type) => Assert.IsNull(SchemaOf(type));

    [TestMethod]
    public void AClassOfTheWorkspace_IsItsDefinitionOrNull()
    {
        var set = new JsonSchemaSet(ClassModuleOf);

        AreSame("""{"anyOf":[{"$ref":"#/$defs/Person"},{"type":"null"}]}""", set.SchemaOf(VBClassType.FromClassModule(PersonModule)));
        Assert.AreEqual("Person", set.Definitions.Keys.Single());
    }

    [TestMethod]
    public void AClassDefinition_HasTheMembersItsJsonWritesAndReads_ReadOnlyOrWriteOnlyWhenOnlyOne()
    {
        var set = new JsonSchemaSet(ClassModuleOf);
        set.SchemaOf(VBClassType.FromClassModule(PersonModule));

        // Slot's Let takes an index and Code is Friend: neither is a key; Greet and Score are methods.
        AreSame("""
            {"type":"object","properties":{
              "Name":{"type":"string"},
              "Age":{"type":"integer","format":"int32","minimum":-2147483648,"maximum":2147483647},
              "Badge":{"type":"string","readOnly":true},
              "Pin":{"type":"integer","format":"int32","minimum":-32768,"maximum":32767,"writeOnly":true}}}
            """, set.Definitions["Person"]);
        CollectionAssert.AreEqual(new[] { "Name", "Age", "Badge", "Pin" }, set.Definitions["Person"]["properties"]!.AsObject().Select(p => p.Key).ToArray());
    }

    [TestMethod]
    public void AClassDefinition_RefersToTheClassesItsMembersName_EachDefinedOnce()
    {
        var set = new JsonSchemaSet(ClassModuleOf);
        set.SchemaOf(VBClassType.FromClassModule(TeamModule));

        // Shape is a UDT, which no JSON converts to.
        AreSame("""
            {"type":"object","properties":{
              "Lead":{"anyOf":[{"$ref":"#/$defs/Person"},{"type":"null"}]},
              "Members":{"type":"array","items":{"anyOf":[{"$ref":"#/$defs/Person"},{"type":"null"}]},"readOnly":true},
              "Parent":{"anyOf":[{"$ref":"#/$defs/Team"},{"type":"null"}]},
              "Lookup":{"type":["object","null"]},
              "Tags":{}}}
            """, set.Definitions["Team"]);
        CollectionAssert.AreEqual(new[] { "Team", "Person" }, set.Definitions.Keys.ToArray());
    }

    [TestMethod]
    public void TheReferencePrefix_PrecedesEveryReference()
        => AreSame("""{"anyOf":[{"$ref":"#/components/schemas/Person"},{"type":"null"}]}""",
            new JsonSchemaSet(ClassModuleOf, "#/components/schemas/").SchemaOf(VBClassType.FromClassModule(PersonModule)));

    [TestMethod]
    public void TwoClassesOfOneName_HaveTwoDefinitions_AndANameOutsideTheComponentCharacters_IsWrittenWithUnderscores()
    {
        var set = new JsonSchemaSet(ClassModuleOf);
        set.SchemaOf(VBClassType.FromClassModule(TeamModule));
        AreSame("""{"anyOf":[{"$ref":"#/$defs/Team_2"},{"type":"null"}]}""", set.SchemaOf(VBClassType.FromClassModule(OtherTeamModule)));
        AreSame("""{"anyOf":[{"$ref":"#/$defs/_quipe"},{"type":"null"}]}""", set.SchemaOf(VBClassType.FromClassModule(AccentedModule)));

        // the same class again is the same definition.
        AreSame("""{"anyOf":[{"$ref":"#/$defs/Team_2"},{"type":"null"}]}""", set.SchemaOf(VBClassType.FromClassModule(OtherTeamModule)));
        CollectionAssert.AreEqual(new[] { "Team", "Person", "Team_2", "_quipe" }, set.Definitions.Keys.ToArray());
    }
}
