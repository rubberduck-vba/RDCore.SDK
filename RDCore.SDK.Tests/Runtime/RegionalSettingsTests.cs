using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Runtime;

namespace RDCore.Tests.Runtime;

[TestClass]
public sealed class RegionalSettingsTests
{
    // a built program carries the settings it was built with as JSON: the settings themselves, and not the date formats made from them.
    [TestMethod]
    public void TheSettingsWrittenAsJson_AreReadBackAsTheSameSettings_WithoutTheDateFormatsMadeFromThem()
    {
        var settings = RegionalSettings.Default with { DecimalSymbol = ",", DigitGroupingSymbol = " ", ShortDatePattern = "yyyy-MM-dd" };

        var json = PlatformJson.Serialize(settings);
        var read = PlatformJson.Deserialize<RegionalSettings>(json);

        Assert.DoesNotContain(nameof(RegionalSettings.DateFormat), json, StringComparison.OrdinalIgnoreCase);
        Assert.AreEqual(settings, read);
        Assert.AreEqual("yyyy-MM-dd", read.DateFormat.ShortDatePattern);
    }
}
