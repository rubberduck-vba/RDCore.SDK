using RDCore.SDK.Formatting;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Platform.Protocol;

namespace RDCore.Tests.Formatting;

/// <summary>
/// What a key changes beside its own effect, as text, caret, key and result: | is the caret, and what is between ‹ and › is selected.
/// </summary>
[TestClass]
public sealed class KeyEditsTests
{
    private const string Nothing = "nothing";
    private static readonly CodeFormattingOptions Options = CodeFormattingOptions.Default;

    private static SourcePosition PositionOf(string text, int offset)
    {
        var before = ModuleIndenter.LinesIn(text[..offset]);
        return new SourcePosition(before.Length - 1, before[^1].Length);
    }

    private static int OffsetOf(string text, SourcePosition position)
    {
        var (lines, ends) = (ModuleIndenter.LinesIn(text), ModuleIndenter.LineEndsIn(text));
        return Enumerable.Range(0, position.Line).Sum(line => lines[line].Length + ends[line].Length) + position.Character;
    }

    private static (string Text, int Caret) Read(string marked) => (marked.Replace("|", string.Empty), marked.IndexOf('|'));

    // the text with the edits made, and the caret where the protocol has it: after what is written at it.
    private static string Applied(string text, int caret, IEnumerable<(SourceRange Range, string NewText)> edits)
    {
        foreach (var (range, newText) in edits.Reverse())
        {
            var (start, end) = (OffsetOf(text, range.Start), OffsetOf(text, range.End));
            text = text[..start] + newText + text[end..];
            caret = end <= caret ? caret + newText.Length - (end - start) : start < caret || (start == caret && newText.Length > 0) ? start + newText.Length : caret;
        }

        return text.Insert(caret, "|");
    }

    private static string Asked(string text, int caret, KeyEditsKind kind, string? deleted, CodeFormattingOptions options)
    {
        var at = PositionOf(text, caret);
        var edits = KeyEdits.Of(text, new KeyEditsParams { Range = new SourceRange(at, at), Kind = kind, Deleted = deleted }, options);
        return edits is null ? Nothing : Applied(text, caret, edits.Select(edit => (edit.Range, edit.NewText)));
    }

    // Backspace deletes what is before the caret, and the server is asked the rest.
    private static string AfterBackspace(string marked, CodeFormattingOptions? options = null)
    {
        var (text, caret) = Read(marked);
        return Asked(text.Remove(caret - 1, 1), caret - 1, KeyEditsKind.DeletedOpener, text[(caret - 1)..caret], options ?? Options);
    }

    private static string AfterCtrlEnter(string marked, CodeFormattingOptions? options = null)
    {
        var (text, caret) = Read(marked);
        return Asked(text, caret, KeyEditsKind.BreakString, null, options ?? Options);
    }

    // the lines Enter leaves in a string literal, not indented: what the edits of the line break write.
    private static string AfterEnter(string marked, string lineEnd)
    {
        var (text, caret) = Read(marked);
        string[] lines = [.. ModuleIndenter.LinesIn(text[..caret]), .. ModuleIndenter.LinesIn(text[caret..])];
        var line = ModuleIndenter.LinesIn(text[..caret]).Length;
        if (StringLineBreak.Break(lines, line, 0, splits: true) is not { } broken)
        {
            return Nothing;
        }

        (lines[line - 1], lines[line]) = (broken.Ended, "        " + broken.Started.Insert(1, "|"));
        return string.Join(lineEnd, lines);
    }

