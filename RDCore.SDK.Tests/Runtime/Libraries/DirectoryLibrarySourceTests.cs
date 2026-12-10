using System.IO.Abstractions.TestingHelpers;
using RDCore.SDK.Runtime.Libraries;

namespace RDCore.Tests.Runtime.Libraries;

/// <summary>
/// A folder of description files (<see cref="DirectoryLibrarySource"/>) reads a file once, and again only when the file's last write time or length has
/// changed: whether a file is read again shows in the description it gives, since each row changes the file's text without changing what the source
/// compares, or changes what it compares.
/// </summary>
[TestClass]
public sealed class DirectoryLibrarySourceTests
{
    private static readonly string Symbols = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "symbols");
    private static readonly string Excel = Path.Combine(Symbols, "Excel.json");
    private static readonly DateTime Written = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private static string Library(string name, string description) => $$"""{ "formatVersion": 2, "name": "{{name}}", "description": "{{description}}" }""";

    private static (MockFileSystem Files, DirectoryLibrarySource Source) Folder()
    {
        var files = new MockFileSystem();
        files.Directory.CreateDirectory(Symbols);
        Write(files, Excel, Library("Excel", "first"), Written);
        return (files, new DirectoryLibrarySource(files, Symbols));
    }

    private static void Write(MockFileSystem files, string path, string text, DateTime writtenUtc)
    {
        files.File.WriteAllText(path, text);
        files.File.SetLastWriteTimeUtc(path, writtenUtc);
    }

    private static string? DescriptionOfExcel(DirectoryLibrarySource source)
    {
        Assert.IsTrue(source.TryGet("Excel", out var excel));
        return excel.Description;
    }

    [TestMethod]
    public void ALibraryAskedForAgain_IsTheDescriptionFirstRead_WhileItsFileHasTheSameWriteTimeAndLength()
    {
        var (files, source) = Folder();
        Assert.IsTrue(source.TryGet("Excel", out var first));

        // the same length and write time, another text: a file read again would describe "other".
        Write(files, Excel, Library("Excel", "other"), Written);

        Assert.IsTrue(source.TryGet("Excel", out var again));
        Assert.AreSame(first, again);
        Assert.AreSame(first, source.DescriptionsOf("Excel").Single(), "the descriptions of a name come from the same reading");
    }

    [TestMethod]
    public void AFileWrittenSince_IsReadAgain()
    {
        var (files, source) = Folder();
        Assert.AreEqual("first", DescriptionOfExcel(source));

        Write(files, Excel, Library("Excel", "other"), Written.AddMinutes(1));

        Assert.AreEqual("other", DescriptionOfExcel(source));
    }

    [TestMethod]
    public void AFileOfAnotherLength_IsReadAgain()
    {
        var (files, source) = Folder();
        Assert.AreEqual("first", DescriptionOfExcel(source));

        Write(files, Excel, Library("Excel", "the regenerated one"), Written);

        Assert.AreEqual("the regenerated one", DescriptionOfExcel(source));
    }

    [TestMethod]
    public void ACopyNamedForAnotherLibrary_IsRefused_EachTimeItIsAskedFor()
    {
        var (files, source) = Folder();
        Assert.AreEqual("first", DescriptionOfExcel(source));

        // a copy of Excel.json that was not renamed inside, with the same text, length and write time.
        Write(files, Path.Combine(Symbols, "Word.json"), Library("Excel", "first"), Written);

        for (var asked = 0; asked < 2; asked++)
        {
            var refused = Assert.ThrowsExactly<InvalidDataException>(() => source.TryGet("Word", out _));
            StringAssert.Contains(refused.Message, "'Excel'");
        }

        Assert.AreEqual("first", DescriptionOfExcel(source), "the library the copy describes is still its own file's");
    }
}
