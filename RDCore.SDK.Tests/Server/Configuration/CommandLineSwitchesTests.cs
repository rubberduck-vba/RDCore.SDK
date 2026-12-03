using RDCore.SDK.Server.Configuration;

namespace RDCore.Tests.Server.Configuration;

/// <summary>
/// The platform's on/off options are switches: <c>--unattended</c> is given without a value, and the option that follows it is its own, not its value.
/// </summary>
[TestClass]
public sealed class CommandLineSwitchesTests
{
    private const string Workspace = "C:/ws";

    [TestMethod]
    [DataRow("--unattended")]
    [DataRow("--verbose")]
    [DataRow("--unsafe-dev-mode")]
    public void ASwitch_FollowedByAnotherOption_IsNotAMistake(string option)
        => Assert.IsFalse(SdkCommandLine.TryAnswer([option, "--workspace", Workspace], out _));

    [TestMethod]
    [DataRow("--unattended")]
    [DataRow("--verbose")]
    [DataRow("--unsafe-dev-mode")]
    public void ASwitch_AfterAnotherOption_IsNotAMistake(string option)
        => Assert.IsFalse(SdkCommandLine.TryAnswer(["--workspace", Workspace, option], out _));

    [TestMethod]
    public void ASwitch_FollowedByAnotherOption_IsOnAndLeavesTheOtherItsValue()
    {
        var parsed = SdkCommandLine.Parse(["--unattended", "--verbose", "--unsafe-dev-mode", "--workspace", Workspace]);

        Assert.IsTrue(parsed.Unattended);
        Assert.IsTrue(parsed.Verbose);
        Assert.IsTrue(parsed.UnsafeDevMode);
        Assert.AreEqual(Workspace, parsed.WorkspaceUri);
    }

    [TestMethod]
    public void ASwitchNotGiven_OverridesNoSetting()
    {
        var overrides = SdkCommandLine.Parse(["--workspace", Workspace]).ToConfigurationOverrides().Select(entry => entry.Key).ToList();

        CollectionAssert.DoesNotContain(overrides, "Configuration:Server:Verbose");
        CollectionAssert.DoesNotContain(overrides, "Configuration:Server:UnsafeDevMode");
    }

    [TestMethod]
    public void AHelpRequest_FollowedByAnotherOption_IsAnsweredSuccessfully()
    {
        Assert.IsTrue(SdkCommandLine.TryAnswer(["--help", "--workspace", Workspace], out var exitCode));
        Assert.AreEqual(0, exitCode);
    }
}