    [TestMethod]
    [DataRow("x = (|2 + 2)", "x = |2 + 2")]
    [DataRow("((|2 + 2) + 42)", "(|2 + 2 + 42)", DisplayName = "the inner of two")]
    [DataRow("(|(2 + 2) + 42)", "|(2 + 2) + 42", DisplayName = "the outer of two")]
    [DataRow("(|a & \")\" & b)", "|a & \")\" & b", DisplayName = "a closer in a string")]
    [DataRow("(|a & [x)] & b)", "|a & [x)] & b", DisplayName = "a closer in a name in brackets")]
    [DataRow("(| _\n a _ ' )\n", Nothing, DisplayName = "a closer in a comment")]
    [DataRow("(|a) ' )", "|a ' )", DisplayName = "a closer before a comment that has one")]
    [DataRow("[|a b] = 1", "|a b = 1", DisplayName = "a name in brackets")]
    [DataRow("x = \"|abc\"", "x = |abc", DisplayName = "a string")]
    [DataRow("x = \"|a\"\"b\" & y", "x = |a\"\"b & y", DisplayName = "a string that has a doubled quote")]
    public void ADeletedOpener_TakesItsCloser(string typed, string expected)
        => Assert.AreEqual(expected, AfterBackspace(typed));

    [TestMethod]
    [DataRow("(| _\n 1 + 2 _\n)", "| _\n 1 + 2", DisplayName = "with the continuation above it")]
    [DataRow("Foo(| _\n)", "Foo|", DisplayName = "right below the opener")]
    [DataRow("(| _\n a _\n) _\n + 1", "| _\n a _\n + 1", DisplayName = "with its own continuation")]
    [DataRow("(| _\n a _\n) + 1", "| _\n a _\n + 1", DisplayName = "a line that has more is kept")]
    public void ACloserAloneOnItsLine_TakesTheLine(string typed, string expected)
    {
        Assert.AreEqual(expected, AfterBackspace(typed));
        Assert.AreEqual(expected.Replace("\n", "\r\n"), AfterBackspace(typed.Replace("\n", "\r\n")));
    }

    [TestMethod]
    [DataRow("\"abc\"|", DisplayName = "a closing quote")]
    [DataRow("x = \"a\"\"|b\"", DisplayName = "the second of a doubled quote")]
    [DataRow("(|a + b", DisplayName = "no closer")]
    [DataRow("((|a)", DisplayName = "a closer that may be the outer one's")]
    [DataRow("[|a [b]", DisplayName = "a closer that is another name's")]
    [DataRow("x = \"|abc", DisplayName = "a string that is not closed")]
    [DataRow("x = \"|abc & \"d\"", DisplayName = "a quote that would close on another string's opener")]
    [DataRow("' (|a)", DisplayName = "in a comment")]
    [DataRow("x = \"(|a)\"", DisplayName = "in a string")]
    [DataRow("[(|a)] = 1", DisplayName = "in a name in brackets")]
    [DataRow("a|b", DisplayName = "a character that opens nothing")]
    public void ADeletedCharacterWithNoCloserOfItsOwn_ChangesNothingElse(string typed)
        => Assert.AreEqual(Nothing, AfterBackspace(typed));

    [TestMethod]
    [DataRow("\"ab\" & _\n    \"|\"", "\"ab|\"", DisplayName = "an empty second string")]
    [DataRow("\"ab\" & _\n    \"|cd\"", "\"ab|cd\"")]
    [DataRow("\"ab\" & vbNewLine & _\n    \"|cd\"", "\"ab|cd\"", DisplayName = "vbNewLine")]
    [DataRow("\"ab\" & vbCrLf & _\n    \"|cd\"", "\"ab|cd\"", DisplayName = "vbCrLf")]
    [DataRow("\"ab\" & vbCr & _\n    \"|cd\"", "\"ab|cd\"", DisplayName = "vbCr")]
    [DataRow("\"ab\" & VBLF & _\n    \"|cd\"", "\"ab|cd\"", DisplayName = "vbLf, in any case")]
    [DataRow("\"ab\" _\n    & \"|cd\"", "\"ab|cd\"", DisplayName = "the operator on the second line")]
    [DataRow("x = y & \" & \" & _\n\"|cd\" & z", "x = y & \" & |cd\" & z", DisplayName = "a string that looks like what joins two")]
    public void TheDeletedQuoteOfASplitString_JoinsTheTwo(string typed, string expected)
    {
        Assert.AreEqual(expected, AfterBackspace(typed));
        Assert.AreEqual(expected, AfterBackspace(typed.Replace("\n", "\r\n")));
    }

