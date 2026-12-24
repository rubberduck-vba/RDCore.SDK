using RDCore.SDK.Formatting;

namespace RDCore.Tests.Formatting;

/// <summary>
/// The two lines a line break typed in a string literal leaves: the literal closed, or split in two that are joined.
/// </summary>
[TestClass]
public sealed class StringLineBreakTests
{
    // the lines a break leaves, | where the caret was when it was typed: the last line's caret is at its start.
    private static string Broken(params string[] typed)
    {
        var broken = Array.FindIndex(typed, text => text.Contains('|'));
        var at = typed[broken].IndexOf('|');
        string[] lines = [.. typed[..broken], typed[broken][..at], typed[broken][(at + 1)..], .. typed[(broken + 1)..]];
        return StringLineBreak.Break(lines, broken + 1, 0, splits: true) is { } both ? $"{both.Ended}|{both.Started}" : "as they are";
    }

    [TestMethod]
    [DataRow("x = \"abc|", "x = \"abc\"|")]
    [DataRow("x = \"a\"\"b|", "x = \"a\"\"b\"|", DisplayName = "a doubled quote is of the literal")]
    [DataRow("x = \"abc\"\"|", "x = \"abc\"\"\"|", DisplayName = "a doubled quote at the end leaves the literal open")]
    [DataRow("x = \"it's|", "x = \"it's\"|", DisplayName = "an apostrophe in a literal starts no comment")]
    [DataRow("x = \"abc  |", "x = \"abc  \"|", DisplayName = "the spaces at the end are of the literal")]
    [DataRow("#Const A = \"x|", "#Const A = \"x\"|", DisplayName = "a directive")]
    [DataRow("x = \"abc|def", "x = \"abc\"|def", DisplayName = "text after the caret that does not close the literal is not changed")]
    public void ALiteralThatNothingCloses_GetsItsClosingQuote(string typed, string expected)
        => Assert.AreEqual(expected, Broken(typed));

    [TestMethod]
    [DataRow("x = \"abc|def\"", "x = \"abc\" & _|\"def\"")]
    [DataRow("x = \"abc|\"", "x = \"abc\" & _|\"\"", DisplayName = "right before the closing quote")]
    [DataRow("x = \"a|\"\"b\"", "x = \"a\" & _|\"\"\"b\"", DisplayName = "before a doubled quote")]
    [DataRow("x = \"a\"|\"b\"", "x = \"a\"\"\" & _|\"b\"", DisplayName = "between the two of a doubled quote, after both")]
    [DataRow("Foo \"a|b\", \"c\" ' it's", "Foo \"a\" & _|\"b\", \"c\" ' it's", DisplayName = "what follows the literal goes with its end")]
    [DataRow("Private Const A = \"a|b\"", "Private Const A = \"a\" & _|\"b\"", DisplayName = "a constant's value is an expression")]
    public void ALiteralThatWasClosed_IsSplitInTwo(string typed, string expected)
        => Assert.AreEqual(expected, Broken(typed));

    [TestMethod]
    [DataRow("x = \"abc\"|", DisplayName = "after a literal")]
    [DataRow("x = 1 ' say \"a|b\"", DisplayName = "in a comment")]
    [DataRow("Rem say \"a|b\"", DisplayName = "in a Rem comment")]
    [DataRow("[a\"b] = 1|", DisplayName = "after a name in brackets that has a quote")]
    [DataRow("x = \"abc _|", DisplayName = "a line that may be continued")]
    [DataRow("x = \"a\"|\"b", DisplayName = "between the two of a doubled quote, in a string that is not closed")]
    [DataRow("#Const A = \"x|y\"", DisplayName = "in a directive")]
    [DataRow("Attribute VB_Description = \"x|y\"", DisplayName = "in an attribute")]
    [DataRow("Private Declare PtrSafe Sub A Lib \"x|y\" ()", DisplayName = "in the Lib of a Declare")]
    public void ALineThatTakesNoQuote_IsLeftAsItIs(string typed)
        => Assert.AreEqual("as they are", Broken(typed));

    [TestMethod]
    public void WhatContinuesALine_IsOfItsStatement()
    {
        Assert.AreEqual("as they are", Broken("' a comment _", "say \"a|b\""), "a comment's text");
        Assert.AreEqual("as they are", Broken("Declare Sub A _", "Lib \"x|y\""), "a Declare's library");
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(1, 0)]
    [DataRow(0, 1)]
    public void AContinuationMoreThanALineTakes_IsNotWritten(int above, int below)
    {
        // a statement with one line fewer than it can have, the break in one of them, and then one with as many.
        string[] Lines(int more)
        {
            var others = StringLineBreak.MaxLineContinuations - 1 + more;
            var after = below > 0 ? others : above > 0 ? 0 : others / 2;
            var before = others - after;
            return [.. Enumerable.Range(0, before).Select(index => index == 0 ? "x = a & _" : "a & _"), after > 0 ? "\"b|c\" & _" : "\"b|c\"",
                .. Enumerable.Range(1, after).Select(index => index == after ? "a" : "a & _")];
        }

        StringAssert.StartsWith(Broken(Lines(0)), "\"b\" & _|");
        Assert.AreEqual("as they are", Broken(Lines(1)));
    }

    // what is before the caret is the indentation an editor gave the line, and not of the literal.
    [TestMethod]
    public void TheIndentationBeforeTheCaret_IsNotOfTheLiteral()
    {
        Assert.AreEqual<(string, string)?>(("    x = \"abc\" & _", "    \"  def\""), StringLineBreak.Break(["    x = \"abc", "      def\""], 1, 4, splits: true));
        Assert.AreEqual<(string, string)?>(("    x = \"abc\" & _", "\"      def\""), StringLineBreak.Break(["    x = \"abc", "      def\""], 1, 0, splits: true));
    }

    [TestMethod]
    public void WhenLiteralsAreNotSplit_OneThatIsOpenIsClosedAllTheSame()
    {
        Assert.IsNull(StringLineBreak.Break(["x = \"abc", "def\""], 1, 0, splits: false));
        Assert.AreEqual<(string, string)?>(("x = \"abc\"", "def"), StringLineBreak.Break(["x = \"abc", "def"], 1, 0, splits: false));
    }
}
