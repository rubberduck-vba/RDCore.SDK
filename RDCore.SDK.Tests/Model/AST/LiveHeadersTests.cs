using RDCore.SDK.Model.AST;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Source;

namespace RDCore.Tests.Model.AST;

/// <summary>
/// A procedure whose header is written once in each branch of an <c>#If</c> block has the header of the live branch (<strong>MS-VBAL §3.4</strong>).
/// </summary>
[TestClass]
public sealed class LiveHeadersTests
{
    private static readonly Uri Module = new("file:///c:/ws/Module1.bas");
    private static readonly Uri Other = new("file:///c:/ws/Module2.bas");
    private static int _next;

    private static SyntaxNodeId Id() => new(Module.ToString(), [Interlocked.Increment(ref _next)]);

    private static SourceLocation At(int line, Uri? file = null) => new(file ?? Module, new SourceRange(line, 0, line, 20));

    // a branch of one line: it ends where the line of the next directive starts.
    private static SourceLocation Branch(int line, Uri? file = null) => new(file ?? Module, new SourceRange(line, 0, line + 1, 0));

    private static ModuleNode ModuleOf(params SyntaxNode[] children) => new(Id(), At(0), [.. children]);

    // a header with one parameter, named for the line it is written on.
    private static MemberDeclarationNode Header(int line, MemberKind kind = MemberKind.Function)
        => new(Id(), At(line), [new ParameterDeclarationNode(Id(), At(line), $"OnLine{line}")], "F", kind);

    // the procedure as the parser makes it: its own header with a body of two statements and an End ten lines after it, and the headers of the other branches.
    private static MemberDeclarationNode Procedure(MemberDeclarationNode own, params MemberDeclarationNode[] others)
    {
        var start = own.SourceLocation.Range.Start;
        var end = new SourceRange(start.Line + 10, 0, start.Line + 10, 12);
        return own with
        {
            SourceLocation = new SourceLocation(Module, new SourceRange(start, end.End)),
            Children =
            [
                .. own.Children,
                new SimpleNameExpressionNode(Id(), At(start.Line + 8), "first"),
                new SimpleNameExpressionNode(Id(), At(start.Line + 9), "second"),
            ],
            EndRange = end,
            HeaderAlternatives = [.. others],
        };
    }

    private static ExternalMemberDeclarationNode Declare(int line, Uri? file = null) => new(Id(), At(line, file), [], "Ticks");

    private static MemberDeclarationNode ProcedureOf(ModuleNode module) => module.Children.OfType<MemberDeclarationNode>().Single(member => member.Name == "F");

    private static string ParameterOf(MemberDeclarationNode header) => header.HeaderChildren.Cast<ParameterDeclarationNode>().Single().Name;

    private static string[] AlternativesOf(MemberDeclarationNode procedure) => [.. procedure.HeaderAlternatives.Select(ParameterOf)];

    [TestMethod]
    public void TheLiveHeader_IsTheProceduresOwn_WithTheBody()
    {
        var live = Header(4);
        var written = Procedure(Header(2), live);

        var procedure = ProcedureOf(ModuleOf(written).WithLiveHeaders([Branch(2)]));

        Assert.AreEqual(live.Identity, procedure.Identity);
        CollectionAssert.AreEqual(new[] { live.Children[0], written.Children[1], written.Children[2] }, procedure.Children.ToArray());
        Assert.AreEqual(new SourceRange(4, 0, 12, 12), procedure.SourceLocation.Range);
        Assert.AreEqual(written.EndRange, procedure.EndRange);
    }

    [TestMethod]
    public void TheDeadHeader_IsAnAlternative_WithoutTheBody_ThatEndsWhereItsBranchDoes()
    {
        var written = Procedure(Header(2), Header(4));

        var former = ProcedureOf(ModuleOf(written).WithLiveHeaders([Branch(2)])).HeaderAlternatives.Single();

        Assert.AreEqual(written.Identity, former.Identity);
        CollectionAssert.AreEqual(new[] { written.Children[0] }, former.Children.ToArray());
        Assert.AreEqual(new SourceRange(2, 0, 3, 0), former.SourceLocation.Range);
        Assert.IsNull(former.EndRange);
        Assert.IsEmpty(former.HeaderAlternatives);
    }

    // a block nested in a dead branch: the header ends with the branch of the inner block.
    [TestMethod]
    public void ADeadHeaderInNestedDeadBranches_EndsWhereTheInnermostDoes()
    {
        var outer = new SourceLocation(Module, new SourceRange(1, 0, 6, 0));

        var procedure = ProcedureOf(ModuleOf(Procedure(Header(2), Header(4), Header(7))).WithLiveHeaders([outer, Branch(2)]));

        Assert.AreEqual("OnLine7", ParameterOf(procedure));
        Assert.AreEqual(new SourcePosition(3, 0), procedure.HeaderAlternatives[0].SourceLocation.Range.End);
    }

    [TestMethod]
    [DataRow(2, 4, 6)]
    [DataRow(4, 2, 6)]
    public void OfThreeHeaders_TheLiveOneIsTaken_AndTheOthersAreInSourceOrder(int own, int second, int live)
    {
        var procedure = ProcedureOf(ModuleOf(Procedure(Header(own), Header(second), Header(live))).WithLiveHeaders([Branch(own), Branch(second)]));

        Assert.AreEqual("OnLine6", ParameterOf(procedure));
        CollectionAssert.AreEqual(new[] { "OnLine2", "OnLine4" }, AlternativesOf(procedure));
    }