    // the deleted quote's own closer stays too: the join is what was asked for, and it is not made.
    [TestMethod]
    [DataRow("x = \"a\" & _\n\"|1\" * 2", DisplayName = "a product after")]
    [DataRow("x = \"a\" & _\n\"|1\" _\n + 2", DisplayName = "a sum after, on the next line")]
    [DataRow("x = \"a\" & _\n\"|7\" mod 2", DisplayName = "a Mod after")]
    [DataRow("x = 1 + \"2\" & _\n\"|3\"", DisplayName = "a sum before")]
    [DataRow("x = 7 Mod \"2\" & _\n\"|3\"", DisplayName = "a Mod before")]
    [DataRow("x = -\"2\"\"\" & vbNewLine & _\n\"|3\"", DisplayName = "a sign before")]
    public void StringsThatArithmeticTakesOneOf_AreNotJoined(string typed)
        => Assert.AreEqual(Nothing, AfterBackspace(typed));

    [TestMethod]
    [DataRow("x = y & \"a\" & _\n\"|b\" & z", "x = y & \"a|b\" & z", DisplayName = "another &")]
    [DataRow("x = y = \"a\" & _\n\"|b\" And z", "x = y = \"a|b\" And z", DisplayName = "a comparison and an And")]
    [DataRow("x = \"+\" & _\n\"|*\" ' + 1", "x = \"+|*\" ' + 1", DisplayName = "operators in the strings and in a comment")]
    [DataRow("Foo 1 + 2, (\"a\" & _\n\"|b\") + 1", "Foo 1 + 2, (\"a|b\") + 1", DisplayName = "arithmetic on the other side of a comma and a parenthesis")]
    public void StringsThatOnlyLooserOperatorsTake_AreJoined(string typed, string expected)
        => Assert.AreEqual(expected, AfterBackspace(typed));

    [TestMethod]
    [DataRow("x = \"ab\" & \"|cd\"", "x = \"ab\" & |cd", DisplayName = "two strings on one line")]
    [DataRow("x = \"ab\" + _\n\"|cd\"", "x = \"ab\" + _\n|cd", DisplayName = "another operator")]
    [DataRow("x = y & _\n\"|cd\"", "x = y & _\n|cd", DisplayName = "no string above")]
    [DataRow("x = \"ab\" & vbTab & _\n\"|cd\"", "x = \"ab\" & vbTab & _\n|cd", DisplayName = "another constant between")]
    public void TheDeletedQuoteOfAnyOtherString_TakesItsCloser(string typed, string expected)
        => Assert.AreEqual(expected, AfterBackspace(typed));

    [TestMethod]
    [DataRow("x = \"ab|cd\"", "x = \"ab\" & vbNewLine & _\n    \"|cd\"")]
    [DataRow("x = \"|\"", "x = \"\" & vbNewLine & _\n    \"|\"", DisplayName = "an empty string")]
    [DataRow("    Foo \"a|b\", c", "    Foo \"a\" & vbNewLine & _\n        \"|b\", c", DisplayName = "an argument, the second under the first")]
    [DataRow("x = \"a\"|\"b\"", "x = \"a\"\"\" & vbNewLine & _\n    \"|b\"", DisplayName = "between the two of a doubled quote, after both")]
    public void CtrlEnterInAString_SplitsItWithANewLine(string typed, string expected)
    {
        Assert.AreEqual(expected + "\n", AfterCtrlEnter(typed + "\n"));
        Assert.AreEqual((expected + "\n").Replace("\n", "\r\n"), AfterCtrlEnter(typed + "\r\n"), "the new line ends as the one it is written in");
        Assert.AreEqual(expected.Replace("\n", "\r\n"), AfterCtrlEnter(typed), "a text of one line has no line end to follow");
    }

