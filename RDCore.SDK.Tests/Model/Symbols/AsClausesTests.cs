using RDCore.SDK.Model;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.Completion;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;

namespace RDCore.Tests.Model.Symbols;

/// <summary>
/// The declared type of a declaration is written as code writes it: an array by its bounds and its element type
/// (MS-VBAL §5.2.3.1.3, §5.3.1.4, §5.3.1.5), and a fixed-length string by its length (§5.2.3.1.4).
/// </summary>
[TestClass]
public sealed class AsClausesTests
{
    private static readonly Uri Root = TestUri.WorkspaceRoot();
    private static readonly Uri Module = TestUri.TestModuleUri();

    // an Enum the project declares: GridState.
    private static readonly VBEnumType GridState = new(new VBEnumMemberSymbol(Root, Module, "GridState", ScopeKind.Module, SymbolKindExt.Enum,
        VBUnknownType.TypeInfo, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public));

    private static Symbol Field(string name, VBType type, params ArrayDimensionBound[] bounds)
    {
        var uri = TestUri.TestUserDefinedTypeMemberUri(name, "TPlayGrid");
        Symbol field = new VBUserDefinedTypeFieldSymbol(uri, uri, name, type, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public);
        return bounds.Length == 0 ? field : field.With(SymbolProperties.ArrayBounds, [.. bounds]);
    }

    [TestMethod]
    public void AFixedSizeArray_IsWrittenByTheBoundsOfEachDimension_AndItsElementType()
    {
        var state = Field("State", new VBFixedSizeArrayType(GridState), new("1", "GridSize"), new("1", "GridSize"));

        Assert.AreEqual("(1 To GridSize, 1 To GridSize) As GridState", AsClauses.Of(state));
    }

    [TestMethod]
    public void ADimensionDeclaredWithAnUpperBoundAlone_IsWrittenByIt()
        => Assert.AreEqual("(5, 0 To 2) As Long", AsClauses.Of(Field("Cells", new VBFixedSizeArrayType(VBLongType.TypeInfo), new(null, "5"), new("0", "2"))));

    [TestMethod]
    public void AResizableArray_IsWrittenWithEmptyBounds()
        => Assert.AreEqual("() As GridState", AsClauses.Of(Field("Rows", new VBResizableArrayType(GridState))));

    [TestMethod]
    public void ABoundReadWithoutItsText_IsElided_AndTheDimensionKept()
        => Assert.AreEqual("(…, …) As Long", AsClauses.Of(Field("Cells", new VBFixedSizeArrayType(VBLongType.TypeInfo), new(null, ""), new(null, ""))));

    [TestMethod]
    public void AnArrayOfATypeThatIsNotKnown_IsWrittenByItsBoundsAlone()
        => Assert.AreEqual("()", AsClauses.Of(Field("Rows", new VBResizableArrayType(VBUnknownType.TypeInfo))));

    [TestMethod]
    public void ATypeThatIsNotAnArray_IsWrittenByItsName()
    {
        Assert.AreEqual(" As GridState", AsClauses.Of(Field("Current", GridState)));
        Assert.AreEqual(" As Long", AsClauses.OfResult(VBLongType.TypeInfo));
    }

    // Dim Code As String * 10, and Codes(1 To 3) As String * 4 in a Type (MS-VBAL §5.2.3.1.4).
    [TestMethod]
    public void AFixedLengthString_IsWrittenWithItsLength()
    {
        Assert.AreEqual(" As String * 10", AsClauses.Of(Field("Code", new VBFixedStringType(10))));
        var codes = Field("Codes", new VBFixedSizeArrayType(new VBFixedStringType(4)), new ArrayDimensionBound("1", "3"));
        Assert.AreEqual("(1 To 3) As String * 4", AsClauses.Of(codes));
    }

    [TestMethod]
    public void AVariableLengthString_IsWrittenByItsName()
        => Assert.AreEqual(" As String", AsClauses.Of(Field("Name", VBStringType.TypeInfo)));

    // MS-VBAL §2.2: an alias is written by its own name, in either bitness, alone and as an array's element type.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ALongPtr_IsWrittenByItsName(bool is64Bit)
    {
        var type = IntrinsicVBTypes.LongPtrOf(is64Bit);

        Assert.AreEqual(" As LongPtr", AsClauses.Of(Field("Handle", type)));
        Assert.AreEqual("() As LongPtr", AsClauses.Of(Field("Handles", new VBResizableArrayType(type))));
        Assert.AreEqual(" As LongPtr()", AsClauses.OfResult(new VBResizableArrayType(type)));
    }

    // the detail of a completion item is its declaration's text: a field `Codes(1 To 3) As String * 4` is offered after `grid.` as it is written.
    [TestMethod]
    public void ACompletionItem_IsDetailedByItsNameAndItsTypeAsTheDeclarationWritesThem()
    {
        var uri = TestUri.TestModuleUserDefinedTypeUri("TPlayGrid");
        var record = new VBUserDefinedType(new VBUserDefinedTypeMemberSymbol(uri, uri, "TPlayGrid", ScopeKind.Module, SourceRange.Empty, SourceRange.Empty,
            AccessModifier.Public),
        [
            (VBTypeMemberSymbol)Field("Codes", new VBFixedSizeArrayType(new VBFixedStringType(4)), new ArrayDimensionBound("1", "3")),
            (VBTypeMemberSymbol)Field("Rows", new VBResizableArrayType(GridState)),
            (VBTypeMemberSymbol)Field("Current", GridState),
        ]);

        var details = CompletionCandidates.MembersOf(record).ToDictionary(candidate => candidate.Label, candidate => candidate.Detail);

        Assert.AreEqual("Codes(1 To 3) As String * 4", details["Codes"]);
        Assert.AreEqual("Rows() As GridState", details["Rows"]);
        Assert.AreEqual("Current As GridState", details["Current"]);
    }

    [TestMethod]
    public void ADeclarationWhoseTypeIsNotKnown_WritesNoType()
        => Assert.AreEqual(string.Empty, AsClauses.Of(Field("Anything", VBUnknownType.TypeInfo)));

    [TestMethod]
    public void AnArrayResult_IsWrittenByItsElementType_AndAnArrayDesignator()
        => Assert.AreEqual(" As GridState()", AsClauses.OfResult(new VBResizableArrayType(GridState)));

    // a signature writes an array parameter and an array result as their declarations do: Function Cells(values() As Long) As GridState().
    [TestMethod]
    public void ASignature_WritesAnArrayParameter_AndAnArrayResult_AsTheirDeclarationsDo()
    {
        var procedure = SymbolUri.Member(Module, "Cells");
        var cells = new VBFunctionMemberSymbol(Root, Module, "Cells", ScopeKind.Module, SymbolKindExt.Function, new VBResizableArrayType(GridState),
            SourceRange.Empty, SourceRange.Empty, AccessModifier.Public)
        {
            Parameters = [new VBParameterSymbol(Root, procedure, "values", SourceRange.Empty, SourceRange.Empty, ParameterKind.ImplicitByRef,
                new VBResizableArrayType(VBLongType.TypeInfo))],
        };

        var signature = SignatureDescription.Of(cells);

        Assert.IsNotNull(signature);
        Assert.AreEqual("Function Cells(values() As Long) As GridState()", signature.Label);
        Assert.AreEqual("values() As Long", signature.Parameters.Single().TextIn(signature));
    }
}
