using RDCore.SDK.Model.Symbols;

namespace RDCore.Tests.Model.Symbols;

/// <summary>
/// The names a mistyped name may have been meant for: those a few edits from it, the number of edits growing with the length of the name.
/// </summary>
[TestClass]
public sealed class NearMissesTests
{
    private static readonly string[] Libraries = ["Scripting", "Excel", "Word", "MSForms", "stdole"];

    [TestMethod]
    [DataRow("Scriptng", "Scripting", DisplayName = "a character left out")]
    [DataRow("Scriptiing", "Scripting", DisplayName = "a character added")]
    [DataRow("Scripxing", "Scripting", DisplayName = "a character changed")]
    [DataRow("Excle", "Excel", DisplayName = "two neighbouring characters swapped, which is one edit")]
    [DataRow("SCRIPTING", "Scripting", DisplayName = "no more than the letter case")]
    public void AMistypedName_IsNearTheNameItWasMeantFor(string mistyped, string meant)
        => CollectionAssert.AreEqual(new[] { meant }, NearMisses.Of(mistyped, Libraries).ToArray());

    [TestMethod]
    [DataRow("Zzzzzzzzz", DisplayName = "a name nothing is near")]
    [DataRow("Scripts", DisplayName = "a name two edits from one, which a name of seven characters does not allow")]
    [DataRow("Excl2x", DisplayName = "two edits of a name of six characters")]
    public void AFarName_HasNoNearMiss(string name)
        => Assert.AreEqual(0, NearMisses.Of(name, Libraries).Count);

    [TestMethod]
    public void TheNameItself_IsNoMissOfItself()
        => CollectionAssert.AreEqual(Array.Empty<string>(), NearMisses.Of("Excel", ["Excel"]).ToArray());

    [TestMethod]
    public void ANameOfTwoCharacters_IsNearOnlyANameThatDiffersInLetterCase()
    {
        CollectionAssert.AreEqual(new[] { "VB" }, NearMisses.Of("vb", ["VB", "VBA", "Vc"]).ToArray());
    }

    [TestMethod]
    public void TheNearestComeFirst_ThoseAsNearInAlphabeticalOrder_EachOnce()
    {
        var found = NearMisses.Of("Scriptin", ["Scripts", "Scripting", "SCRIPTIN", "scripting", "Scriptink"]);

        CollectionAssert.AreEqual(new[] { "SCRIPTIN", "Scripting", "Scriptink", "Scripts" }, found.ToArray());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("  ")]
    public void ABlankName_HasNoNearMiss(string name)
        => Assert.AreEqual(0, NearMisses.Of(name, ["", " ", "a"]).Count);

    [TestMethod]
    public void ABlankCandidate_IsNoMiss()
        => Assert.AreEqual(0, NearMisses.Of("ab", ["", "  "]).Count);

    [TestMethod]
    [DataRow(1, 0)]
    [DataRow(2, 0)]
    [DataRow(3, 1)]
    [DataRow(7, 1)]
    [DataRow(8, 2)]
    [DataRow(11, 2)]
    [DataRow(12, 3)]
    [DataRow(40, 3)]
    public void TheEditsAllowed_GrowWithTheLengthOfTheName(int length, int expected)
        => Assert.AreEqual(expected, NearMisses.AllowedEdits(length));
}