    [TestMethod]
    [DataRow("x = |1", DisplayName = "no string")]
    [DataRow("x = \"ab\"|", DisplayName = "after a string")]
    [DataRow("x = \"ab|cd", DisplayName = "a string that is not closed")]
    [DataRow("' \"ab|cd\"", DisplayName = "in a comment")]
    [DataRow("#Const A = \"x|y\"", DisplayName = "in a directive")]
    [DataRow("Attribute VB_Description = \"x|y\"", DisplayName = "in an attribute")]
    [DataRow("Declare Sub A Lib \"x|y\" ()", DisplayName = "in the Lib of a Declare")]
    public void CtrlEnterAnywhereElse_IsTheKeysOwn(string typed)
        => Assert.AreEqual(Nothing, AfterCtrlEnter(typed));

    [TestMethod]
    public void AStringOnTheLastLineAStatementCanHave_IsNotSplit()
    {
        static string On(int line) => string.Concat(Enumerable.Repeat("a & _\n", line - 1)) + "\"b|c\"";

        Assert.AreNotEqual(Nothing, AfterCtrlEnter(On(24)));
        Assert.AreEqual(Nothing, AfterCtrlEnter(On(25)));
        Assert.AreNotEqual(Nothing, AfterEnter(On(24), "\n"));
        Assert.AreEqual(Nothing, AfterEnter(On(25), "\n"));
    }

    [TestMethod]
    [DataRow("x = \"ab|cd\"")]
    [DataRow("x = \"|\"", DisplayName = "an empty string")]
    [DataRow("x = \"|abc\"", DisplayName = "at the start")]
    [DataRow("x = \"abc|\"", DisplayName = "at the end")]
    [DataRow("x = \"a|\"\"b\" & y", DisplayName = "before a doubled quote")]
    [DataRow("x = \"a\"\"|b\" & y", DisplayName = "after a doubled quote")]
    [DataRow("Foo \"it's|, (\", \"c\" ' it's", DisplayName = "characters that open something elsewhere")]
    [DataRow("x = y & _\n    \"a|b\" & _\n    z", DisplayName = "in a statement of several lines")]
    public void AStringSplitInTwo_IsJoinedAsItWas_WithTheCaret(string typed)
    {
        foreach (var lineEnd in new[] { "\n", "\r\n" })
        {
            var written = typed.Replace("\n", lineEnd) + lineEnd;

            Assert.AreEqual(written, AfterBackspace(AfterEnter(written, lineEnd)), "Enter");
            Assert.AreEqual(written, AfterBackspace(AfterCtrlEnter(written)), "Ctrl+Enter");
        }
    }

    // the caret is put back after the two quotes, which are one character of the text.
    [TestMethod]
    public void AStringSplitInADoubledQuote_IsJoinedAsItWas()
    {
        const string typed = "x = \"a\"|\"b\" & y\n";

        Assert.AreEqual("x = \"a\"\"|b\" & y\n", AfterBackspace(AfterEnter(typed, "\n")), "Enter");
        Assert.AreEqual("x = \"a\"\"|b\" & y\n", AfterBackspace(AfterCtrlEnter(typed)), "Ctrl+Enter");
    }

    [TestMethod]
    public void WhenStringsAreNotSplit_NoneIsSplitOrJoined()
    {
        var off = Options with { SplitStrings = false };

        Assert.AreEqual(Nothing, AfterCtrlEnter("x = \"ab|cd\"", off));
        Assert.AreEqual("\"ab\" & _\n    |cd", AfterBackspace("\"ab\" & _\n    \"|cd\"", off), "the closer of a deleted quote goes all the same");
    }

    // the text once the selection is put in quotes and the edits are made, the selection as an editor keeps it.
    private static string Wrapped(string marked)
    {
        var (start, end) = (marked.IndexOf('‹'), marked.IndexOf('›') - 1);
        var text = marked.Replace("‹", "\"").Replace("›", "\"");
        (start, end) = (start + 1, end + 1);
        var range = new SourceRange(PositionOf(text, start), PositionOf(text, end));
        if (KeyEdits.Of(text, new KeyEditsParams { Range = range, Kind = KeyEditsKind.Wrapped }, Options) is not { } edits)
        {
            return Nothing;
        }

        foreach (var edit in edits.Reverse())
        {
            var at = OffsetOf(text, edit.Range.Start);
            text = text.Insert(at, edit.NewText);
            (start, end) = (at < start ? start + 1 : start, at < end ? end + 1 : end);
        }

        return text.Insert(end, "›").Insert(start, "‹");
    }

