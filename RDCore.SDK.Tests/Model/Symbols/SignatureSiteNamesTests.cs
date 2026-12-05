using RDCore.SDK.Model;
using RDCore.SDK.Model.Symbols.Completion;

namespace RDCore.Tests.Model.Symbols;

/// <summary>
/// The names a call is read by are identifiers (<strong>MS-VBAL §3.3.5</strong>), whose letters are those of any script, as the lexer reads them: a call
/// statement to <c>Créer</c> and a named argument <c>année:=</c> are read as a call to <c>Pay</c> and <c>Title:=</c> are.
/// </summary>
[TestClass]
public sealed class SignatureSiteNamesTests
{
    private static string? Read(string text) => SignatureSite.Read(text) is { } site
        ? $"{site.Callee}|{site.ArgumentIndex}|{site.ArgumentName}|{(site.IsMemberAccess ? site.Qualifier + "." : string.Empty)}{site.Name}"
        : null;

    [TestMethod]
    [DataRow("Créer ", "Créer|0||Créer", DisplayName = "a call statement, the space after its name")]
    [DataRow("Créer \"a\", ", "Créer|1||Créer", DisplayName = "a call statement, after a comma")]
    [DataRow("Données.Ajouter \"a\", ", "Données.Ajouter|1||Données.Ajouter", DisplayName = "a call statement to a member")]
    [DataRow("Créer \"a\", année:=", "Créer|1|année|Créer", DisplayName = "a named argument")]
    [DataRow("x = Créer(\"a\", année:=", "Créer|1|année|Créer", DisplayName = "a named argument in an argument list")]
    [DataRow("Pay \"a\", Title:=", "Pay|1|Title|Pay", DisplayName = "a Latin name, as before")]
    public void ACallOrANamedArgument_IsReadByItsName_InTheLettersOfAnyScript(string text, string expected)
    {
        var name = expected.Split('|')[0].Split('.')[^1];
        Assert.IsTrue(VBIdentifier.IsIdentifier(name), $"the premise: {name} is an identifier the lexer reads");
        Assert.AreEqual(expected, Read(text));
    }

    [TestMethod]
    [DataRow("10 Foo 1, ", DisplayName = "after a line number")]
    [DataRow("If X Then Foo 1, ", DisplayName = "after the Then of a single-line If")]
    [DataRow("If X Then Bar Else Foo 1, ", DisplayName = "after the Else of a single-line If")]
    [DataRow("Foo \"a Then b\", ", DisplayName = "with a Then inside a string literal before the call")]
    [DataRow("Bar: Foo 1, ", DisplayName = "after a colon that separates statements")]
    public void ACallStatement_IsReadFromWhereItsStatementStarts(string text)
        => Assert.AreEqual("Foo|1", $"{SignatureSite.Read(text)?.Callee}|{SignatureSite.Read(text)?.ArgumentIndex}");

    [TestMethod]
    [DataRow("If X Then Foo 1 Else", DisplayName = "a trailing Else ends the statement of the call")]
    [DataRow("If X Then", DisplayName = "a trailing Then starts no statement yet")]
    public void ATrailingThenOrElse_IsNoCallSite(string text)
        => Assert.IsNull(SignatureSite.Read(text));

    [TestMethod]
    [DataRow("Créer ", true, DisplayName = "after a call statement's name")]
    [DataRow("MsgBox Été ", false, DisplayName = "after an operand")]
    public void WhereAValueOfTheArgumentStarts_IsAfterACallStatementsName_InTheLettersOfAnyScript(string text, bool starts)
        => Assert.AreEqual(starts, SignatureSite.Read(text)!.IsWhereAValueStarts(text));
}
