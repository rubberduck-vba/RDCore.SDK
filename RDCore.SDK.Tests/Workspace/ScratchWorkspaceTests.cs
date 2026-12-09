using System.Globalization;
using System.IO.Abstractions.TestingHelpers;
using RDCore.SDK.Workspace;

namespace RDCore.Tests.Workspace;

/// <summary>
/// The workspace a process makes for itself when it is given none: one empty folder for each process, under the temporary folder, gone once the process is
/// done with it.
/// </summary>
[TestClass]
public sealed class ScratchWorkspaceTests
{
    private readonly MockFileSystem _files = new();

    private string OfThisProcess => _files.Path.Combine(ScratchWorkspace.Folder(_files), Environment.ProcessId.ToString(CultureInfo.InvariantCulture));

    [TestMethod]
    public void AProcessesScratchWorkspace_IsAnEmptyFolderNamedForIt_WhatAKilledProcessOfItsIdLeftThereDeleted()
    {
        _files.AddFile(_files.Path.Combine(OfThisProcess, ".rdproj"), new MockFileData("{ \"Name\": \"Left\" }"));
        _files.AddFile(_files.Path.Combine(OfThisProcess, "Module1.bas"), new MockFileData("Sub Main()\r\nEnd Sub"));

        using var scratch = ScratchWorkspace.Create(_files);

        Assert.AreEqual(OfThisProcess, scratch.Root);
        Assert.IsTrue(_files.Directory.Exists(scratch.Root));
        Assert.IsEmpty(_files.Directory.EnumerateFileSystemEntries(scratch.Root));
    }

    [TestMethod]
    public void AScratchWorkspace_IsGoneOnceDisposedOf_AndADisposalAgainDoesNothing()
    {
        var scratch = ScratchWorkspace.Create(_files);
        _files.AddFile(_files.Path.Combine(scratch.Root, ".rdproj"), new MockFileData("{}"));

        scratch.Dispose();
        scratch.Dispose();

        Assert.IsFalse(_files.Directory.Exists(scratch.Root));
        Assert.IsTrue(_files.Directory.Exists(ScratchWorkspace.Folder(_files)), "the folder of every process's stays");
    }

    // a folder directly under the scratch workspaces' folder is one, this process's or another's; nothing else is.
    [TestMethod]
    [DataRow("4242", true, DisplayName = "another process's")]
    [DataRow("4242/Sub", false, DisplayName = "a folder in one")]
    [DataRow("", false, DisplayName = "the folder of every process's")]
    public void AFolder_IsAScratchWorkspace_OnlyDirectlyUnderTheirFolder(string under, bool expected)
        => Assert.AreEqual(expected, ScratchWorkspace.Is(_files, _files.Path.Combine(ScratchWorkspace.Folder(_files), under)));

    [TestMethod]
    public void AFolderOfTheUsers_IsNoScratchWorkspace()
        => Assert.IsFalse(ScratchWorkspace.Is(_files, _files.Path.Combine(_files.Path.GetTempPath(), "Projects", "4242")));
}
