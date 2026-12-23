using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Runtime.Libraries;

namespace RDCore.Tests.Runtime.Libraries;

/// <summary>
/// The default a library's file states of an optional parameter (<see cref="ParameterDescription.DefaultValue"/>). A type library states the <c>Nothing</c> of
/// one that takes an object as the number 0, which is not its default: with no clause, the parameter is <c>Nothing</c> when its argument is left out.
/// </summary>
[TestClass]
public sealed class ObjectParameterDefaultTests
{
    private static readonly Uri Root = new("file:///c:/ws/");

    private const string Library = """
        {
          "formatVersion": 9,
          "name": "Data",
          "classes": [
            {
              "name": "Database",
              "members": [
                {
                  "name": "Open", "type": "Variant",
                  "parameters": [
                    { "name": "Late", "type": "Object", "isByVal": true, "isOptional": true, "defaultValue": "0" },
                    { "name": "Early", "type": "Database", "isByVal": true, "isOptional": true, "defaultValue": "0" },
                    { "name": "Number", "type": "Long", "isByVal": true, "isOptional": true, "defaultValue": "0" }
                  ]
                }
              ]
            }
          ]
        }
        """;

    private static VBParameterSymbol Parameter(string name)
        => new LibrarySymbolReader(Root, true).Read([LibraryJson.Read(Library)])
            .OfType<VBClassModuleSymbol>().Single(symbol => symbol.Name == "Database").Members
            .OfType<VBReturningMemberSymbol>().Single(member => member.Name == "Open").Parameters
            .Single(parameter => parameter.Name == name);

    [TestMethod]
    [DataRow("Late")]
    [DataRow("Early")]
    public void AnOptionalParameterThatTakesAnObject_StatedWithTheDefault0_HasNoDefaultClause(string name)
    {
        var parameter = Parameter(name);

        Assert.IsTrue(parameter.IsOptional);
        Assert.IsNull(parameter.DefaultValue);
    }

    [TestMethod]
    public void AnOptionalNumber_StatedWithTheDefault0_HasIt()
        => Assert.AreEqual(0, ((VBLongValue)((LiteralExpressionNode)Parameter("Number").DefaultValue!).StaticValue).Value);
}
