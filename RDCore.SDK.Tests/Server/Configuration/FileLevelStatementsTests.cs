using RDCore.SDK.Server.Configuration;
using RDCore.SDK.Workspace;

namespace RDCore.Tests.Server.Configuration;

/// <summary>
/// Which documents may have statements outside their procedures: every document of a workspace that allows them, every document of a language whose files
/// always have them, and a script (<c>.vbs</c>) in any workspace. VBA and VB6 modules have none otherwise.
/// </summary>
[TestClass]
public sealed class FileLevelStatementsTests
{
    [TestMethod]
    [DataRow("vba", "file:///c:/ws/Module1.bas", false, DisplayName = "a VBA module")]
    [DataRow("vb6", "file:///c:/ws/Form1.frm", false, DisplayName = "a VB6 form")]
    [DataRow("vba", "file:///c:/ws/Scripts/Backup.VBS", true, DisplayName = "a script in a VBA workspace")]
    [DataRow("vbscript", "file:///c:/ws/Backup.vbs", true, DisplayName = "a script")]
    [DataRow("vbscript", "file:///c:/ws/Module1.bas", true, DisplayName = "any module of a VBScript workspace")]
    [DataRow("vbscript", "file:///c:/ws/Backup.vbs/Logger", false, DisplayName = "the module of a block of a script")]
    public void ADocument_HasThemWhenItsLanguageDoes(string language, string document, bool expected)
        => Assert.AreEqual(expected, new SdkWorkspaceOptions { Language = language }.AllowsFileLevelStatements(document));

    [TestMethod]
    [DataRow("vba")]
    [DataRow("vb6")]
    public void AWorkspaceThatAllowsThem_HasThemInEveryDocument(string language)
        => Assert.IsTrue(new SdkWorkspaceOptions { Language = language, FileLevelStatements = true }
            .AllowsFileLevelStatements("file:///c:/ws/Module1.bas"));

    // the setting allows them in a VBA or VB6 module, which is then a script only when it writes one; a document of a language that always has them is one
    // whatever it writes.
    [TestMethod]
    [DataRow("vba", "file:///c:/ws/Module1.bas", false, DisplayName = "a VBA module, the setting on")]
    [DataRow("vba", "file:///c:/ws/Backup.vbs", true, DisplayName = "a script in a VBA workspace")]
    [DataRow("vbscript", "file:///c:/ws/Module1.bas", true, DisplayName = "any module of a VBScript workspace")]
    [DataRow("vbscript", "file:///c:/ws/Backup.vbs/Logger", false, DisplayName = "the module of a block of a script")]
    public void ADocument_AlwaysHasThem_OnlyWhereItsLanguageDoes(string language, string document, bool expected)
        => Assert.AreEqual(expected, new SdkWorkspaceOptions { Language = language, FileLevelStatements = true }.AlwaysHasFileLevelStatements(document));

    // a document that is the source file of no language (an untitled: buffer) is written in the language its client says it is; a file is written in the
    // language its extension says, whatever its client says.
    [TestMethod]
    [DataRow("untitled:Untitled-1", "vbscript", true, DisplayName = "a buffer its client says is a script")]
    [DataRow("untitled:Untitled-1", "vba", false, DisplayName = "a buffer its client says is VBA")]
    [DataRow("untitled:Untitled-1", "plaintext", false, DisplayName = "a buffer of a language the platform does not serve")]
    [DataRow("untitled:Untitled-1", null, false, DisplayName = "a buffer of no known language")]
    [DataRow("file:///c:/ws/Module1.bas", "vbscript", false, DisplayName = "a VBA module its client says is a script")]
    [DataRow("file:///c:/ws/Backup.vbs", "vba", true, DisplayName = "a script its client says is VBA")]
    public void ADocumentOfNoLanguagesFile_IsWrittenInTheLanguageItsClientSays(string document, string? languageId, bool expected)
    {
        var workspace = new SdkWorkspaceOptions { Language = "vba" };
        Assert.AreEqual((expected, expected),
            (workspace.AllowsFileLevelStatements(document, languageId), workspace.AlwaysHasFileLevelStatements(document, languageId)));
    }

    [TestMethod]
    public void OnlyVBScript_AlwaysHasThem()
        => CollectionAssert.AreEqual(new[] { SupportedLanguages.VBScript },
            SupportedLanguages.All.Where(language => language.HasFileLevelStatements).ToArray());
}
