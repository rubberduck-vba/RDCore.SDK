using RDCore.SDK.Model.Symbols;
using System.Globalization;

namespace RDCore.Tests.Model.Symbols;

/// <summary>
/// What the platform says of a symbol where an editor shows it (<see cref="SymbolTexts"/>), in the language of the reader, English where the platform has
/// no texts in the reader's language.
/// </summary>
[TestClass]
public sealed class SymbolTextsTests
{
    [TestMethod]
    [DataRow("en", "Member of VBA.Interaction")]
    [DataRow("fr", "Membre de VBA.Interaction")]
    [DataRow("de", "Member of VBA.Interaction")]
    public void MemberOf_NamesWhatDeclaresTheSymbol_InTheLanguageOfTheReader(string language, string expected)
        => Assert.AreEqual(expected, SymbolTexts.MemberOf("VBA.Interaction", CultureInfo.GetCultureInfo(language)));

    [TestMethod]
    [DataRow("en", "Control array of VB.CommandButton")]
    [DataRow("fr", "Groupe de contrôles de type VB.CommandButton")]
    [DataRow("de", "Control array of VB.CommandButton")]
    public void ControlArrayOf_NamesTheClassOfItsControls_InTheLanguageOfTheReader(string language, string expected)
        => Assert.AreEqual(expected, SymbolTexts.ControlArrayOf("VB.CommandButton", CultureInfo.GetCultureInfo(language)));

    [TestMethod]
    [DataRow("en", "Class1", "Class1 (default instance)")]
    [DataRow("fr", "Class1", "Class1 (instance par défaut)")]
    [DataRow("de", "Class1", "Class1 (default instance)")]
    [DataRow("en", "`Class1`", "`Class1` (default instance)")]
    public void DefaultInstance_NamesTheClass_InTheLanguageOfTheReader(string language, string className, string expected)
        => Assert.AreEqual(expected, SymbolTexts.DefaultInstance(className, CultureInfo.GetCultureInfo(language)));

    [TestMethod]
    [DataRow("en", "The references of 'Foo' may be incomplete: what 'Foo' refers to at Module1 4:12 is not known.")]
    [DataRow("fr", "Les références de « Foo » peuvent être incomplètes : ce que « Foo » désigne à Module1 4:12 n'est pas connu.")]
    public void IncompleteReferences_NameTheSymbol_AndWhereItsBindingIsNotKnown(string language, string expected)
        => Assert.AreEqual(expected, SymbolTexts.ReferencesIncomplete("Foo", "Module1 4:12", CultureInfo.GetCultureInfo(language)));

    [TestMethod]
    [DataRow("en", "Integer", true, false, "v: Integer")]
    [DataRow("en", "Integer|String", true, false, "v: Integer or String")]
    [DataRow("en", "Integer|Long|String", true, false, "v: Integer, Long or String")]
    [DataRow("en", "Integer|String", false, false, "v: at least Integer or String")]
    [DataRow("en", "Integer|String", true, true, "v: Integer or String (inferred)")]
    [DataRow("en", "Integer", false, true, "v: at least Integer (inferred)")]
    [DataRow("fr", "Integer|Long|String", true, false, "v : Integer, Long ou String")]
    [DataRow("fr", "Integer|String", false, false, "v : au moins Integer ou String")]
    [DataRow("fr", "Integer", true, true, "v : Integer (inféré)")]
    [DataRow("de", "Integer|String", false, true, "v: at least Integer or String (inferred)")]
    public void Candidates_NameEveryType_SayingWhenTheSetIsOpen_OrInferred(string language, string types, bool isComplete, bool isInferred, string expected)
        => Assert.AreEqual(expected, SymbolTexts.Candidates("v", types.Split('|'), isComplete, isInferred, CultureInfo.GetCultureInfo(language)));

    [TestMethod]
    public void Candidates_WithNoType_AreRefused()
        => Assert.ThrowsExactly<ArgumentException>(() => SymbolTexts.Candidates("v", [], isComplete: true, isInferred: false));

    [TestMethod]
    [DataRow("en", "inferred")]
    [DataRow("fr", "inféré")]
    [DataRow("de", "inferred")]
    public void Inferred_IsInTheLanguageOfTheReader(string language, string expected)
        => Assert.AreEqual(expected, SymbolTexts.Inferred(CultureInfo.GetCultureInfo(language)));

    [TestMethod]
    public void TheTexts_AreInTheCurrentUICulture_WhenNoCultureIsGiven()
    {
        var current = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr");
            Assert.AreEqual("Membre de Module1", SymbolTexts.MemberOf("Module1"));
            Assert.AreEqual("Groupe de contrôles de type VB.Label", SymbolTexts.ControlArrayOf("VB.Label"));
            Assert.AreEqual("Form1 (instance par défaut)", SymbolTexts.DefaultInstance("Form1"));
            Assert.AreEqual("Ajout de RD-VBA : la bibliothèque de types de VB ne le déclare pas.", SymbolTexts.LibraryAddition("VB"));
            Assert.AreEqual("d : Scripting.Dictionary (inféré)", SymbolTexts.Candidates("d", ["Scripting.Dictionary"], true, true));
            Assert.AreEqual("inféré", SymbolTexts.Inferred());
        }
        finally
        {
            CultureInfo.CurrentUICulture = current;
        }
    }
}
