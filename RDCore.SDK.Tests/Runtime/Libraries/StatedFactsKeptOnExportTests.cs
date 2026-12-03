using RDCore.SDK.Runtime.Libraries;

namespace RDCore.Tests.Runtime.Libraries;

/// <summary>
/// An export from a type library that replaces a file keeps what the file states and a type library cannot: the type name of a class, the classes its
/// objects are as well, and what RD-VBA adds to the library (<see cref="LibraryDescription.KeepingWhatTypeLibrariesCannotState"/>).
/// </summary>
[TestClass]
public sealed class StatedFactsKeptOnExportTests
{
    // a hand-stated description: each fact a type library cannot state is in it, after what a type library declares.
    private static readonly string Replaced = $$"""
        {
          "formatVersion": {{LibraryJson.CurrentFormatVersion}},
          "name": "Host",
          "enums": [
            { "name": "Color", "members": [ { "name": "Red" }, { "name": "Tint", "value": 7, "isAddition": true } ] },
            { "name": "Mode", "isAddition": true, "members": [ { "name": "Fast", "value": 1, "isAddition": true } ] }
          ],
          "classes": [
            {
              "name": "StdPicture",
              "typeName": "Picture",
              "implements": [ "Picture" ],
              "members": [
                { "name": "Handle", "kind": "propertyGet", "type": "Long" },
                { "name": "Render", "type": "String", "isAddition": true }
              ],
              "events": [ { "name": "Changed" }, { "name": "Faded", "isAddition": true } ]
            },
            { "name": "Gauge", "isAddition": true, "members": [ { "name": "Level", "kind": "propertyGet", "type": "Long" } ] }
          ],
          "modules": [
            {
              "name": "Funcs",
              "members": [ { "name": "Load", "type": "String" }, { "name": "Save", "isAddition": true } ],
              "constants": [ { "name": "kOne", "type": "Long", "value": "1", "isAddition": true } ]
            },
            {
              "name": "Global",
              "description": "What the host provides.",
              "members": [ { "name": "WScript", "kind": "propertyGet", "type": "Host", "isAddition": true } ],
              "constants": [ { "name": "kTwo", "type": "Long", "value": "2", "isAddition": true } ]
            }
          ]
        }
        """;

    // what a type library of the same library declares: none of the facts, and none of the additions.
    private static readonly string Exported = $$"""
        {
          "formatVersion": {{LibraryJson.CurrentFormatVersion}},
          "name": "Host",
          "enums": [ { "name": "Color", "members": [ { "name": "Red" } ] } ],
          "classes": [
            {
              "name": "StdPicture",
              "members": [ { "name": "Handle", "kind": "propertyGet", "type": "Long" } ],
              "events": [ { "name": "Changed" } ]
            }
          ],
          "modules": [ { "name": "Funcs", "members": [ { "name": "Load", "type": "String" } ] } ]
        }
        """;

    private static LibraryDescription Kept(string exported, LibraryDescription replaced, out IReadOnlyList<string> lost)
        => LibraryJson.Read(exported).KeepingWhatTypeLibrariesCannotState(replaced, out lost);

    private static ClassDescription Class(LibraryDescription library, string name) => library.Classes.Single(declared => declared.Name == name);

    private static ModuleDescription Module(LibraryDescription library, string name) => library.Modules.Single(declared => declared.Name == name);

    [TestMethod]
    public void TheExport_ThatDeclaresNoFact_HasNoneOfThem()
    {
        var exported = LibraryJson.Read(Exported);

        Assert.IsNull(Class(exported, "StdPicture").TypeName);
        Assert.IsEmpty(Class(exported, "StdPicture").Implements);
        Assert.IsFalse(exported.Classes.SelectMany(declared => declared.Members).Any(member => member.IsAddition));
        Assert.IsFalse(LibraryJson.Write(exported).Contains("isAddition", StringComparison.Ordinal));
    }

    [TestMethod]
    public void AnExport_KeepsTheTypeName_AndTheClassesTheObjectsAre()
    {
        var kept = Kept(Exported, LibraryJson.Read(Replaced), out var lost);

        Assert.AreEqual("Picture", Class(kept, "StdPicture").TypeName);
        CollectionAssert.AreEqual(new[] { "Picture" }, Class(kept, "StdPicture").Implements.ToArray());
        Assert.IsEmpty(lost);
    }