    [TestMethod]
    public void EachProcedure_TakesItsOwnLiveHeader()
    {
        var module = ModuleOf(Procedure(Header(2), Header(4)), Procedure(Header(22), Header(24))).WithLiveHeaders([Branch(2), Branch(22)]);

        CollectionAssert.AreEqual(new[] { "OnLine4", "OnLine24" }, module.Children.Cast<MemberDeclarationNode>().Select(ParameterOf).ToArray());
    }

    [TestMethod]
    public void AProcedureWhoseOwnHeaderIsLive_KeepsIt()
    {
        var written = ModuleOf(Procedure(Header(2), Header(4)));

        Assert.AreSame(written, written.WithLiveHeaders([Branch(4)]));
        Assert.AreSame(written, written.WithLiveHeaders([]));
    }

    [TestMethod]
    public void AProcedureWhoseEveryHeaderIsDead_KeepsItsOwn()
    {
        var written = ModuleOf(Procedure(Header(2), Header(4)));

        Assert.AreSame(written, written.WithLiveHeaders([Branch(2), Branch(4)]));
    }

    // #If Mac Then / Function F / #Else / Sub F / #End If / End Function: the End Function doesn't close the live Sub.
    [TestMethod]
    public void ALiveHeaderThatAnotherStatementCloses_IsNotTaken()
    {
        var written = ModuleOf(Procedure(Header(2, MemberKind.Function), Header(4, MemberKind.Procedure)));

        Assert.AreSame(written, written.WithLiveHeaders([Branch(2)]));
    }

    // End Property closes every accessor.
    [TestMethod]
    public void ALiveAccessorOfAnotherKind_IsTaken()
    {
        var written = ModuleOf(Procedure(Header(2, MemberKind.PropertyLet), Header(4, MemberKind.PropertySet)));

        Assert.AreEqual(MemberKind.PropertySet, ProcedureOf(written.WithLiveHeaders([Branch(2)])).MemberKind);
    }

    [TestMethod]
    public void ADeclarationWrittenBeforeTheLiveHeader_ComesBeforeTheProcedure()
    {
        var declare = Declare(4);

        var module = ModuleOf(Procedure(Header(2), Header(5)), declare).WithLiveHeaders([Branch(2)]);

        CollectionAssert.AreEqual(new[] { "Ticks", "F" }, module.Children.Cast<MemberDeclarationNode>().Select(member => member.Name).ToArray());
        Assert.AreSame(declare, module.Children[0]);
    }

    // the children of a module written in two files: a position in one says nothing of a position in the other.
    [TestMethod]
    public void ADeclarationOfAnotherFile_StaysWhereItIs()
    {
        var module = ModuleOf(Procedure(Header(2), Header(5)), Declare(4, Other)).WithLiveHeaders([Branch(2)]);

        CollectionAssert.AreEqual(new[] { "F", "Ticks" }, module.Children.Cast<MemberDeclarationNode>().Select(member => member.Name).ToArray());
        Assert.AreEqual("OnLine5", ParameterOf(ProcedureOf(module)));
    }

    [TestMethod]
    public void WhenTheOtherBranchIsLiveAgain_ItsHeaderIsBack()
    {
        var written = ModuleOf(Procedure(Header(2), Header(5)), Declare(4));

        var again = written.WithLiveHeaders([Branch(2)]).WithLiveHeaders([Branch(5)]);

        var (first, back) = (ProcedureOf(written), ProcedureOf(again));
        Assert.AreSame(back, again.Children[0]);
        Assert.AreEqual(first.Identity, back.Identity);
        Assert.AreEqual(first.SourceLocation, back.SourceLocation);
        Assert.AreEqual(first.EndRange, back.EndRange);
        CollectionAssert.AreEqual(first.Children.ToArray(), back.Children.ToArray());
        CollectionAssert.AreEqual(new[] { "OnLine5" }, AlternativesOf(back));
    }

    [TestMethod]
    public void ADeadBranchOfAnotherFile_ChangesNoHeader()
    {
        var written = ModuleOf(Procedure(Header(2), Header(4)));

        Assert.AreSame(written, written.WithLiveHeaders([Branch(2, Other)]));
    }

    [TestMethod]
    public void TheTreesOfAParse_HaveTheirLiveHeaders_ThoseOfItsBlocksToo()
    {
        var block = new BlockModule("Class1", ModuleType.ClassModule, Module, new SourceRange(20, 0, 40, 9), ModuleOf(Procedure(Header(22), Header(24))));
        var parse = ModuleParseResult.Success(ModuleOf(Procedure(Header(2), Header(4)))) with { BlockModules = [block] };

        var live = parse.WithLiveHeaders([Branch(2), Branch(22)]);

        Assert.AreEqual("OnLine4", ParameterOf(ProcedureOf(live.SyntaxTree!)));
        Assert.AreEqual("OnLine24", ParameterOf(ProcedureOf(live.BlockModules.Single().SyntaxTree)));
        Assert.AreSame(parse, parse.WithLiveHeaders([Branch(4), Branch(24)]));
    }
}