    [TestMethod]
    [DataRow("x = ‹say \"hi\"›", "x = \"‹say \"\"hi\"\"›\"")]
    [DataRow("x = ‹\"hi\" he said›", "x = \"‹\"\"hi\"\" he said›\"", DisplayName = "a quote at the start")]
    [DataRow("x = ‹\"a\"\"b\"›", "x = \"‹\"\"a\"\"\"\"b\"\"›\"", DisplayName = "a doubled quote is doubled too")]
    [DataRow("x = \"a ‹b› c\"", "x = \"a \"\"‹b›\"\" c\"", DisplayName = "in a string, the new quotes are of its text")]
    [DataRow("x = ‹hi›", Nothing, DisplayName = "no quote in the text")]
    [DataRow("' ‹say \"hi\"›", Nothing, DisplayName = "in a comment")]
    [DataRow("x = \"a ‹b\" & c›", Nothing, DisplayName = "from in a string to out of it")]
    [DataRow("x = ‹\"a\" & _\n\"b\"›", Nothing, DisplayName = "several lines")]
    public void ASelectionPutInQuotes_HasItsQuotesDoubled(string selected, string expected)
        => Assert.AreEqual(expected, Wrapped(selected));

    [TestMethod]
    [DataRow("\"C:\\\"|\"", "\"C:\\\"|", DisplayName = "after a backslash")]
    [DataRow("x = \"C:\\\"|\" & y", "x = \"C:\\\"| & y", DisplayName = "with code after it")]
    [DataRow("\"ab\"|\"", null, DisplayName = "after anything else")]
    [DataRow("\"C:\\\"\"|", null, DisplayName = "after both quotes")]
    [DataRow("\"C:\\\"|\"\"", null, DisplayName = "before a doubled quote")]
    [DataRow("' C:\\\"|\"", null, DisplayName = "in a comment")]
    [DataRow("x = 1 \\\"|\"", null, DisplayName = "after a division")]
    public void AQuoteTypedBeforeTheClosingOne_GoesOverIt(string typed, string? expected)
    {
        var (text, caret) = Read(typed);
        string After(CodeFormattingOptions options) => Applied(text, caret, KeyEdits.OnQuote(text, PositionOf(text, caret), options).Select(edit
            => (new SourceRange(edit.Range.Start.Line, edit.Range.Start.Character, edit.Range.End.Line, edit.Range.End.Character), edit.NewText)));

        Assert.AreEqual(expected ?? typed, After(Options));
        Assert.AreEqual(typed, After(Options with { FormatOnType = false }));
    }

    [TestMethod]
    public void ARequestThatIsNotOfTheText_HasNoAnswer()
    {
        static object? Of(KeyEditsKind kind, SourceRange range, string? deleted)
            => KeyEdits.Of("x = a)\ny", new KeyEditsParams { Kind = kind, Range = range, Deleted = deleted }, Options);

        Assert.IsNotNull(Of(KeyEditsKind.DeletedOpener, new SourceRange(0, 4, 0, 4), "("));
        Assert.IsNull(Of(KeyEditsKind.DeletedOpener, new SourceRange(0, 4, 0, 4), null), "no character");
        Assert.IsNull(Of(KeyEditsKind.DeletedOpener, new SourceRange(0, 4, 0, 4), "(("), "more than one");
        Assert.IsNull(Of(KeyEditsKind.DeletedOpener, new SourceRange(0, 4, 0, 5), "("), "a range that is no caret");
        Assert.IsNull(Of(KeyEditsKind.DeletedOpener, new SourceRange(0, 7, 0, 7), "("), "past the end of its line");
        Assert.IsNull(Of(KeyEditsKind.Wrapped, new SourceRange(0, 0, 2, 0), null), "past the last line");
        Assert.IsEmpty(KeyEdits.OnQuote("x", new SourcePosition(3, 0), Options));
    }
}
