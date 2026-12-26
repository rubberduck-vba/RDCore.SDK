using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Runtime.Libraries;

namespace RDCore.Tests.Runtime.Libraries;

/// <summary>
/// What a library's file states a parameter's text names (<see cref="ParameterDescription.TextName"/>): read from the file, written back, kept by an export
/// that replaces the file, and carried by the parameter's symbol.
/// </summary>
[TestClass]
public sealed class TextNameParameterTests
{
    private static readonly Uri Root = new("file:///c:/ws/");

    // Services.AddScoped is given a class's name in Name and what makes it in Factory; Lifetime is only text.
    private const string Library = """
        {
          "formatVersion": 11,
          "name": "Host",
          "classes": [
            {
              "name": "Services",
              "members": [
                {
                  "name": "AddScoped",
                  "parameters": [
                    { "name": "Name", "type": "String", "isByVal": true, "textName": { "names": "class" } },
                    { "name": "Factory", "type": "Variant", "textName": { "names": "classOrFunction", "givesTypeOf": "Name" } },
                    { "name": "Lifetime", "type": "String", "isOptional": true }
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
    public void WhatTheTextNames_IsWrittenWhereStated_AndReadBackTheSame()
    {
        var written = LibraryJson.Write(LibraryJson.Read(Library));

        Assert.AreEqual(2, written.Split("textName").Length - 1, written);
        var read = LibraryJson.Read(written);
        Assert.AreEqual(new ParameterTextName { Names = TextNameKind.Class }, Parameter(read, "Name").TextName);
        Assert.AreEqual(new ParameterTextName { Names = TextNameKind.ClassOrFunction, GivesTypeOf = "Name" }, Parameter(read, "Factory").TextName);
        Assert.IsNull(Parameter(read, "Lifetime").TextName);
    }

    [TestMethod]
    public void AFileOfAnEarlierFormat_ThatStatesIt_IsRefused()
    {
        var json = Library.Replace("\"formatVersion\": 11", "\"formatVersion\": 10");

        var refused = Assert.ThrowsExactly<InvalidDataException>(() => LibraryJson.Read(json));

        StringAssert.Contains(refused.Message, "'Services.AddScoped(Name)'");
    }

    [TestMethod]
    public void AnExport_KeepsIt_FromTheDescriptionItReplaces()
    {
        var replaced = LibraryJson.Read(Library);
        var exported = replaced with
        {
            Classes = [.. replaced.Classes.Select(owner => owner with
            {
                Members = [.. owner.Members.Select(member => member with
                {
                    Parameters = [.. member.Parameters.Select(parameter => parameter with { TextName = null })],
                })],
            })],
        };

        var kept = exported.KeepingWhatTypeLibrariesCannotState(replaced, out var lost);

        Assert.IsNotNull(Parameter(kept, "Factory").TextName);
        Assert.AreEqual(Parameter(replaced, "Factory").TextName, Parameter(kept, "Factory").TextName);
        Assert.IsNull(Parameter(kept, "Lifetime").TextName);
        Assert.IsEmpty(lost);
    }

    [TestMethod]
    public void TheParametersSymbol_CarriesIt()
    {
        var library = LibraryJson.Read(Library);

        var symbols = new LibrarySymbolReader(Root, true).Read([library]);
        var parameters = symbols.OfType<VBClassModuleSymbol>().Single(symbol => symbol.Name == "Services")
            .Members.OfType<VBProcedureMemberSymbol>().Single(member => member.Name == "AddScoped").Parameters;

        var carried = parameters.Single(parameter => parameter.Name == "Factory").GetProperty(SymbolProperties.TextName);
        Assert.IsNotNull(carried);
        Assert.AreEqual(Parameter(library, "Factory").TextName, carried);
        Assert.IsNull(parameters.Single(parameter => parameter.Name == "Lifetime").GetProperty(SymbolProperties.TextName));
    }
}
