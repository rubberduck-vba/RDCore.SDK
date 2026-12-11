using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using RDCore.SDK.Client;
using RDCore.SDK.Platform;
using RDCore.SDK.Server.Configuration;
using System.IO.Abstractions;

namespace RDCore.Tests.Client;

/// <summary>
/// A server of the platform starts with dynamic PGO off, which the environment host and the external host keep on; a value the user set is kept.
/// </summary>
// mutates the TieredPGO process environment variables, which a child's start info copies.
[TestClass]
[DoNotParallelize]
public sealed class RDCoreServerProcessDynamicPgoTests
{
    private const string Platforms = "RDCORE_TIEREDPGO";
    private const string Older = "COMPlus_TieredPGO";
    private const string Current = "DOTNET_TieredPGO";

    private static readonly string[] Variables = [Current, Older, Platforms];
    private readonly Dictionary<string, string?> _inherited = [];

    [TestInitialize]
    public void ClearTheVariables()
    {
        foreach (var name in Variables)
        {
            _inherited[name] = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    [TestCleanup]
    public void RestoreTheVariables()
    {
        foreach (var (name, value) in _inherited)
        {
            Environment.SetEnvironmentVariable(name, value);
        }
    }

    private static IDictionary<string, string?> ChildEnvironment(string? mode)
    {
        using var sut = new RDCoreServerProcess(new FileSystem(), Substitute.For<IPlatformEnvironment>(),
            Options.Create(new SdkAppOptions()), Substitute.For<ILogger<RDCoreServerProcess>>());
        return sut.CreateProcessStartInfo(Path.Combine(Path.GetTempPath(), "Server"), string.Empty, mode).Environment;
    }

    [TestMethod]
    public void AServer_StartsWithDynamicPgoOff_AsThePlatformsValue()
    {
        var environment = ChildEnvironment(mode: null);

        Assert.AreEqual("0", environment[Current]);
        Assert.IsTrue(environment.ContainsKey(Platforms));
    }

    [TestMethod]
    [DataRow(RDCoreServerProcess.HostMode)]
    [DataRow(RDCoreServerProcess.ExternalMode)]
    public void AHost_StartedByAServerWithThePlatformsValue_KeepsDynamicPgoOn(string mode)
    {
        Environment.SetEnvironmentVariable(Current, "0");
        Environment.SetEnvironmentVariable(Platforms, "1");

        var environment = ChildEnvironment(mode);

        Assert.IsFalse(environment.ContainsKey(Current));
        Assert.IsFalse(environment.ContainsKey(Platforms));
    }

    [TestMethod]
    [DataRow(null, Current)]
    [DataRow(RDCoreServerProcess.HostMode, Current)]
    [DataRow(RDCoreServerProcess.ExternalMode, Current)]
    [DataRow(null, Older)]
    [DataRow(RDCoreServerProcess.HostMode, Older)]
    public void AValueTheUserSet_IsKept(string? mode, string name)
    {
        Environment.SetEnvironmentVariable(name, "1");

        var environment = ChildEnvironment(mode);

        Assert.AreEqual("1", environment[name]);
        Assert.IsFalse(environment.ContainsKey(Platforms));
        if (name == Older)
        {
            Assert.IsFalse(environment.ContainsKey(Current));
        }
    }
}
