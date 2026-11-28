using System.IO.Abstractions.TestingHelpers;
using RDCore.SDK.Runtime.Libraries;

namespace RDCore.Tests.Runtime.Libraries;

/// <summary>
/// The class a programmatic identifier names, in the descriptions of a source (<see cref="ILibrarySource.TryGetByProgId"/>), and how an identifier is
/// compared with the one a library states (<see cref="ProgIds.Matches"/>).
/// </summary>
[TestClass]
public sealed class ProgIdLookupTests
{
    private static string Library(string name, string className, string progId) => $$"""
        { "formatVersion": {{LibraryJson.CurrentFormatVersion}}, "name": "{{name}}", "classes": [ { "name": "{{className}}", "progId": "{{progId}}" } ] }
        """;

    private static readonly string Symbols = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "symbols");

    // VBScript.RegExp is described by a library whose name is not its first part; Scripting's and DAO's classes are named by theirs, and
    // AScripting, which the folder may list first, states Scripting.Dictionary too.
    private static ILibrarySource Source() => new DirectoryLibrarySource(new MockFileSystem(new Dictionary<string, MockFileData>
    {
        [Path.Combine(Symbols, "VBScript_RegExp_55.json")] = new(Library("VBScript_RegExp_55", "RegExp", "VBScript.RegExp")),
        [Path.Combine(Symbols, "AScripting.json")] = new(Library("AScripting", "Dictionary", "Scripting.Dictionary")),
        [Path.Combine(Symbols, "Scripting.json")] = new(Library("Scripting", "Dictionary", "Scripting.Dictionary")),
        [Path.Combine(Symbols, "DAO.json")] = new(Library("DAO", "DBEngine", "DAO.DBEngine.120")),
    }), Symbols);

    [TestMethod]
    public void AClassOfALibraryNamedOtherwiseThanItsIdentifier_IsFound()
    {
        Assert.IsTrue(Source().TryGetByProgId("vbscript.regexp", out var library, out var described));
        Assert.AreEqual("VBScript_RegExp_55", library.Name);
        Assert.AreEqual("RegExp", described.Name);
    }

    [TestMethod]
    public void AClassOfTheLibraryItsIdentifiersFirstPartNames_IsFoundThere_BeforeAnotherLibraryStatesIt()
    {
        Assert.IsTrue(Source().TryGetByProgId("Scripting.Dictionary", out var library, out var described));
        Assert.AreEqual("Scripting", library.Name);
        Assert.AreEqual("Dictionary", described.Name);
    }

    [TestMethod]
    public void AnIdentifierThatNamesNoVersion_FindsTheClassWhoseIdentifierNamesOne()
    {
        Assert.IsTrue(Source().TryGetByProgId("DAO.DBEngine", out var library, out var described));
        Assert.AreEqual("DAO", library.Name);
        Assert.AreEqual("DBEngine", described.Name);
    }

    [TestMethod]
    public void AnIdentifierNoLibraryStates_FindsNothing()
        => Assert.IsFalse(Source().TryGetByProgId("Excel.Application", out _, out _));

    [TestMethod]
    [DataRow("DAO.DBEngine.120", "dao.dbengine.120", true)]
    [DataRow("DAO.DBEngine.120", "DAO.DBEngine", true)]
    [DataRow("DAO.DBEngine.120", "DAO.DBEngine.36", false)]
    [DataRow("DAO.DBEngine.120", "DAO.DBEng", false)]
    [DataRow("DAO.DBEngine", "DAO.DBEngine.120", false)]
    [DataRow("Scripting.Dictionary", "Scripting.DictionaryX", false)]
    public void AnIdentifier_MatchesTheSameOne_OrOneWithAVersion(string described, string written, bool matches)
        => Assert.AreEqual(matches, ProgIds.Matches(described, written));
}
