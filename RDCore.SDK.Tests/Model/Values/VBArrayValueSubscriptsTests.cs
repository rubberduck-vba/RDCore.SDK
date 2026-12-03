using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Values.Intrinsic;

namespace RDCore.Tests.Model.Values;

/// <summary>
/// <see cref="VBArrayValue.Subscripts"/> lists the subscripts of every element, the last dimension fastest, and <see cref="VBArrayValue.Bounds"/> writes the
/// bounds as a <c>Dim</c> declares them.
/// </summary>
[TestClass]
[TestCategory("RD-VBAL §2.5 Runtime Values")]
public sealed class VBArrayValueSubscriptsTests
{
    private static string Written(IEnumerable<int[]> subscripts) => string.Join(" ", subscripts.Select(each => $"({string.Join(",", each)})"));

    [TestMethod]
    public void TheSubscriptsOfATwoDimensionalArray_VaryTheLastDimensionFastest()
    {
        var array = new VBFixedSizeArrayValue([(1, 2), (0, 2)], VBLongType.TypeInfo);

        Assert.AreEqual("(1,0) (1,1) (1,2) (2,0) (2,1) (2,2)", Written(array.Subscripts()));
    }

    [TestMethod]
    public void EverySubscript_ReadsAnElement_AndThereIsOneForEachElement()
    {
        var array = new VBFixedSizeArrayValue([(-1, 1), (3, 4), (0, 1)], VBLongType.TypeInfo);

        var subscripts = array.Subscripts().ToArray();

        Assert.AreEqual(array.Length, subscripts.Length);
        Assert.AreEqual(array.Length, subscripts.Select(each => array.IndexOf(each)).Distinct().Count(index => index >= 0));
    }

    [TestMethod]
    public void EachArrayOfSubscripts_IsANewOne()
    {
        var array = new VBFixedSizeArrayValue([(0, 1)], VBLongType.TypeInfo);

        var subscripts = array.Subscripts().ToArray();

        Assert.AreEqual("(0) (1)", Written(subscripts));
    }

    [TestMethod]
    public void AnUninitializedArray_HasNoSubscripts_AndEmptyBounds()
    {
        var array = new VBResizableArrayValue([], VBLongType.TypeInfo);

        Assert.IsFalse(array.IsInitialized, "the premise: the array has no dimension");
        Assert.AreEqual(0, array.Subscripts().Count());
        Assert.AreEqual("()", array.Bounds);
    }

    [TestMethod]
    public void AnArrayWithADimensionOfNoElement_HasNoSubscripts()
    {
        var array = new VBResizableArrayValue([(1, 3), (0, -1)], VBLongType.TypeInfo);

        Assert.AreEqual(0, array.Subscripts().Count());
    }

    [TestMethod]
    public void TheBounds_AreWrittenAsADimDeclaresThem_OutermostFirst()
    {
        var array = new VBFixedSizeArrayValue([(1, 3), (-2, 0)], VBLongType.TypeInfo);

        Assert.AreEqual("(1 To 3, -2 To 0)", array.Bounds);
    }
}
