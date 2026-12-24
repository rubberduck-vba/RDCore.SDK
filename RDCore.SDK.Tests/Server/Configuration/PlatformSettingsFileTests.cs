using Microsoft.Extensions.Configuration;
using RDCore.SDK.Runtime;
using RDCore.SDK.Server.Configuration;
using System.IO.Abstractions.TestingHelpers;

namespace RDCore.Tests.Server.Configuration;

/// <summary>
/// Where the platform's settings file is looked for, and how a file that another program is saving is waited for.
/// </summary>
[TestClass]
public sealed class PlatformSettingsFileTests
{
    private const string FileName = "platform-settings.json";
    private const string BlocksNetwork = """{ "Configuration": { "Environment": { "ExecutionPolicy": { "Network": { "Mode": "Block" } } } } }""";

    private readonly MockFileSystem _files = new();

    private string SettingsPath => _files.Path.GetFullPath($"/platform/{FileName}");

    // the file as a program that saves it leaves it for a moment, and as it is once saved.
    private void Put(string state)
    {
        // a file that is held can't be replaced, in this file system either.
        if (_files.GetFile(SettingsPath) is { } held)
        {
            held.AllowedFileShare = FileShare.ReadWrite;
        }

        if (state is "gone")
        {
            _files.RemoveFile(SettingsPath);
            return;
        }

        var content = state switch { "empty" => string.Empty, "half saved" => BlocksNetwork[..40], _ => BlocksNetwork };
        _files.AddFile(SettingsPath, new MockFileData(content) { AllowedFileShare = state is "held" ? FileShare.None : FileShare.ReadWrite });
    }

    [TestMethod]
    [DataRow("held,saved")]
    [DataRow("empty,saved")]
    [DataRow("half saved,saved")]
    [DataRow("held,gone,empty,half saved,saved")]
    public void AFileThatIsBeingSaved_IsReadOnceItIsSaved(string states)
    {
        var next = new Queue<string>(states.Split(','));
        Put(next.Dequeue());

        var policy = SdkExecutionPolicyOptions.ReadFromFile(SettingsPath, _files, _ => Put(next.Dequeue()), out _);

        Assert.AreEqual(ExecutionPolicyMode.Block, policy.Network.Mode);
        Assert.IsEmpty(next);
    }

    [TestMethod]
    [DataRow("held")]
    [DataRow("empty")]
    [DataRow("half saved")]
    public void AFileThatStaysUnreadable_IsRefused_AfterFourTenthsOfASecond(string state)
    {
        Put(state);
        var waited = TimeSpan.Zero;

        Assert.ThrowsExactly<InvalidDataException>(() => SdkExecutionPolicyOptions.ReadFromFile(SettingsPath, _files, time => waited += time, out _));

        Assert.AreEqual(TimeSpan.FromMilliseconds(400), waited);
    }

    [TestMethod]
    public void AFileThatIsNotThere_IsNotWaitedFor()
    {
        _ = SdkExecutionPolicyOptions.ReadFromFile(SettingsPath, _files, _ => Assert.Fail("waited"), out _);
    }

    // the current folder of the file system is another one.
    [TestMethod]
    public void ARelativePath_IsInTheFolderOfTheApplication()
    {
        _files.AddFile(_files.Path.Combine(AppContext.BaseDirectory, FileName), new MockFileData(BlocksNetwork));

        var policy = SdkExecutionPolicyOptions.ReadFromFile(FileName, _files, _ => { }, out _);
        var configuration = new ConfigurationBuilder().AddPlatformSettingsFile(FileName, SettingsSchema.Platform, _files, _ => { }).Build();

        Assert.AreEqual(ExecutionPolicyMode.Block, policy.Network.Mode);
        Assert.AreEqual("Block", configuration["Configuration:Environment:ExecutionPolicy:Network:Mode"]);
    }

    [TestMethod]
    public void ARelativePath_IsInTheBasePathOfTheConfiguration_WhenItHasOne()
    {
        _files.AddFile(SettingsPath, new MockFileData(BlocksNetwork));

        var configuration = new ConfigurationBuilder()
            .AddPlatformSettingsFile(FileName, SettingsSchema.Platform, _files, _ => { }, _files.Path.GetDirectoryName(SettingsPath)).Build();

        Assert.AreEqual("Block", configuration["Configuration:Environment:ExecutionPolicy:Network:Mode"]);
    }
}
