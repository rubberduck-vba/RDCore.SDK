using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Runtime.Libraries;

namespace RDCore.Tests.Runtime.Libraries;

/// <summary>
/// A member a library's file states gives controls by name (<see cref="MemberDescription.GivesControlsByName"/>): read from the file, written back, kept by
/// an export that replaces the file, and carried by the member's symbol.
/// </summary>
[TestClass]
public sealed class GivesControlsByNameMemberTests
{
    private static readonly Uri Root = new("file:///c:/ws/");

    // a Form whose Controls finds its controls by name, and whose Count does not.
    private const string Library = """
        {
          "formatVersion": 10,
          "name": "Forms",
          "classes": [
            {
              "name": "Form",
              "members": [
                { "name": "Controls", "kind": "propertyGet", "type": "Object", "givesControlsByName": true },
                { "name": "Count", "kind": "propertyGet", "type": "Integer" }
              ]
            }
          ]
        }
        """;

    private static MemberDescription Member(LibraryDescription library, string name) => library.Classes.Single().Members.Single(member => member.Name == name);

    [TestMethod]
    public void TheFact_IsReadFromTheFile_AndAMemberThatDoesNotStateItIsNot()
    {
        var library = LibraryJson.Read(Library);

        Assert.IsTrue(Member(library, "Controls").GivesControlsByName);
        Assert.IsFalse(Member(library, "Count").GivesControlsByName);
    }

    [TestMethod]
    public void TheFact_IsWrittenWhereItIsTrue_AndReadBackTheSame()
    {
        var written = LibraryJson.Write(LibraryJson.Read(Library));

        Assert.AreEqual(1, written.Split("givesControlsByName").Length - 1, written);
        var read = LibraryJson.Read(written);
        Assert.IsTrue(Member(read, "Controls").GivesControlsByName);
        Assert.IsFalse(Member(read, "Count").GivesControlsByName);
    }

    [TestMethod]
    [DataRow(1, "classes", DisplayName = "version 1, a class")]
    [DataRow(9, "classes", DisplayName = "version 9, a class")]
    [DataRow(9, "modules", DisplayName = "version 9, a module")]
    public void AFileOfAnEarlierFormat_ThatStatesTheFact_IsRefused(int version, string owners)
    {
        var json = Library.Replace("\"formatVersion\": 10", $"\"formatVersion\": {version}").Replace("\"classes\"", $"\"{owners}\"");

        var refused = Assert.ThrowsExactly<InvalidDataException>(() => LibraryJson.Read(json));

        StringAssert.Contains(refused.Message, "'Form.Controls'");
    }

    [TestMethod]
    public void AFileOfFormatVersion9_ThatStatesNone_IsRead()
    {
        var library = LibraryJson.Read(Library.Replace("\"formatVersion\": 10", "\"formatVersion\": 9")
            .Replace(", \"givesControlsByName\": true", string.Empty));

        Assert.IsFalse(Member(library, "Controls").GivesControlsByName);
    }

    // a type library's export: what it declares, with no fact it cannot state.
    private static LibraryDescription Exported(params string[] members)
    {
        var library = LibraryJson.Read(Library);
        var form = library.Classes.Single();
        return library with
        {
            Classes =
            [
                form with
                {
                    Members = [.. form.Members.Where(member => members.Contains(member.Name)).Select(member => member with { GivesControlsByName = false })],
                },
            ],
        };
    }

    [TestMethod]
    public void AnExport_KeepsTheFact_FromTheDescriptionItReplaces()
    {
        var kept = Exported("Controls", "Count").KeepingWhatTypeLibrariesCannotState(LibraryJson.Read(Library), out var lost);

        Assert.IsTrue(Member(kept, "Controls").GivesControlsByName);
        Assert.IsFalse(Member(kept, "Count").GivesControlsByName);
        Assert.IsEmpty(lost);
    }

    [TestMethod]
    public void AnExport_NamesTheMember_ItNoLongerDeclares()
    {
        _ = Exported("Count").KeepingWhatTypeLibrariesCannotState(LibraryJson.Read(Library), out var lost);

        CollectionAssert.AreEqual(new[] { "Form.Controls" }, lost.ToArray());
    }

    [TestMethod]
    public void TheMembersSymbol_CarriesIt()
    {
        var symbols = new LibrarySymbolReader(Root, true).Read([LibraryJson.Read(Library)]);
        var members = symbols.OfType<VBClassModuleSymbol>().Single(symbol => symbol.Name == "Form").Members.OfType<VBReturningMemberSymbol>().ToList();

        Assert.IsTrue(members.Single(member => member.Name == "Controls").GetProperty(SymbolProperties.GivesControlsByName));
        Assert.IsFalse(members.Single(member => member.Name == "Count").GetProperty(SymbolProperties.GivesControlsByName));
    }
}
