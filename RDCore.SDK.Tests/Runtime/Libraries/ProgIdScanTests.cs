using System.IO.Abstractions.TestingHelpers;
using System.Text;
using RDCore.SDK.Runtime.Libraries;

namespace RDCore.Tests.Runtime.Libraries;

/// <summary>
/// A folder of description files looks a programmatic identifier up (<see cref="ILibrarySource.TryGetByProgId"/>) reading only the files whose text may
/// hold it (<see cref="ILibrarySource.TryGetCandidates"/>): a file that cannot is not read, which shows when it is one that cannot be read, and a
/// class <see cref="ProgIds.Matches"/> finds is found still, however the file writes its identifier.
/// </summary>
[TestClass]
public sealed class ProgIdScanTests
{
    private static readonly string Symbols = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "symbols");
    private static readonly DateTime Written = new(2026, 12, 12, 5, 0, 0, DateTimeKind.Utc);

    private static string Library(string name, string className, string progIdAsWritten) => $$"""
        { "formatVersion": {{LibraryJson.CurrentFormatVersion}}, "name": "{{name}}", "classes": [ { "name": "{{className}}", "progId": "{{progIdAsWritten}}" } ] }
        """;

    private static (MockFileSystem Files, DirectoryLibrarySource Source) Folder(params (string File, string Text)[] files)
    {
        var system = new MockFileSystem();
        system.Directory.CreateDirectory(Symbols);
        foreach (var (file, text) in files)
        {
            Write(system, file, text, Written);
        }

        return (system, new DirectoryLibrarySource(system, Symbols));
    }

    private static void Write(MockFileSystem files, string file, string text, DateTime writtenUtc)
    {
        var path = Path.Combine(Symbols, file);
        files.File.WriteAllText(path, text);
        files.File.SetLastWriteTimeUtc(path, writtenUtc);
    }

    // "Jet" is not the first part of the identifier, so the class is found only by the lookup through every library of the folder.
    [TestMethod]
    [DataRow("DAO.DBEngine.120", "DAO.DBEngine", DisplayName = "a class whose identifier names a version, by one that names none")]
    [DataRow("DAO.DBEngine.120", "dao.dbengine.120", DisplayName = "in another case")]
    [DataRow("DAO\\u002EDBEngine.120", "DAO.DBEngine", DisplayName = "the file escapes a '.'")]
    [DataRow("\\u0044AO.DBEngine.120", "dao.dbengine", DisplayName = "the file escapes a letter")]
    [DataRow("\\u0064AO.DBEngine.120", "DAO.DBEngine", DisplayName = "the file escapes a letter in another case")]
    [DataRow("Société.Chose.1", "société.chose", DisplayName = "an identifier of a character outside ASCII")]
    [DataRow("Kelvin.Thing.1", "Kelvin.Thing", DisplayName = "an identifier of a character outside ASCII that lowers to one in it")]
    public void AClassTheIdentifierMatches_IsFound_HoweverTheFileWritesIt(string described, string written)
    {
        var (_, source) = Folder(("Jet.json", Library("Jet", "DBEngine", described)));
        Assert.IsTrue(((ILibrarySource)source).TryGetByProgId(written, out var library, out var found));
        Assert.AreEqual("Jet", library.Name);
        Assert.AreEqual("DBEngine", found.Name);
    }

    // a description is read in the encoding its byte order mark says, so its bytes are not the identifier's UTF-8 ones.
    [TestMethod]
    [DataRow("utf-16")]
    [DataRow("utf-16BE")]
    [DataRow("utf-32BE")]
    public void AClassOfADescriptionInAnotherEncoding_IsFound(string encoding)
    {
        var text = Encoding.GetEncoding(encoding);
        var files = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            [Path.Combine(Symbols, "Jet.json")] = new([.. text.GetPreamble(), .. text.GetBytes(Library("Jet", "DBEngine", "DAO.DBEngine.120"))]),
        });

        Assert.IsTrue(((ILibrarySource)new DirectoryLibrarySource(files, Symbols)).TryGetByProgId("DAO.DBEngine", out var library, out _));
        Assert.AreEqual("Jet", library.Name);
    }

    [TestMethod]
    public void AFileThatCannotHaveTheClass_IsNotRead()
    {
        // the folder's only file cannot be read: a lookup that read it would fail.
        var (_, source) = Folder(("Broken.json", "{ this is not a description }"));
        Assert.IsFalse(((ILibrarySource)source).TryGetByProgId("Rubberduck.AssertClass", out _, out _));
    }

    [TestMethod]
    public void AFileThatMayHaveTheClass_IsRead()
    {
        // the same unreadable file, holding the identifier's text: it may have the class, so it is read, and fails as any description that cannot be read.
        var (_, source) = Folder(("Broken.json", "{ Rubberduck.AssertClass is not a description }"));
        Assert.ThrowsExactly<InvalidDataException>(() => ((ILibrarySource)source).TryGetByProgId("Rubberduck.AssertClass", out _, out _));
    }

    [TestMethod]
    public void AFileScanned_IsNotScannedAgain_WhileItHasTheSameWriteTimeAndLength()
    {
        var (files, source) = Folder(("Jet.json", Library("Jet", "Workbench", "DAO.Workbench.120")));
        Assert.IsFalse(((ILibrarySource)source).TryGetByProgId("DAO.Workspace", out _, out _));

        // the same length and write time, and now the identifier: a file scanned again would be read, and have the class.
        Write(files, "Jet.json", Library("Jet", "Workspace", "DAO.Workspace.120"), Written);
        Assert.IsFalse(((ILibrarySource)source).TryGetByProgId("DAO.Workspace", out _, out _));

        Write(files, "Jet.json", Library("Jet", "Workspace", "DAO.Workspace.120"), Written.AddMinutes(1));
        Assert.IsTrue(((ILibrarySource)source).TryGetByProgId("DAO.Workspace", out _, out _), "a file written since is scanned again");
    }

    [TestMethod]
    public void ALibraryOfTheFirstSourceWithoutTheClass_StillHidesTheLibraryOfTheNameInALaterSource()
    {
        // both sources have a library "Lib"; the first one's cannot have Lib.Thing, the later one's has it, and is not asked, as it is not for DescriptionsOf.
        var (_, first) = Folder(("Lib.json", Library("Lib", "Other", "Lib.Other")));
        var (_, later) = Folder(("Lib.json", Library("Lib", "Thing", "Lib.Thing")));
        ILibrarySource both = new CompositeLibrarySource(first, later);

        Assert.IsFalse(both.TryGetByProgId("Lib.Thing", out _, out _));
        Assert.AreEqual("Other", both.DescriptionsOf("Lib").Single().Classes.Single().Name);
    }

    // where the text cuts the identifier or an escape across two parts of the scan: the part's end falls before, inside and after it.
    [TestMethod]
    [DataRow(-30, "dao.dbengine")]
    [DataRow(-5, "dao.dbengine")]
    [DataRow(-1, "dao.dbengine")]
    [DataRow(0, "dao.dbengine")]
    [DataRow(-5, "\\u0044")]
    [DataRow(-3, "\\u0044")]
    [DataRow(-1, "\\u0044")]
    public void AnIdentifierOrAnEscapeAcrossTwoPartsOfTheScan_IsFound(int offset, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(new string(' ', DirectoryLibrarySource.ScanBufferSize + offset) + text + new string(' ', 100));
        Assert.IsTrue(DirectoryLibrarySource.MayHold(new MemoryStream(bytes), "dao.dbengine"));
    }

    [TestMethod]
    [DataRow("DAO.DBEngin")]
    [DataRow("\\u0051 is no character of it")]
    [DataRow("\\u00G4 is no escape")]
    public void ATextWithoutTheIdentifierOrAnEscapeOfItsCharacters_CannotHoldIt(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(new string(' ', DirectoryLibrarySource.ScanBufferSize - 3) + text);
        Assert.IsFalse(DirectoryLibrarySource.MayHold(new MemoryStream(bytes), "dao.dbengine"));
    }

    // an identifier longer than any programmatic identifier is not scanned for: no text is shown not to hold it.
    [TestMethod]
    public void AnIdentifierLongerThanTheScannedLength_MayBeInAnyText()
    {
        Assert.IsTrue(DirectoryLibrarySource.MayHold(new MemoryStream("{}"u8.ToArray()), new string('a', DirectoryLibrarySource.MaxScannedLength + 1)));
        Assert.IsFalse(DirectoryLibrarySource.MayHold(new MemoryStream("{}"u8.ToArray()), new string('a', DirectoryLibrarySource.MaxScannedLength)));
    }
}
