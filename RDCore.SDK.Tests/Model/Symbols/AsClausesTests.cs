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
/// The declared type of a declaration is written as code writes it: an array by its bounds and its element type, never by the name of the array type
/// (MS-VBAL §5.2.3.1.3, §5.3.1.4, §5.3.1.5).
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
