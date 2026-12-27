using RDCore.SDK.Workspace.Forms;

namespace RDCore.Tests.Workspace.Forms;

[TestClass]
public sealed class LengthUnitsTests
{
    [TestMethod]
    [DataRow(100d, 6.666666666666667, DisplayName = "keeps its fraction")]
    [DataRow(-30d, -2d, DisplayName = "negative")]
    public void TwipsToPixels_Divides_ByFifteen(double twips, double pixels)
        => Assert.AreEqual(pixels, LengthUnits.TwipsToPixels(twips));

    [TestMethod]
    public void EveryConversion_GivesItsUnitsFactor()
    {
        Assert.AreEqual(150d, LengthUnits.PixelsToTwips(10));
        Assert.AreEqual(96d, LengthUnits.PointsToPixels(72));
        Assert.AreEqual(72d, LengthUnits.PixelsToPoints(96));
        Assert.AreEqual(192d, LengthUnits.InchesToPixels(2));
        Assert.AreEqual(2d, LengthUnits.PixelsToInches(192));
        Assert.AreEqual(0.5, LengthUnits.PixelsToTwips(1d / 30));
    }

    [TestMethod]
    public void APastADoubleLength_IsInfinity()
        => Assert.AreEqual(double.PositiveInfinity, LengthUnits.InchesToPixels(1e308));
}
