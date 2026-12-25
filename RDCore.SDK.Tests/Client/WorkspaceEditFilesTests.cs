using NSubstitute;
using OmniSharp.Extensions.LanguageServer.Protocol;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using RDCore.SDK.Client;
using RDCore.SDK.Workspace;
using System.Globalization;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using System.Text;
using Range = OmniSharp.Extensions.LanguageServer.Protocol.Models.Range;

namespace RDCore.SDK.Tests.Client;

/// <summary>
/// A workspace edit applied to the files on disk, whole or not at all: each file edited in its own encoding, renamed and deleted where the edit says, a change
/// that cannot be made refusing the edit before anything is touched, and a failure undoing what was done before it.
/// </summary>
[TestClass]
public sealed class WorkspaceEditFilesTests
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "rdcore-workspace-edit-files");
    private static readonly string Ansi = Path.Combine(Folder, "Module1.bas");
    private static readonly string Utf8 = Path.Combine(Folder, "Class1.cls");

    private static readonly Encoding Windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
    private static readonly byte[] AnsiBytes = Windows1252.GetBytes("Public Sub Café()\r\nEnd Sub\r\n");
    private static readonly byte[] Utf8Bytes = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("Public Name As String\nPublic Thé As String\n")];

    private static MockFileSystem Files() => new(new Dictionary<string, MockFileData> { [Ansi] = new(AnsiBytes), [Utf8] = new(Utf8Bytes) });

    private static WorkspaceEditFiles Applier(MockFileSystem files) => new(files, ModuleFileText.DefaultAnsiCodePage);

    private static TextDocumentEdit EditOf(string path, int? version, int line, int from, int to, string with) => new()
    {
        TextDocument = new OptionalVersionedTextDocumentIdentifier { Uri = DocumentUri.FromFileSystemPath(path), Version = version },
        Edits = new TextEditContainer(new TextEdit { Range = new Range(line, from, line, to), NewText = with }),
    };

    private static WorkspaceEdit Of(params WorkspaceEditDocumentChange[] changes) => new() { DocumentChanges = new Container<WorkspaceEditDocumentChange>(changes) };

    // a client that has opened no document.
    private static int? NoneOpen(DocumentUri uri) => null;

    private static string[] Paths(IEnumerable<string> paths) => [.. paths.Select(path => DocumentUri.FromFileSystemPath(path).ToString())];

    private static readonly string Renamed = Path.Combine(Folder, "Module2.bas");

    private static WorkspaceEditDocumentChange Rename(string from, string to, RenameFileOptions? options = null)
        => new(new RenameFile { OldUri = DocumentUri.FromFileSystemPath(from), NewUri = DocumentUri.FromFileSystemPath(to), Options = options });

    private static WorkspaceEditDocumentChange Delete(string path) => new(new DeleteFile { Uri = DocumentUri.FromFileSystemPath(path) });

    // a path as the applier reads it from a document URI.
    private static string OnDisk(string path) => DocumentUri.FromFileSystemPath(path).GetFileSystemPath();

    // the files there are: none set aside, none written beside one.
    private static string[] FilesIn(MockFileSystem files) => [.. files.AllFiles.Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    [TestMethod]
    public async Task ARenamedFile_IsEditedWhereTheEditLeavesIt()
    {
        var files = Files();

        var result = await Applier(files).ApplyAsync(Of(Rename(Ansi, Renamed), EditOf(Renamed, null, 0, 11, 15, "Thé")), NoneOpen, CancellationToken.None);

        Assert.IsTrue(result.Applied, result.FailureReason);
        CollectionAssert.AreEqual(Paths([Renamed]), Paths(result.Written));
        CollectionAssert.AreEqual(Windows1252.GetBytes("Public Sub Thé()\r\nEnd Sub\r\n"), files.File.ReadAllBytes(Renamed));
        CollectionAssert.AreEqual(new[] { "Class1.cls", "Module2.bas" }, FilesIn(files));
    }

    [TestMethod]
    public async Task ATextEditedBeforeAndAfterItsFileIsRenamed_HasBothEdits()
    {
        var files = Files();

        var result = await Applier(files).ApplyAsync(
            Of(EditOf(Ansi, null, 0, 11, 15, "Thé"), Rename(Ansi, Renamed), EditOf(Renamed, null, 1, 0, 3, "end")), NoneOpen, CancellationToken.None);

        Assert.IsTrue(result.Applied, result.FailureReason);
        CollectionAssert.AreEqual(Paths([Renamed]), Paths(result.Written));
        CollectionAssert.AreEqual(Windows1252.GetBytes("Public Sub Thé()\r\nend Sub\r\n"), files.File.ReadAllBytes(Renamed));
    }

    [TestMethod]
    public async Task ATextEditedInAFileThatARenameOverwrites_GoesWithIt()
    {
        var files = Files();

        var result = await Applier(files).ApplyAsync(
            Of(EditOf(Utf8, null, 1, 7, 10, "Café"), Rename(Ansi, Utf8, new RenameFileOptions { Overwrite = true }),
                EditOf(Utf8, null, 0, 11, 15, "Thé")), NoneOpen, CancellationToken.None);

        Assert.IsTrue(result.Applied, result.FailureReason);
        CollectionAssert.AreEqual(Windows1252.GetBytes("Public Sub Thé()\r\nEnd Sub\r\n"), files.File.ReadAllBytes(Utf8));
    }

    [TestMethod]
    public async Task ADeletedFile_IsGone_AndNothingIsLeftBesideIt()
    {
        var files = Files();

        var result = await Applier(files).ApplyAsync(Of(EditOf(Ansi, null, 0, 11, 15, "Thé"), Delete(Utf8)), NoneOpen, CancellationToken.None);

        Assert.IsTrue(result.Applied, result.FailureReason);
        CollectionAssert.AreEqual(new[] { "Module1.bas" }, FilesIn(files));
    }

    [TestMethod]
    [DataRow(true, false, DisplayName = "overwrite")]
    [DataRow(false, true, DisplayName = "ignore if it exists")]
    public async Task ARenameOverAFileThatExists_IsMade_OnlyAsTheEditSays(bool overwrite, bool ignoreIfExists)
    {
        var files = Files();

        var result = await Applier(files).ApplyAsync(
            Of(Rename(Utf8, Ansi, new RenameFileOptions { Overwrite = overwrite, IgnoreIfExists = ignoreIfExists })), NoneOpen, CancellationToken.None);

        Assert.IsTrue(result.Applied, result.FailureReason);
        CollectionAssert.AreEqual(overwrite ? Utf8Bytes : AnsiBytes, files.File.ReadAllBytes(Ansi));
        CollectionAssert.AreEqual(overwrite ? new[] { "Module1.bas" } : ["Class1.cls", "Module1.bas"], FilesIn(files));
    }

    [TestMethod]
    public async Task AWriteThatFails_PutsBackTheTextsWrittenBeforeIt()
    {
        var files = Files();
        files.File.SetAttributes(Utf8, FileAttributes.ReadOnly);

        var result = await Applier(files).ApplyAsync(Of(EditOf(Ansi, null, 0, 11, 15, "Thé"), EditOf(Utf8, null, 1, 7, 10, "Café")), NoneOpen, CancellationToken.None);

        Assert.IsFalse(result.Applied);
        Assert.AreEqual(1, result.FailedChange);
        Assert.AreEqual(0, result.Written.Count, "everything was put back");
        CollectionAssert.AreEqual(AnsiBytes, files.File.ReadAllBytes(Ansi));
        CollectionAssert.AreEqual(Utf8Bytes, files.File.ReadAllBytes(Utf8));
        CollectionAssert.AreEqual(new[] { "Class1.cls", "Module1.bas" }, FilesIn(files));
    }

    [TestMethod]
    public async Task ARenameThatFails_ReversesTheRenamesBeforeIt_AndGivesBackAFileDeletedBeforeIt()
    {
        var files = Files();

        var result = await Applier(files).ApplyAsync(
            Of(Delete(Utf8), Rename(Ansi, Renamed), Rename(Renamed, Path.Combine(Folder, "Missing", "Module3.bas"))), NoneOpen, CancellationToken.None);

        Assert.IsFalse(result.Applied);
        Assert.AreEqual(2, result.FailedChange);
        CollectionAssert.AreEqual(AnsiBytes, files.File.ReadAllBytes(Ansi));
        CollectionAssert.AreEqual(Utf8Bytes, files.File.ReadAllBytes(Utf8));
        CollectionAssert.AreEqual(new[] { "Class1.cls", "Module1.bas" }, FilesIn(files));
    }

    [TestMethod]
    public async Task AFailureWhoseUndoFails_SaysWhichFilesWereNotPutBack()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var third = Path.Combine(Folder, "Module3.bas");
        var (from, to, last) = (OnDisk(Ansi), OnDisk(Renamed), OnDisk(third));
        var files = Substitute.For<IFileSystem>();
        files.File.Exists(from).Returns(true);
        files.File.When(file => file.Move(to, last)).Throw(new IOException("The disk is full."));
        files.File.When(file => file.Move(to, from)).Throw(new IOException("The file is in use."));

        var result = await new WorkspaceEditFiles(files, ModuleFileText.DefaultAnsiCodePage)
            .ApplyAsync(Of(Rename(Ansi, Renamed), Rename(Renamed, third)), NoneOpen, CancellationToken.None);

        Assert.IsFalse(result.Applied);
        Assert.AreEqual(1, result.FailedChange);
        CollectionAssert.AreEqual(new[] { from }, result.Written.ToArray());
        Assert.AreEqual(
            $"'{to}' could not be renamed to '{last}': The disk is full. "
            + $"What the edit had done is undone, except in these files, which could not be put back as they were: {from}",
            result.FailureReason);
    }

    [TestMethod]
    public async Task AFailureWhoseUndoIsMade_SaysTheEditIsUndone()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var files = Files();
        files.File.SetAttributes(Utf8, FileAttributes.ReadOnly);

        var result = await Applier(files).ApplyAsync(Of(EditOf(Utf8, null, 1, 7, 10, "Café")), NoneOpen, CancellationToken.None);

        Assert.IsFalse(result.Applied);
        StringAssert.StartsWith(result.FailureReason, $"'{OnDisk(Utf8)}' could not be written: ");
        StringAssert.EndsWith(result.FailureReason, " What the edit had done is undone.");
    }

    // a file is deleted for good only once every change was made: undoing the edit never loses it.
    [TestMethod]
    public async Task ADelete_IsMadeForGoodLast_AWriteThatFailsAfterItGivesTheFileBack()
    {
        var files = Files();
        files.File.SetAttributes(Ansi, FileAttributes.ReadOnly);

        var result = await Applier(files).ApplyAsync(Of(Delete(Utf8), EditOf(Ansi, null, 0, 11, 15, "Thé")), NoneOpen, CancellationToken.None);

        Assert.IsFalse(result.Applied);
        Assert.AreEqual(1, result.FailedChange);
        CollectionAssert.AreEqual(Utf8Bytes, files.File.ReadAllBytes(Utf8));
        CollectionAssert.AreEqual(new[] { "Class1.cls", "Module1.bas" }, FilesIn(files));
    }

    [TestMethod]
    public void TheCapability_IsWhatTheApplierTakes()
    {
        var capability = WorkspaceEditFiles.Capability;

        Assert.IsTrue(capability.DocumentChanges);
        CollectionAssert.AreEquivalent(
            new[] { ResourceOperationKind.Create, ResourceOperationKind.Rename, ResourceOperationKind.Delete }, capability.ResourceOperations!.ToArray());
        Assert.AreEqual(FailureHandlingKind.Undo, capability.FailureHandling);
    }

    private static readonly string Created = Path.Combine(Folder, "Module3.xaml");

    private static WorkspaceEditDocumentChange Create(string path, CreateFileOptions? options = null)
        => new(new CreateFile { Uri = DocumentUri.FromFileSystemPath(path), Options = options });

    [TestMethod]
    public async Task ACreatedFile_IsEmpty_OrHasTheTextTheEditGivesIt_InUtf8()
    {
        var files = Files();

        var result = await Applier(files).ApplyAsync(
            Of(Create(Created), EditOf(Created, null, 0, 0, 0, "<Grid x:Name=\"Thé\"/>\r\n"), Create(Path.Combine(Folder, "Empty.xaml"))),
            NoneOpen, CancellationToken.None);

        Assert.IsTrue(result.Applied, result.FailureReason);
        CollectionAssert.AreEqual(Paths([Created]), Paths(result.Written));
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes("<Grid x:Name=\"Thé\"/>\r\n"), files.File.ReadAllBytes(Created));
        Assert.AreEqual(0, files.File.ReadAllBytes(Path.Combine(Folder, "Empty.xaml")).Length);
        CollectionAssert.AreEqual(new[] { "Class1.cls", "Empty.xaml", "Module1.bas", "Module3.xaml" }, FilesIn(files));
    }

    // the form port's edit: rename the .frm, edit it, create the .xaml with its text, delete the .frx.
    [TestMethod]
    public async Task ARenameAnEditACreateAndADelete_AreMadeInOrder_AsOneEdit()
    {
        var files = Files();

        var result = await Applier(files).ApplyAsync(
            Of(Rename(Ansi, Renamed), EditOf(Renamed, null, 0, 11, 15, "Thé"), Create(Created), EditOf(Created, null, 0, 0, 0, "<Grid/>"), Delete(Utf8)),
            NoneOpen, CancellationToken.None);

        Assert.IsTrue(result.Applied, result.FailureReason);
        CollectionAssert.AreEquivalent(Paths([Renamed, Created]), Paths(result.Written));
        CollectionAssert.AreEqual(Windows1252.GetBytes("Public Sub Thé()\r\nEnd Sub\r\n"), files.File.ReadAllBytes(Renamed));
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes("<Grid/>"), files.File.ReadAllBytes(Created));
        CollectionAssert.AreEqual(new[] { "Module2.bas", "Module3.xaml" }, FilesIn(files));
    }

    [TestMethod]
    [DataRow(true, false, DisplayName = "overwrite")]
    [DataRow(true, true, DisplayName = "overwrite wins over ignore if it exists")]
    [DataRow(false, true, DisplayName = "ignore if it exists")]
    public async Task ACreateOverAFileThatExists_IsMade_OnlyAsTheEditSays(bool overwrite, bool ignoreIfExists)
    {
        var files = Files();

        var result = await Applier(files).ApplyAsync(
            Of(Create(Ansi, new CreateFileOptions { Overwrite = overwrite, IgnoreIfExists = ignoreIfExists }), EditOf(Ansi, null, 0, 0, 0, "' ")),
            NoneOpen, CancellationToken.None);

        Assert.IsTrue(result.Applied, result.FailureReason);
        CollectionAssert.AreEqual(
            overwrite ? Encoding.UTF8.GetBytes("' ") : Windows1252.GetBytes("' Public Sub Café()\r\nEnd Sub\r\n"), files.File.ReadAllBytes(Ansi));
        CollectionAssert.AreEqual(new[] { "Class1.cls", "Module1.bas" }, FilesIn(files));
    }

    [TestMethod]
    public async Task ACreateOverAFileThatExists_WithNoOption_RefusesTheEdit()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var files = Files();

        var result = await Applier(files).ApplyAsync(Of(Create(Created), Create(Ansi, new CreateFileOptions())), NoneOpen, CancellationToken.None);

        Assert.IsFalse(result.Applied);
        Assert.AreEqual(1, result.FailedChange);
        var messages = new System.Resources.ResourceManager("RDCore.SDK.Workspace.WorkspaceFileMessages", typeof(WorkspaceEditFiles).Assembly);
        var expected = string.Format(CultureInfo.CurrentUICulture, messages.GetString("CreateExists", CultureInfo.CurrentUICulture)!, OnDisk(Ansi));
        Assert.AreEqual(expected, result.FailureReason);
        CollectionAssert.AreEqual(new[] { "Class1.cls", "Module1.bas" }, FilesIn(files));
    }

    [TestMethod]
    public async Task AWriteThatFails_RemovesTheFilesCreatedBeforeIt_AndGivesBackTheOneTheyReplaced()
    {
        var files = Files();
        files.File.SetAttributes(Utf8, FileAttributes.ReadOnly);

        var result = await Applier(files).ApplyAsync(
            Of(Create(Created), Create(Ansi, new CreateFileOptions { Overwrite = true }), EditOf(Utf8, null, 1, 7, 10, "Café")),
            NoneOpen, CancellationToken.None);

        Assert.IsFalse(result.Applied);
        Assert.AreEqual(2, result.FailedChange);
        CollectionAssert.AreEqual(AnsiBytes, files.File.ReadAllBytes(Ansi));
        CollectionAssert.AreEqual(new[] { "Class1.cls", "Module1.bas" }, FilesIn(files));
    }

    [TestMethod]
    public async Task AnEdit_IsWrittenToEachFile_InItsEncoding_AndSaysWhichFilesItWrote()
    {
        var files = Files();

        var result = await Applier(files).ApplyAsync(Of(
            EditOf(Ansi, null, 0, 11, 15, "Thé"),
            EditOf(Utf8, null, 1, 7, 10, "Café"),
            EditOf(Ansi, null, 1, 0, 0, "' é\r\n")), NoneOpen, CancellationToken.None);

        Assert.IsTrue(result.Applied, result.FailureReason);
        CollectionAssert.AreEqual(Paths([Ansi, Utf8]), Paths(result.Written));
        CollectionAssert.AreEqual(Windows1252.GetBytes("Public Sub Thé()\r\n' é\r\nEnd Sub\r\n"), files.File.ReadAllBytes(Ansi));
        CollectionAssert.AreEqual((byte[])[0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("Public Name As String\nPublic Café As String\n")], files.File.ReadAllBytes(Utf8));
        Assert.IsTrue(result.ToResponse().Applied);
    }

    [TestMethod]
    public async Task AnEditOfChanges_IsWrittenToo()
    {
        var files = Files();
        var edit = new WorkspaceEdit
        {
            Changes = new Dictionary<DocumentUri, IEnumerable<TextEdit>>
            {
                [DocumentUri.FromFileSystemPath(Ansi)] = [new TextEdit { Range = new Range(0, 11, 0, 15), NewText = "Thé" }],
            },
        };

        var result = await Applier(files).ApplyAsync(edit, NoneOpen, CancellationToken.None);

        Assert.IsTrue(result.Applied, result.FailureReason);
        CollectionAssert.AreEqual(Windows1252.GetBytes("Public Sub Thé()\r\nEnd Sub\r\n"), files.File.ReadAllBytes(Ansi));
    }

    [TestMethod]
    public async Task AChangeThatCannotBeMade_RefusesTheEdit_AndNoFileIsWritten()
    {
        var cases = new (string Why, WorkspaceEdit Edit)[]
        {
            ("a version the client does not have", Of(EditOf(Ansi, null, 0, 11, 15, "Thé"), EditOf(Utf8, 3, 0, 0, 0, "x"))),
            ("a file that does not exist", Of(EditOf(Ansi, null, 0, 11, 15, "Thé"), EditOf(Path.Combine(Folder, "Gone.bas"), null, 0, 0, 0, "x"))),
            ("a character Windows-1252 cannot write", Of(EditOf(Utf8, null, 0, 0, 0, "' é\n"), EditOf(Ansi, null, 0, 0, 0, "' → "))),
            ("an edit of a line the text does not have", Of(EditOf(Utf8, null, 0, 0, 0, "x"), EditOf(Ansi, null, 9, 0, 0, "x"))),
            ("a file it creates over one that exists", Of(EditOf(Ansi, null, 0, 11, 15, "Thé"), Create(Utf8))),
            ("a file it creates over a folder", Of(EditOf(Ansi, null, 0, 11, 15, "Thé"), Create(Folder, new CreateFileOptions { Overwrite = true }))),
            ("a folder it deletes", Of(EditOf(Ansi, null, 0, 11, 15, "Thé"), Delete(Folder))),
            ("a file it renames over another", Of(EditOf(Ansi, null, 0, 11, 15, "Thé"), Rename(Utf8, Ansi))),
            ("a file it renames that does not exist", Of(Rename(Ansi, Renamed), Rename(Ansi, Utf8))),
        };

        foreach (var (why, edit) in cases)
        {
            var files = Files();

            var result = await Applier(files).ApplyAsync(edit, NoneOpen, CancellationToken.None);

            Assert.IsFalse(result.Applied, why);
            Assert.AreEqual(1, result.FailedChange, why);
            Assert.IsFalse(string.IsNullOrWhiteSpace(result.FailureReason), why);
            Assert.AreEqual(0, result.Written.Count, why);
            CollectionAssert.AreEqual(AnsiBytes, files.File.ReadAllBytes(Ansi), why);
            CollectionAssert.AreEqual(Utf8Bytes, files.File.ReadAllBytes(Utf8), why);
        }
    }

    [TestMethod]
    public async Task AChangeOfTheVersionTheClientHas_IsMade()
    {
        var files = Files();

        var result = await Applier(files).ApplyAsync(Of(EditOf(Ansi, 4, 0, 11, 15, "Thé")), uri => 4, CancellationToken.None);

        Assert.IsTrue(result.Applied, result.FailureReason);
    }
}
