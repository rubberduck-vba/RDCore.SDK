using RDCore.SDK.Runtime;
using RDCore.SDK.Server.Configuration;

namespace RDCore.Tests.Server.Configuration;

/// <summary>
/// <see cref="SdkExecutionPolicyOptions.ReadFrom"/> reads the execution policy out of a platform settings file, for a host that runs a program under the
/// policy of the platform it is deployed with.
/// </summary>
[TestClass]
public sealed class ReadExecutionPolicyFileTests
{
    private string _folder = null!;

    private string File_ => Path.Combine(_folder, "platform-settings.json");

    [TestInitialize]
    public void CreateFolder()
    {
        _folder = Path.Combine(Path.GetTempPath(), "RDCore", $"read-policy-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_folder);
    }

    [TestCleanup]
    public void DeleteFolder() => Directory.Delete(_folder, recursive: true);

    private ExecutionPolicy Read(string policySection, out IReadOnlyList<ExecutionPolicyIssue> issues)
    {
        File.WriteAllText(File_, $$"""{ "Configuration": { "Environment": { "ExecutionPolicy": { {{policySection}} } } } }""");
        return SdkExecutionPolicyOptions.ReadFrom(File_, out issues);
    }

    [TestMethod]
    public void AFileThatBlocksACategory_GivesAPolicyThatBlocksIt_AndOnlyIt()
    {
        var policy = Read("\"ProcessLaunch\": { \"Mode\": \"Block\" }, \"Environment\": { \"Mode\": \"Halt\", \"Audit\": \"All\" }", out var issues);

        Assert.AreEqual(ExecutionPolicyMode.Block, policy.ProcessLaunch.Mode);
        Assert.AreEqual(ExecutionPolicyMode.Halt, policy.Environment.Mode);
        Assert.AreEqual(ExecutionAuditLevel.All, policy.Environment.Audit);
        Assert.AreEqual(ExecutionPolicyMode.Allow, policy.Automation.Mode);
        Assert.AreEqual(ExecutionPolicyMode.Allow, policy.FileSystemRead.Mode);
        Assert.IsEmpty(issues);
    }

    [TestMethod]
    public void ARuleOfALibraryThatIsLessStrict_IsOneIssue_AndTheRuleItIsUnderApplies()
    {
        var policy = Read("\"LibraryImports\": { \"Mode\": \"Block\", \"Rules\": { \"kernel32\": { \"Mode\": \"Allow\" } } }", out var issues);

        Assert.HasCount(1, issues);
        Assert.AreEqual(ExecutionPolicyIssueKind.LessStrict, issues[0].Kind);
        Assert.AreEqual(ExecutionPolicyMode.Block, policy.RuleFor(ExecutionCategory.LibraryImports, new ExecutionTarget("kernel32", null)).Mode);
    }

    [TestMethod]
    public void ATrustedLibrary_IsKeptInThePolicy()
    {
        var policy = Read("\"LibraryImports\": { \"TrustedLibraries\": [ \"mylib\" ] }", out var issues);

        Assert.IsEmpty(issues);
        Assert.IsTrue(policy.Trusts(new ExecutionTarget("mylib", null)));
    }

    [TestMethod]
    public void AFileThatIsNotThere_AllowsEverything_WithNoIssue()
    {
        var policy = SdkExecutionPolicyOptions.ReadFrom(Path.Combine(_folder, "missing", "platform-settings.json"), out var issues);

        Assert.IsEmpty(issues);
        Assert.AreEqual(ExecutionPolicy.Default.ProcessLaunch, policy.ProcessLaunch);
        Assert.AreEqual(ExecutionPolicy.Default.Environment, policy.Environment);
        Assert.AreEqual(ExecutionPolicy.Default.LibraryImports, policy.LibraryImports);
    }

    [TestMethod]
    public void AFileThatIsNotJson_IsIgnoredAsThePlatformIgnoresIt()
    {
        File.WriteAllText(File_, "{ \"Configuration\": { not json");

        var policy = SdkExecutionPolicyOptions.ReadFrom(File_, out var issues);

        Assert.IsEmpty(issues);
        Assert.AreEqual(ExecutionPolicyMode.Allow, policy.ProcessLaunch.Mode);
    }

    [TestMethod]
    public void APathThatIsEmpty_Throws() =>
        Assert.ThrowsExactly<ArgumentException>(() => SdkExecutionPolicyOptions.ReadFrom("", out _));
}
