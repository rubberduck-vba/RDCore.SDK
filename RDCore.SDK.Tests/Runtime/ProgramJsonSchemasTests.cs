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
using RDCore.SDK.Semantics;
using System.Text.Json.Nodes;

namespace RDCore.Tests.Runtime;

/// <summary>
/// <see cref="ProgramJsonSchemas"/>: the JSON Schemas of a procedure's parameters and value, as a host invokes it.
/// </summary>
[TestClass]
public sealed class ProgramJsonSchemasTests
{
    private static readonly Uri Root = new("file:///c:/workspace/");
    private static readonly Uri Module = new("file:///c:/workspace/#Orders");

    private static SourceRange Line(int line) => new(line, 0, line, 10);

    private static readonly VBClassModuleSymbol OrderModule = new(Root, Root, "Order");

    private static VBClassModuleSymbol Order => OrderModule with
    {
        DefaultInterfaceMembers = [new VBInstanceFieldVariableMemberSymbol(Root, OrderModule.Uri, "Note", Line(1), Line(1), VBStringType.TypeInfo,
            AccessModifier.Public)],
    };

    private static VBParameterSymbol Parameter(string name, VBType type, bool optional = false, ParameterKind kind = ParameterKind.ExplicitByVal)
        => new(Root, Module, name, Line(0), Line(0), kind, type, optional);

    // Place(Me, order As Order, Optional count As Long, ParamArray rest()) As Order; Clear(); and a variable, Count.
    private static VBTypeMemberSymbol? ProcedureOf(string module, string procedure) => (module, procedure.ToUpperInvariant()) switch
    {
        ("Orders", "PLACE") => new VBFunctionMemberSymbol(Root, Module, "Place", ScopeKind.Module, SymbolKindExt.Function,
            VBClassType.FromClassModule(OrderModule), Line(2), Line(2), AccessModifier.Public)
        {
            Parameters =
            [
                VBParameterSymbol.ImplicitMe(Root, Module, Line(0)),
                Parameter("order", VBClassType.FromClassModule(OrderModule)),
                Parameter("count", VBLongType.TypeInfo, optional: true),
                new ParamArrayParameterSymbol(Root, Module, "rest", Line(0), Line(0), ParameterKind.ImplicitByRef),
            ],
        },
        ("Orders", "CLEAR") => new VBProcedureMemberSymbol(Root, Module, "Clear", ScopeKind.Module, SymbolKindExt.Procedure, VBVoidType.TypeInfo, Line(3),
            Line(3), AccessModifier.Public),
        ("Orders", "COUNT") => new VBInstanceFieldVariableMemberSymbol(Root, Module, "Count", Line(4), Line(4), VBLongType.TypeInfo, AccessModifier.Public),
        _ => null,
    };

    private static VBClassModuleSymbol? ClassModuleOf(VBClassType type) => type.Symbol.Name == "Order" ? Order : null;

    private static ProgramJsonSchemas Schemas() => new(ProcedureOf, ClassModuleOf, "#/components/schemas/");

    private const string OrderOrNull = """{"anyOf":[{"$ref":"#/components/schemas/Order"},{"type":"null"}]}""";

    private static void AreSame(string expected, JsonNode? actual)
        => Assert.IsTrue(JsonNode.DeepEquals(JsonNode.Parse(expected), actual), $"expected {expected}, was {actual?.ToJsonString() ?? "null"}");

    [TestMethod]
    public void AFunctionsSignature_IsItsParametersButMeAndTheParamArray_AndItsValue()
    {
        var schemas = Schemas();
        var signature = schemas.SignatureOf("Orders", "Place")!;

        CollectionAssert.AreEqual(new[] { "order", "count" }, signature.Parameters.Select(parameter => parameter.Name).ToArray());
        AreSame(OrderOrNull, signature.Parameters[0].Schema);
        Assert.IsFalse(signature.Parameters[0].IsOptional);
        Assert.IsTrue(signature.Parameters[1].IsOptional);
        AreSame(OrderOrNull, signature.Value);
        AreSame("""{"type":"object","properties":{"Note":{"type":"string"}}}""", schemas.Definitions["Order"]);
    }

    [TestMethod]
    public void ASubsSignature_HasNoValue()
    {
        var signature = Schemas().SignatureOf("Orders", "Clear")!;

        Assert.IsEmpty(signature.Parameters);
        Assert.IsNull(signature.Value);
    }

    [TestMethod]
    public void ANameOfNoProcedure_HasNoSignature()
    {
        var schemas = Schemas();

        Assert.IsNull(schemas.SignatureOf("Orders", "Count"));
        Assert.IsNull(schemas.SignatureOf("Orders", "Missing"));
        Assert.IsEmpty(schemas.Definitions);
    }