    [TestMethod]
    public void AnExport_KeepsTheMembersAndEventsAndConstantsAdded_AfterWhatTheTypeLibraryDeclares()
    {
        var kept = Kept(Exported, LibraryJson.Read(Replaced), out var lost);

        var picture = Class(kept, "StdPicture");
        CollectionAssert.AreEqual(new[] { "Handle", "Render" }, picture.Members.Select(member => member.Name).ToArray());
        Assert.IsTrue(picture.Members[1].IsAddition);
        Assert.IsFalse(picture.Members[0].IsAddition);
        CollectionAssert.AreEqual(new[] { "Changed", "Faded" }, picture.Events.Select(raised => raised.Name).ToArray());
        Assert.IsTrue(picture.Events[1].IsAddition);
        var color = kept.Enums.Single(declared => declared.Name == "Color");
        CollectionAssert.AreEqual(new[] { "Red", "Tint" }, color.Members.Select(member => member.Name).ToArray());
        Assert.IsTrue(color.Members[1].IsAddition);
        CollectionAssert.AreEqual(new[] { "Load", "Save" }, Module(kept, "Funcs").Members.Select(member => member.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "kOne" }, Module(kept, "Funcs").Constants.Select(constant => constant.Name).ToArray());
        Assert.IsEmpty(lost);
    }

    [TestMethod]
    public void AnExport_KeepsTheClassAndTheEnumerationAdded_WithWhatTheyDeclare()
    {
        var kept = Kept(Exported, LibraryJson.Read(Replaced), out var lost);

        Assert.IsTrue(Class(kept, "Gauge").IsAddition);
        Assert.AreEqual("Level", Class(kept, "Gauge").Members.Single().Name);
        var mode = kept.Enums.Single(declared => declared.Name == "Mode");
        Assert.IsTrue(mode.IsAddition);
        Assert.AreEqual("Fast", mode.Members.Single().Name);
        Assert.IsEmpty(lost);
    }

    [TestMethod]
    public void AnExport_KeepsTheModuleItDoesNotDeclare_WithTheMembersAndConstantsAdded()
    {
        var kept = Kept(Exported, LibraryJson.Read(Replaced), out var lost);

        var global = Module(kept, "Global");
        Assert.AreEqual("What the host provides.", global.Description);
        var wscript = global.Members.Single();
        Assert.AreEqual("WScript", wscript.Name);
        Assert.IsTrue(wscript.IsAddition);
        CollectionAssert.AreEqual(new[] { "kTwo" }, global.Constants.Select(constant => constant.Name).ToArray());
        Assert.IsEmpty(lost);
    }

    [TestMethod]
    public void AnExport_OfWhatTheFileStates_WritesTheFileItReplaces()
    {
        var replaced = LibraryJson.Read(Replaced);

        var kept = Kept(Exported, replaced, out var lost);

        Assert.AreEqual(LibraryJson.Write(replaced), LibraryJson.Write(kept));
        Assert.IsEmpty(lost);
    }

    [TestMethod]
    public void AnExport_ThatDeclaresWhatTheFileStatesAsAdded_DoesNotAddItTwice()
    {
        var exported = LibraryJson.Read(Exported);
        var picture = Class(exported, "StdPicture");
        exported = exported with
        {
            Classes = [picture with { Members = [.. picture.Members, new MemberDescription { Name = "Render", Type = "String" }] }],
        };

        var kept = exported.KeepingWhatTypeLibrariesCannotState(LibraryJson.Read(Replaced), out var lost);

        var render = Class(kept, "StdPicture").Members.Single(member => member.Name == "Render");
        Assert.IsFalse(render.IsAddition, "the type library declares it");
        Assert.IsEmpty(lost);
    }

    [TestMethod]
    public void AnExport_NamesTheOwners_ItDoesNotDeclare()
    {
        var replaced = LibraryJson.Read(Replaced);
        replaced = replaced with
        {
            Classes =
            [
                .. replaced.Classes,
                new ClassDescription { Name = "Gone", TypeName = "Vanished", Members = [new MemberDescription { Name = "Extra", IsAddition = true }] },
            ],
            Enums = [.. replaced.Enums, new EnumDescription { Name = "Flags", Members = [new EnumMemberDescription { Name = "Bit", IsAddition = true }] }],
        };

        var kept = Kept(Exported, replaced, out var lost);

        CollectionAssert.AreEqual(new[] { "Flags.Bit", "Gone", "Gone.Extra" }, lost.ToArray());
        Assert.IsFalse(kept.Classes.Any(declared => declared.Name == "Gone"));
        Assert.IsFalse(kept.Enums.Any(declared => declared.Name == "Flags"));
    }

    [TestMethod]
    public void AnExport_ThatReplacesNothing_IsLeftAsItIs()
    {
        var exported = LibraryJson.Read(Exported);

        Assert.AreSame(exported, exported.KeepingWhatTypeLibrariesCannotState(null, out var lost));
        Assert.IsEmpty(lost);
    }
}
