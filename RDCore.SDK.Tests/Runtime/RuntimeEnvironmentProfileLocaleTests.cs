using Microsoft.Extensions.Configuration;
using RDCore.SDK.Runtime;
using RDCore.SDK.Server.Configuration;
using System.Globalization;

namespace RDCore.Tests.Runtime;

/// <summary>
/// The locale of an environment is en-US unless its settings say otherwise, and never the machine's.
/// </summary>
[TestClass]
public sealed class RuntimeEnvironmentProfileLocaleTests
{
    private static SdkEnvironmentOptions OptionsWithLcid(string lcid)
    {
        var options = new SdkEnvironmentOptions();
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Lcid"] = lcid }).Build().Bind(options);
        return options;
    }

    [TestMethod]
    public void TheLcidOfUntouchedSettings_Is1033()
        => Assert.AreEqual(1033, new SdkEnvironmentOptions().Lcid);

    [TestMethod]
    public void TheDefaultProfile_IsEnUS()
        => Assert.AreEqual("en-US", RuntimeEnvironmentProfile.Default.Culture.Name);

    [TestMethod]
    public void TheProfileOfUntouchedSettings_IsEnUS()
        => Assert.AreEqual("en-US", RuntimeEnvironmentProfile.From(new SdkEnvironmentOptions()).Culture.Name);

    [TestMethod]
    public void AnLcidOfZeroThatIsSet_IsTheInvariantCulture()
        => Assert.AreSame(CultureInfo.InvariantCulture, RuntimeEnvironmentProfile.From(OptionsWithLcid("0")).Culture);

    [TestMethod]
    public void AnLcidThatIsSet_IsTheProfilesCulture()
        => Assert.AreEqual("fr-FR", RuntimeEnvironmentProfile.From(OptionsWithLcid("1036")).Culture.Name);
}
