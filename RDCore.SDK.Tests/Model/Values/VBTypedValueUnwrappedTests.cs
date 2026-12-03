using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Values.Intrinsic;

namespace RDCore.Tests.Model.Values;

/// <summary>
/// <see cref="RDCore.SDK.Model.Values.Abstract.VBTypedValue.Unwrapped"/>: the value a <c>Variant</c> holds, through every <c>Variant</c> that holds it,
/// and any other value as it is.
/// </summary>
[TestClass]
[TestCategory("RD-VBAL §2.5 Runtime Values")]
public sealed class VBTypedValueUnwrappedTests
{
    [TestMethod]
    public void AValueOfATypeOtherThanVariant_IsItself()
    {
        var value = new VBLongValue(5);

        Assert.AreSame(value, value.Unwrapped);
    }

    [TestMethod]
    public void AVariant_IsTheValueItHolds()
    {
        var held = new VBLongValue(5);

        Assert.AreSame(held, new VBVariantValue(held).Unwrapped);
    }

    [TestMethod]
    public void AVariantThatHoldsAVariant_IsTheValueTheInnermostOneHolds()
    {
        var held = new VBStringValue("x");

        Assert.AreSame(held, new VBVariantValue(new VBVariantValue(new VBVariantValue(held))).Unwrapped);
    }

    [TestMethod]
    public void AVariantThatHoldsAnArray_IsTheArray()
    {
        var array = new VBResizableArrayValue([(1, 3)], VBLongType.TypeInfo);

        Assert.AreSame(array, new VBVariantValue(array).Unwrapped);
    }
}