    private static VBClassType ClassNamed(string name, string? library = null)
    {
        var module = new VBClassModuleSymbol(Root, Root, name);
        return VBClassType.FromClassModule(library is null ? module : (VBClassModuleSymbol)module.With(SymbolProperties.Library, library));
    }

    private static VBEnumType Colour() => new(new VBEnumMemberSymbol(Root, Root, "Colour", ScopeKind.Module, SymbolKindExt.Enum, VBUnknownType.TypeInfo,
        Line(0), Line(0), AccessModifier.Public));

    private static VBUserDefinedType Point()
        => new(new VBUserDefinedTypeMemberSymbol(Root, Module, "Point", ScopeKind.Module, Line(0), Line(0), AccessModifier.Public), []);

    public static IEnumerable<object?[]> ParameterTypes() =>
    [
        ["an intrinsic type", VBLongType.TypeInfo, DeclaredTypeKind.Intrinsic, false],
        ["an Enum", Colour(), DeclaredTypeKind.Enum, false],
        ["a user-defined type", Point(), DeclaredTypeKind.UserDefinedType, false],
        ["a class", VBClassType.FromClassModule(OrderModule), DeclaredTypeKind.Class, false],
        ["an interface", ClassNamed("IOrders"), DeclaredTypeKind.Class, false],
        ["a library's class", ClassNamed("Collection", StandardLibrary.LibraryName), DeclaredTypeKind.Class, false],
        ["Object", VBObjectType.TypeInfo, DeclaredTypeKind.Object, false],
        ["Variant", VBVariantType.TypeInfo, DeclaredTypeKind.Variant, false],
        ["an array of an intrinsic type", new VBResizableArrayType(VBByteType.TypeInfo), DeclaredTypeKind.Intrinsic, true],
        ["an array of a class", new VBResizableArrayType(VBClassType.FromClassModule(OrderModule)), DeclaredTypeKind.Class, true],
        ["a type that did not resolve", VBUnknownType.TypeInfo, null, false],
        ["an array of a type that did not resolve", new VBResizableArrayType(VBUnknownType.TypeInfo), null, true],
    ];

    [TestMethod]
    [DynamicData(nameof(ParameterTypes))]
    public void AParameter_StatesTheKindOfItsDeclaredType(string declared, VBType type, DeclaredTypeKind? kind, bool isArray)
    {
        var take = new VBProcedureMemberSymbol(Root, Module, "Take", ScopeKind.Module, SymbolKindExt.Procedure, VBVoidType.TypeInfo, Line(5), Line(5),
            AccessModifier.Public)
        {
            Parameters = [Parameter("value", type)],
        };

        var parameter = new ProgramJsonSchemas((_, _) => take, ClassModuleOf, "#/components/schemas/").SignatureOf("Orders", "Take")!.Parameters[0];

        Assert.AreEqual((kind, isArray), (parameter.TypeKind, parameter.IsArray), declared);
    }

    public static IEnumerable<object?[]> Owners() =>
    [
        ["a library's class given, another project's returned", ClassNamed("Dictionary", "Scripting"), ClassNamed("Result", "Common"), "Scripting", "Common"],
        ["another project's class given, a library's returned", ClassNamed("Result", "Common"), ClassNamed("Dictionary", "Scripting"), "Common", "Scripting"],
        ["arrays of another project's class", new VBResizableArrayType(ClassNamed("Result", "Common")),
            new VBResizableArrayType(ClassNamed("Result", "Common")), "Common", "Common"],
        ["the project's own class", VBClassType.FromClassModule(OrderModule), VBClassType.FromClassModule(OrderModule), null, null],
    ];

    [TestMethod]
    [DynamicData(nameof(Owners))]
    public void ASignature_StatesTheLibraryOfEachClass(string owners, VBType given, VBType returned, string? givenLibrary, string? returnedLibrary)
    {
        var take = new VBFunctionMemberSymbol(Root, Module, "Take", ScopeKind.Module, SymbolKindExt.Function, returned, Line(5), Line(5),
            AccessModifier.Public)
        {
            Parameters = [Parameter("value", given)],
        };

        var signature = new ProgramJsonSchemas((_, _) => take, ClassModuleOf, "#/components/schemas/").SignatureOf("Orders", "Take")!;

        Assert.AreEqual((givenLibrary, returnedLibrary), (signature.Parameters[0].TypeLibrary, signature.ValueTypeLibrary), owners);
    }
}
