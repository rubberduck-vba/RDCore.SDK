using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Runtime.Libraries;

namespace RDCore.Tests.Runtime.Libraries;

/// <summary>
/// A parameter a library's file states is given the name of a procedure (<see cref="ParameterDescription.IsProcedureName"/>): read from the file, written
/// back, kept by an export that replaces the file, and carried by the parameter's symbol.
/// </summary>
[TestClass]
public sealed class ProcedureNameParameterTests
{
    private static readonly Uri Root = new("file:///c:/ws/");

    // an Application whose Run is given a procedure's name in MacroName, and the arguments for it in varg1.
    private const string Library = """
        {
          "formatVersion": 8,
          "name": "Host",
          "classes": [
            {
              "name": "Application",
              "members": [
                {
                  "name": "Run", "type": "Variant",
                  "parameters": [
                    { "name": "MacroName", "type": "String", "isByVal": true, "isProcedureName": true },
                    { "name": "varg1", "type": "Variant", "isOptional": true }
                  ]
                }
              ]
            }
          ]
        }
        """;

    private static ParameterDescription Parameter(LibraryDescription library, string name)
        => library.Classes.Single().Members.Single().Parameters.Single(parameter => parameter.Name == name);

    [TestMethod]
    public void TheFact_IsReadFromTheFile_AndAParameterThatDoesNotStateItIsNot()
    {
        var library = LibraryJson.Read(Library);

        Assert.IsTrue(Parameter(library, "MacroName").IsProcedureName);
        Assert.IsFalse(Parameter(library, "varg1").IsProcedureName);
    }

    [TestMethod]
    public void TheFact_IsWrittenWhereItIsTrue_AndReadBackTheSame()
    {
        var written = LibraryJson.Write(LibraryJson.Read(Library));

        Assert.AreEqual(1, written.Split("isProcedureName").Length - 1, written);
        var read = LibraryJson.Read(written);
        Assert.IsTrue(Parameter(read, "MacroName").IsProcedureName);
        Assert.IsFalse(Parameter(read, "varg1").IsProcedureName);
    }

    [TestMethod]
    [DataRow(1, "classes", DisplayName = "version 1, a class")]
    [DataRow(7, "classes", DisplayName = "version 7, a class")]
    [DataRow(7, "modules", DisplayName = "version 7, a module")]
    public void AFileOfAnEarlierFormat_ThatStatesTheFact_IsRefused(int version, string owners)
    {
        var json = Library.Replace("\"formatVersion\": 8", $"\"formatVersion\": {version}").Replace("\"classes\"", $"\"{owners}\"");

        var refused = Assert.ThrowsExactly<InvalidDataException>(() => LibraryJson.Read(json));

        StringAssert.Contains(refused.Message, "'Application.Run(MacroName)'");
    }

    // a type library's export: what it declares, with no fact it cannot state.
    private static LibraryDescription Exported(params string[] parameters)
    {
        var library = LibraryJson.Read(Library);
        var application = library.Classes.Single();
        var run = application.Members.Single();
        return library with
        {
            Classes =
            [
                application with
                {
                    Members =
                    [
                        run with
                        {
                            Parameters =
                            [
                                .. run.Parameters.Where(parameter => parameters.Contains(parameter.Name))
                                    .Select(parameter => parameter with { IsProcedureName = false }),
                            ],
                        },
                    ],
                },
            ],
        };
    }

    [TestMethod]
    public void AnExport_KeepsTheFact_FromTheDescriptionItReplaces()
    {
        var kept = Exported("MacroName", "varg1").KeepingWhatTypeLibrariesCannotState(LibraryJson.Read(Library), out var lost);

        Assert.IsTrue(Parameter(kept, "MacroName").IsProcedureName);
        Assert.IsFalse(Parameter(kept, "varg1").IsProcedureName);
        Assert.IsEmpty(lost);
    }

    [TestMethod]
    public void AnExport_NamesTheParameters_ItDoesNotDeclare()
    {
        var kept = Exported("varg1").KeepingWhatTypeLibrariesCannotState(LibraryJson.Read(Library), out var lost);

        Assert.IsFalse(Parameter(kept, "varg1").IsProcedureName);
        CollectionAssert.AreEqual(new[] { "Application.Run(MacroName)" }, lost.ToArray());
    }

    [TestMethod]
    public void AnExport_ThatReplacesNothing_IsLeftAsItIs()
    {
        var exported = Exported("MacroName", "varg1");

        Assert.AreSame(exported, exported.KeepingWhatTypeLibrariesCannotState(null, out var lost));
        Assert.IsEmpty(lost);
    }

    [TestMethod]
    public void AnExport_KeepsTheFact_OfAModulesMember()
    {
        var replaced = LibraryJson.Read(Library.Replace("\"classes\"", "\"modules\""));
        var exported = replaced with
        {
            Modules = [.. replaced.Modules.Select(module => module with
            {
                Members = [.. module.Members.Select(member => member with
                {
                    Parameters = [.. member.Parameters.Select(parameter => parameter with { IsProcedureName = false })],
                })],
            })],
        };

        var kept = exported.KeepingWhatTypeLibrariesCannotState(replaced, out var lost);

        var parameters = kept.Modules.Single().Members.Single().Parameters;
        Assert.IsTrue(parameters.Single(parameter => parameter.Name == "MacroName").IsProcedureName);
        Assert.IsFalse(parameters.Single(parameter => parameter.Name == "varg1").IsProcedureName);
        Assert.IsEmpty(lost);
    }

    [TestMethod]
    public void TheParametersSymbol_CarriesIt()
    {
        var symbols = new LibrarySymbolReader(Root, true).Read([LibraryJson.Read(Library)]);
        var parameters = symbols.OfType<VBClassModuleSymbol>().Single(symbol => symbol.Name == "Application")
            .Members.OfType<VBReturningMemberSymbol>().Single(member => member.Name == "Run").Parameters;

        Assert.IsTrue(parameters.Single(parameter => parameter.Name == "MacroName").GetProperty(SymbolProperties.ProcedureName));
        Assert.IsFalse(parameters.Single(parameter => parameter.Name == "varg1").GetProperty(SymbolProperties.ProcedureName));
    }
}
