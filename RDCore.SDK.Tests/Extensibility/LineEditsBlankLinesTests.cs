using RDCore.SDK.Extensibility.Diagnostics;
using RDCore.SDK.Model.AST;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.AST.Statements;
using RDCore.SDK.Model.Source;

namespace RDCore.Tests.Extensibility;

/// <summary>
/// Whole lines removed with the blank lines next to them that they would leave behind: the module reads as if the lines had never been written.
/// </summary>
/// <remarks>
/// A row's layout is the module, one character per line: <c>D</c> a declaration, <c>M</c> a member that stays, <c>X</c> a member that is removed (two
/// <c>X</c> together are one member of two lines), <c>C</c> a comment, <c>_</c> a blank line. The text ends with a line end after its last line, unless the
/// row says it does not.
/// </remarks>
[TestClass]
public sealed class LineEditsBlankLinesTests
{
    private const int LineLength = 7;
    private static readonly Uri Module = new("file:///c:/ws/Module1.bas");
    private static int _next;

    private static SyntaxNodeId Id() => new(Module.ToString(), [Interlocked.Increment(ref _next)]);

    private static SourceLocation At(int startLine, int startCharacter, int endLine, int endCharacter)
        => new() { Uri = Module, Range = new SourceRange(startLine, startCharacter, endLine, endCharacter) };

    // the module a layout describes, and the lines of each member it removes.
    private static (ModuleParseResult Parse, SourceRange[] Removed) Of(string layout, bool endsWithALineEnd)
    {
        var nodes = new List<SyntaxNode>();
        var comments = new List<CommentTriviaNode>();
        var removed = new List<MemberDeclarationNode>();
        for (var line = 0; line < layout.Length; line++)
        {
            switch (layout[line])
            {
                case 'D':
                    nodes.Add(new KeywordStatementNode(Id(), At(line, 0, line, LineLength), "Private", []));
                    break;
                case 'C':
                    comments.Add(new CommentTriviaNode(Id(), At(line, 0, line, LineLength), "' note"));
                    break;
                case 'M':
                case 'X':
                    var last = line;
                    while (layout[line] == 'X' && last + 1 < layout.Length && layout[last + 1] == 'X')
                    {
                        last++;
                    }

                    var member = new MemberDeclarationNode(Id(), At(line, 0, last, LineLength), [], $"Member{line}", MemberKind.Procedure);
                    nodes.Add(member);
                    if (layout[line] == 'X')
                    {
                        removed.Add(member);
                    }

                    line = last;
                    break;
            }
        }

        var end = endsWithALineEnd ? new SourcePosition(layout.Length, 0) : new SourcePosition(layout.Length - 1, LineLength);
        var parse = new ModuleParseResult
        {
            SyntaxTree = new ModuleNode(Id(), new SourceLocation { Uri = Module, Range = new SourceRange(SourcePosition.Zero, end) }, [.. nodes]),
            Trivia = [.. comments],
            LineEnding = "\r\n",
        };
        return (parse, [.. removed.Select(member => LineEdits.WholeLinesOf(parse, member) ?? throw new AssertFailedException("premise: whole lines"))]);
    }

    [TestMethod]
    [DataRow("M_X_M", true, new[] { 2, 0, 4, 0 }, DisplayName = "between two members: the blank line after it goes, one stays")]
    [DataRow("D_X_M", true, new[] { 2, 0, 4, 0 }, DisplayName = "the first member after the declarations: one blank line stays")]
    [DataRow("M_X", true, new[] { 1, 0, 3, 0 }, DisplayName = "the last member of the module: the blank line before it goes")]
    [DataRow("M_X_", true, new[] { 1, 0, 4, 0 }, DisplayName = "the last member, a blank line after it: both go")]
    [DataRow("D_X", false, new[] { 1, 0, 2, LineLength }, DisplayName = "the last member of a text without a line end: the blank line before it goes")]
    [DataRow("X_M", true, new[] { 0, 0, 2, 0 }, DisplayName = "the first line of the module: the blank line after it goes")]
    [DataRow("MXM", true, new[] { 1, 0, 2, 0 }, DisplayName = "no blank line around it: none goes")]
    [DataRow("M_XM", true, new[] { 2, 0, 3, 0 }, DisplayName = "a blank line before it only: it stays")]
    [DataRow("MX_M", true, new[] { 1, 0, 2, 0 }, DisplayName = "a blank line after it only: it stays")]
    [DataRow("M_CX_M", true, new[] { 3, 0, 4, 0 }, DisplayName = "a comment directly above it: no line goes but its own")]
    [DataRow("M__X__M", true, new[] { 3, 0, 5, 0 }, DisplayName = "two blank lines on each side: only the one directly after it goes")]
    [DataRow("M_XX_M", true, new[] { 2, 0, 5, 0 }, DisplayName = "a member of two lines between two members")]
    public void TheLinesOfARemovedMember_GoWithTheBlankLinesTheyLeave(string layout, bool endsWithALineEnd, int[] expected)
    {
        var (parse, removed) = Of(layout, endsWithALineEnd);

        var ranges = LineEdits.WithTheBlankLinesTheyLeave(parse, removed);

        Assert.AreEqual(new SourceRange(expected[0], expected[1], expected[2], expected[3]), ranges.Single());
    }

    [TestMethod]
    [DataRow("M_X_X_M", true, new[] { 2, 0, 6, 0 }, DisplayName = "between two members, a blank line between them: one blank line stays")]
    [DataRow("M_X_X", true, new[] { 1, 0, 5, 0 }, DisplayName = "the last members of the module: no blank line stays")]
    [DataRow("MX_X_M", true, new[] { 1, 0, 4, 0 }, DisplayName = "no blank line before them: the blank line after them stays")]
    public void TwoMembersOnlyBlankLinesSeparate_AreRemovedAsOne(string layout, bool endsWithALineEnd, int[] expected)
    {
        var (parse, removed) = Of(layout, endsWithALineEnd);

        var ranges = LineEdits.WithTheBlankLinesTheyLeave(parse, removed);

        Assert.AreEqual(new SourceRange(expected[0], expected[1], expected[2], expected[3]), ranges.Single());
    }

    [TestMethod]
    public void TwoMembersAMemberSeparates_AreRemovedApart()
    {
        var (parse, removed) = Of("M_X_M_X", endsWithALineEnd: true);

        var ranges = LineEdits.WithTheBlankLinesTheyLeave(parse, removed);

        CollectionAssert.AreEqual(new[] { new SourceRange(2, 0, 4, 0), new SourceRange(5, 0, 7, 0) }, ranges.ToArray());
    }

    [TestMethod]
    public void WithoutASyntaxTree_TheLinesAreTheGivenOnes()
    {
        var given = new[] { new SourceRange(3, 0, 4, 0), new SourceRange(1, 0, 2, 0) };

        var ranges = LineEdits.WithTheBlankLinesTheyLeave(new ModuleParseResult(), given);

        CollectionAssert.AreEqual(new[] { given[1], given[0] }, ranges.ToArray());
    }
}
