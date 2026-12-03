using RDCore.SDK.Model.Source;
using RDCore.SDK.Semantics.Refactoring;

namespace RDCore.SDK.Tests.Semantics;

/// <summary>
/// The lines of a text, for edits made of it: the indent of a line, and the range that removes whole lines and leaves no blank line.
/// </summary>
[TestClass]
public sealed class TextLinesIndentTests
{
    private const string Text = "Option Explicit\r\n    Private a As Long\r\n\tPrivate b As Long\r\nPublic Sub Main()";

    [TestMethod]
    [DataRow(0, "", DisplayName = "a line that starts with no blank")]
    [DataRow(1, "    ", DisplayName = "spaces")]
    [DataRow(2, "\t", DisplayName = "a tab")]
    public void TheIndentOfALine_IsTheBlanksItStartsWith(int line, string indent)
        => Assert.AreEqual(indent, TextLines.Of(Text).IndentOf(line));

    // the white space .NET knows and the parser's lexer does not read as a blank: a no-break space, a form feed, a vertical tab, the ideographic space.
    [TestMethod]
    [DataRow(" Dim x", "", DisplayName = "a no-break space")]
    [DataRow("\fDim x", "", DisplayName = "a form feed")]
    [DataRow("\vDim x", "", DisplayName = "a vertical tab")]
    [DataRow(" \t　Dim x", " \t", DisplayName = "an ideographic space after a space and a tab")]
    public void TheIndentOfALine_IsOnlyItsSpacesAndTabs(string line, string indent)
        => Assert.AreEqual(indent, TextLines.Of($"Option Explicit\r\n{line}").IndentOf(1));

    [TestMethod]
    [DataRow("", true, DisplayName = "an empty line")]
    [DataRow(" \t ", true, DisplayName = "spaces and a tab")]
    [DataRow(" ", false, DisplayName = "a no-break space")]
    [DataRow("\f", false, DisplayName = "a form feed")]
    [DataRow("　", false, DisplayName = "an ideographic space")]
    public void ALine_IsBlank_WhenItHasNothingButSpacesAndTabs(string line, bool blank)
    {
        var lines = TextLines.Of($"Option Explicit\r\n{line}x");

        Assert.AreEqual(blank, lines.IsBlankBefore(new SourcePosition(1, line.Length)), "before what is written on the line");
        Assert.AreEqual(blank, TextLines.Of($"Option Explicit\r\n{line}\r\nDim x").IsBlank(1), "the whole line");
        Assert.AreEqual(blank, TextLines.Of($"Option Explicit\r\nx{line}\r\nDim x").IsBlankAfter(new SourcePosition(1, 1)), "after what is written");
    }

    [TestMethod]
    public void WholeLines_EndAtTheStartOfTheLineAfterThem()
        => Assert.AreEqual(new SourceRange(new SourcePosition(1, 0), new SourcePosition(3, 0)), TextLines.Of(Text).WholeLines(1, 2));

    [TestMethod]
    public void TheLastLineOfATextThatDoesNotEndIt_IsRemovedWithTheLineEndBeforeIt()
        => Assert.AreEqual(new SourceRange(new SourcePosition(2, 18), new SourcePosition(3, 17)), TextLines.Of(Text).WholeLines(3, 3));

    [TestMethod]
    public void AllTheLines_AreAllTheText()
        => Assert.AreEqual(new SourceRange(SourcePosition.Zero, new SourcePosition(3, 17)), TextLines.Of(Text).WholeLines(0, 3));
}
