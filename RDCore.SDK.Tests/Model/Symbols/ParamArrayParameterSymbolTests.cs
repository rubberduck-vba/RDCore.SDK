using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;

namespace RDCore.Tests.Model.Symbols;

/// <summary>
/// <strong>MS-VBAL §5.3.1.5</strong> A <c>ParamArray</c> parameter is a resizable array of <c>Variant</c>.
/// </summary>
[TestClass]
[TestCategory("MS-VBAL 5.3.1.5 Parameter Lists")]
public sealed class ParamArrayParameterSymbolTests
{
    private static readonly Uri Root = new("file:///c:/workspace/");

    // Excel: oracle paramarray-resizable P1 (`args = Array(9)` compiles and runs, so the parameter is an array another array is assigned to, which a fixed-size
    // array refuses).
    [TestMethod]
    public void AParamArrayParameter_IsAResizableArrayOfVariant()
    {
        var range = new SourceRange(0, 0, 0, 4);
        var parameter = new ParamArrayParameterSymbol(Root, Root, "args", range, range, ParameterKind.ImplicitByRef);

        var type = Assert.IsInstanceOfType<VBResizableArrayType>(parameter.ResolvedType);
        Assert.AreEqual(VBVariantType.TypeInfo, type.ItemType);
    }
}
