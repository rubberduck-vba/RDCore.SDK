using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Runtime.Libraries;

namespace RDCore.Tests.Runtime.Libraries;

/// <summary>
/// A parameter a library's file states is meant to be given a constant (<see cref="ParameterDescription.IsConstant"/>): read from the file, written back,
/// kept by an export that replaces the file, beside the other fact a parameter can state, and carried by the parameter's symbol.
/// </summary>
[TestClass]
public sealed class ConstantParameterTests
{
    private static readonly Uri Root = new("file:///c:/ws/");

    // a Database whose Execute is given its SQL in Sql, and the values for it in Parameters; Run is given both a procedure's name and a constant in Both.
    private const string Library = """
        {
          "formatVersion": 9,
          "name": "Data",
          "classes": [
            {
              "name": "Database",
              "members": [
                {
                  "name": "Execute", "type": "Variant",
                  "parameters": [
                    { "name": "Sql", "type": "String", "isByVal": true, "isConstant": true },
                    { "name": "Parameters", "type": "Variant", "isOptional": true }
                  ]
                },
                {
                  "name": "Run", "type": "Variant",
                  "parameters": [
                    { "name": "Both", "type": "String", "isByVal": true, "isConstant": true, "isProcedureName": true }
                  ]
                }
              ]
            }
          ]
        }
        """;

    private static ParameterDescription Parameter(LibraryDescription library, string member, string name)
        => library.Classes.Single().Members.Single(each => each.Name == member).Parameters.Single(parameter => parameter.Name == name);

    [TestMethod]
    public void TheFact_IsReadFromTheFile_AndAParameterThatDoesNotStateItIsNot()
    {
        var library = LibraryJson.Read(Library);

        Assert.IsTrue(Parameter(library, "Execute", "Sql").IsConstant);
        Assert.IsFalse(Parameter(library, "Execute", "Sql").IsProcedureName);
        Assert.IsFalse(Parameter(library, "Execute", "Parameters").IsConstant);
    }

    [TestMethod]
    public void TheFact_IsWrittenWhereItIsTrue_AndReadBackTheSame()
    {
        var written = LibraryJson.Write(LibraryJson.Read(Library));

        Assert.AreEqual(2, written.Split("\"isConstant\"").Length - 1, written);
        var read = LibraryJson.Read(written);
        Assert.IsTrue(Parameter(read, "Execute", "Sql").IsConstant);
        Assert.IsFalse(Parameter(read, "Execute", "Parameters").IsConstant);
    }

    [TestMethod]
    [DataRow(1, "classes", DisplayName = "version 1, a class")]
    [DataRow(8, "classes", DisplayName = "version 8, a class")]
    [DataRow(8, "modules", DisplayName = "version 8, a module")]
    public void AFileOfAnEarlierFormat_ThatStatesTheFact_IsRefused(int version, string owners)
    {
        // Run's parameter states a procedure's name too, which version 8 has: only the constant is refused.
        var json = Library.Replace("\"formatVersion\": 9", $"\"formatVersion\": {version}").Replace("\"classes\"", $"\"{owners}\"")
            .Replace(", \"isProcedureName\": true", string.Empty);

        var refused = Assert.ThrowsExactly<InvalidDataException>(() => LibraryJson.Read(json));

        StringAssert.Contains(refused.Message, "'Database.Execute(Sql)'");
        StringAssert.Contains(refused.Message, "constant");
    }

    // a type library's export: what it declares, with neither fact a type library cannot state.
    private static LibraryDescription Exported(params string[] parameters)
    {
        var library = LibraryJson.Read(Library);
        var database = library.Classes.Single();
        return library with
        {
            Classes =
            [
                database with
                {
                    Members =
                    [
                        .. database.Members.Select(member => member with
                        {
                            Parameters =
                            [
                                .. member.Parameters.Where(parameter => parameters.Contains(parameter.Name))
                                    .Select(parameter => parameter with { IsConstant = false, IsProcedureName = false }),
                            ],
                        }),
                    ],
                },
            ],
        };
    }

    [TestMethod]
    public void AnExport_KeepsTheFact_FromTheDescriptionItReplaces()
    {
        var kept = Exported("Sql", "Parameters", "Both").KeepingWhatTypeLibrariesCannotState(LibraryJson.Read(Library), out var lost);

        Assert.IsTrue(Parameter(kept, "Execute", "Sql").IsConstant);
        Assert.IsFalse(Parameter(kept, "Execute", "Sql").IsProcedureName, "a fact the replaced file does not state is not added");
        Assert.IsFalse(Parameter(kept, "Execute", "Parameters").IsConstant);
        Assert.IsEmpty(lost);
    }

    [TestMethod]
    public void AnExport_KeepsBothFactsOfAParameter_ThatStatesBoth()
    {
        var kept = Exported("Sql", "Parameters", "Both").KeepingWhatTypeLibrariesCannotState(LibraryJson.Read(Library), out _);

        Assert.IsTrue(Parameter(kept, "Run", "Both").IsConstant);
        Assert.IsTrue(Parameter(kept, "Run", "Both").IsProcedureName);
    }

    [TestMethod]
    public void AnExport_NamesTheParameters_ItDoesNotDeclare()
    {
        var kept = Exported("Parameters", "Both").KeepingWhatTypeLibrariesCannotState(LibraryJson.Read(Library), out var lost);

        Assert.IsFalse(Parameter(kept, "Execute", "Parameters").IsConstant);
        CollectionAssert.AreEqual(new[] { "Database.Execute(Sql)" }, lost.ToArray());
    }

    [TestMethod]
    public void TheParametersSymbol_CarriesIt()
    {
        var symbols = new LibrarySymbolReader(Root, true).Read([LibraryJson.Read(Library)]);
        var members = symbols.OfType<VBClassModuleSymbol>().Single(symbol => symbol.Name == "Database").Members;
        var execute = members.OfType<VBReturningMemberSymbol>().Single(member => member.Name == "Execute").Parameters;
        var run = members.OfType<VBReturningMemberSymbol>().Single(member => member.Name == "Run").Parameters;

        Assert.IsTrue(execute.Single(parameter => parameter.Name == "Sql").GetProperty(SymbolProperties.ConstantOnly));
        Assert.IsFalse(execute.Single(parameter => parameter.Name == "Sql").GetProperty(SymbolProperties.ProcedureName));
        Assert.IsFalse(execute.Single(parameter => parameter.Name == "Parameters").GetProperty(SymbolProperties.ConstantOnly));
        Assert.IsTrue(run.Single(parameter => parameter.Name == "Both").GetProperty(SymbolProperties.ConstantOnly), "with a procedure's name as well");
        Assert.IsTrue(run.Single(parameter => parameter.Name == "Both").GetProperty(SymbolProperties.ProcedureName));
    }
}
