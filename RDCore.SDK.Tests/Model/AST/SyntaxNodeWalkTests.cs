using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.AST.Statements;
using RDCore.SDK.Model.Source;

namespace RDCore.Tests.Model.AST;

/// <summary>
/// The nodes a node is made of, walked in the order they are written: the array a <c>ReDim</c> resizes, before its bounds; the range clauses of a
/// <c>Case</c>, before the statements of its block.
/// </summary>
[TestClass]
public sealed class SyntaxNodeWalkTests
{
    private static readonly SourceLocation Location = new(new Uri("file:///m.bas"), SourceRange.Empty);

    private static SyntaxNodeId Id() => new("m", []);

    [TestMethod]
    public void TheArrayAReDimResizes_IsWalked_BeforeItsBounds()
    {
        var target = new SimpleNameExpressionNode(Id(), Location, "items");
        var bounds = new RedimBoundsNode(Id(), Location, []);
        var redim = new RedimDeclarationNode(Id(), Location, target, [bounds]);

        var children = redim.ChildNodes().ToList();
        var descendants = redim.Descendants().ToList();

        CollectionAssert.AreEqual(new SyntaxNode[] { target, bounds }, children);
        CollectionAssert.AreEqual(new SyntaxNode[] { target, bounds }, descendants);
    }

    // the range clauses of a Case are its children, each walked once, before the statements of its block, and the values of each as what it is made of.
    [TestMethod]
    public void TheRangeClausesOfACase_AreItsChildren_WalkedOnce_BeforeItsBlock()
    {
        var low = new SimpleNameExpressionNode(Id(), Location, "low");
        var high = new SimpleNameExpressionNode(Id(), Location, "high");
        var value = new SimpleNameExpressionNode(Id(), Location, "value");
        var range = new CaseToRangeClauseNode(Id(), Location, low, high);
        var single = new CaseValueRangeClauseNode(Id(), Location, value);
        var statement = new SimpleNameExpressionNode(Id(), Location, "body");
        var caseBlock = new CaseExpressionStatementNode(Id(), Location, [range, single], new StatementBlock([statement]));

        CollectionAssert.AreEqual(new SyntaxNode[] { range, single }, caseBlock.Children.ToList());
        CollectionAssert.AreEqual(new SyntaxNode[] { range, single, statement }, caseBlock.ChildNodes().ToList());
        CollectionAssert.AreEqual(new SyntaxNode[] { range, low, high, single, value, statement }, caseBlock.Descendants().ToList());
    }

    private static SourceLocation At(int line) => new(new Uri("file:///m.bas"), new SourceRange(line, 0, line, 10));

    // #If VBA7 Then / Function F(ByVal p As LongPtr) / #Else / Function F(ByVal p As Long) / #End If / body / End Function, the main pass having read
    // either branch: each header is walked where it is written, with its parameter, and before the body. ChildNodes walks the procedure's own header only.
    [TestMethod]
    [DataRow(true, DisplayName = "the procedure's own header written first")]
    [DataRow(false, DisplayName = "the procedure's own header written last")]
    public void TheOtherHeadersOfAProcedure_AreWritten_WhereTheirBranchIs(bool ownHeaderFirst)
    {
        var (ownLine, otherLine) = ownHeaderFirst ? (1, 3) : (3, 1);
        var ownParameter = new ParameterDeclarationNode(Id(), At(ownLine), "p");
        var otherParameter = new ParameterDeclarationNode(Id(), At(otherLine), "p");
        var statement = new SimpleNameExpressionNode(Id(), At(5), "body");
        var other = new MemberDeclarationNode(Id(), At(otherLine), [otherParameter], "F", MemberKind.Function);
        var procedure = new MemberDeclarationNode(Id(), At(ownLine), [ownParameter, statement], "F", MemberKind.Function) { HeaderAlternatives = [other] };

        SyntaxNode[] children = ownHeaderFirst ? [ownParameter, other, statement] : [other, ownParameter, statement];
        SyntaxNode[] descendants = ownHeaderFirst ? [ownParameter, other, otherParameter, statement] : [other, otherParameter, ownParameter, statement];
        CollectionAssert.AreEqual(children, procedure.WrittenChildNodes().ToList());
        CollectionAssert.AreEqual(descendants, procedure.WrittenDescendants().ToList());
        CollectionAssert.AreEqual(new SyntaxNode[] { ownParameter, statement }, procedure.ChildNodes().ToList());
        CollectionAssert.AreEqual(
            new SyntaxNode[] { procedure },
            new ModuleNode(Id(), At(0), [procedure]).Descendants().OfType<MemberDeclarationNode>().ToList());
    }

    // the own header last, and the statement its branch's header is followed by written before it: the procedure keeps that statement after its own
    // header's children, and the walk gives each node where it is written.
    [TestMethod]
    public void WhatABranchWritesAfterItsHeader_IsWalked_BeforeALaterOwnHeader()
    {
        var ownParameter = new ParameterDeclarationNode(Id(), At(4), "p");
        var branchStatement = new SimpleNameExpressionNode(Id(), At(2), "first");
        var bodyStatement = new SimpleNameExpressionNode(Id(), At(5), "second");
        var other = new MemberDeclarationNode(Id(), At(1), [], "F", MemberKind.Function);
        var procedure = new MemberDeclarationNode(Id(), At(4), [ownParameter, branchStatement, bodyStatement], "F", MemberKind.Function)
        {
            HeaderAlternatives = [other],
        };

        CollectionAssert.AreEqual(new SyntaxNode[] { other, branchStatement, ownParameter, bodyStatement }, procedure.WrittenChildNodes().ToList());
    }

    // the root first with no parent, then each node as it is written, pre-order, with the node it is written in: the statement of a block under the
    // statement that guards it, and the other header of a procedure under the procedure.
    [TestMethod]
    public void EachNodeIsWalkedWithItsParent_RootFirstWithNone_ThenInTheOrderItIsWritten()
    {
        var other = new MemberDeclarationNode(Id(), At(1), [], "F", MemberKind.Function);
        var inBlock = new SimpleNameExpressionNode(Id(), At(3), "inBlock");
        var condition = new SimpleNameExpressionNode(Id(), At(2), "condition");
        var guard = new WhileWendStatementNode(Id(), At(2), condition, new StatementBlock([inBlock]));
        var procedure = new MemberDeclarationNode(Id(), At(4), [guard], "F", MemberKind.Function) { HeaderAlternatives = [other] };
        var module = new ModuleNode(Id(), At(0), [procedure]);

        var walked = module.WrittenNodesWithParent().ToList();

        CollectionAssert.AreEqual(
            new (SyntaxNode, SyntaxNode?)[]
            {
                (module, null), (procedure, module), (other, procedure), (guard, procedure), (condition, guard), (inBlock, guard),
            },
            walked);
    }

    // a lookup by reference, without the root; a statement of a block and the other header of a procedure have the node they are written in, and two
    // nodes that are equal records are two entries.
    [TestMethod]
    public void TheParentsOfTheNodesWritten_AreFoundByReference_TheRootHasNone()
    {
        var other = new MemberDeclarationNode(Id(), At(1), [], "F", MemberKind.Function);
        var inBlock = new SimpleNameExpressionNode(Id(), At(3), "inBlock");
        var condition = new SimpleNameExpressionNode(Id(), At(2), "condition");
        var guard = new WhileWendStatementNode(Id(), At(2), condition, new StatementBlock([inBlock]));
        var procedure = new MemberDeclarationNode(Id(), At(4), [guard], "F", MemberKind.Function) { HeaderAlternatives = [other] };
        var twin = new SimpleNameExpressionNode(Id(), At(5), "twin");
        var equalTwin = twin with { };
        var module = new ModuleNode(Id(), At(0), [procedure, twin, equalTwin]);

        var parents = module.WrittenParents();

        Assert.AreEqual(twin, equalTwin);
        Assert.AreNotSame(twin, equalTwin);
        Assert.HasCount(7, parents);
        Assert.IsFalse(parents.ContainsKey(module));
        Assert.AreSame(module, parents[procedure]);
        Assert.AreSame(procedure, parents[other]);
        Assert.AreSame(procedure, parents[guard]);
        Assert.AreSame(guard, parents[inBlock]);
        Assert.AreSame(module, parents[twin]);
        Assert.AreSame(module, parents[equalTwin]);
    }

    // If, single-line If, Select Case, For, declared bounds and ReDim: the order a walk gives. A block If gives ElseIf and Else before Then's statements.
    [TestMethod]
    public void EveryKindOfHolder_IsWalkedInTheSameOrder()
    {
        SimpleNameExpressionNode Name(string name) => new(Id(), Location, name);
        static void Walks(SyntaxNode node, params SyntaxNode[] expected) => CollectionAssert.AreEqual(expected, node.Descendants().ToList());

        var (c, t, e, c2, e2) = (Name("c"), Name("then"), Name("else"), Name("elseIfCondition"), Name("elseIf"));
        var elseIfBlock = new ElseIfBlockStatementNode(Id(), Location, c2, new StatementBlock([e2]));
        var elseBlock = new ElseBlockStatementNode(Id(), Location, new StatementBlock([e]));
        Walks(new IfBlockStatementNode(Id(), Location, c, new StatementBlock([t]), [elseIfBlock], elseBlock), c, elseIfBlock, c2, e2, elseBlock, e, t);

        Walks(new InlineIfStatementNode(Id(), Location, c, new StatementBlock([t]), new StatementBlock([e])), c, t, e);

        var (subject, value, first, other) = (Name("subject"), Name("value"), Name("first"), Name("other"));
        var clause = new CaseValueRangeClauseNode(Id(), Location, value);
        var caseBlock = new CaseExpressionStatementNode(Id(), Location, [clause], new StatementBlock([first]));
        var caseElse = new CaseElseClauseStatementNode(Id(), Location, new StatementBlock([other]));
        Walks(new SelectCaseStatementNode(Id(), Location, subject, [caseBlock], caseElse), subject, caseBlock, clause, value, first, caseElse, other);

        var (i, from, to, step, body, next) = (Name("i"), Name("from"), Name("to"), Name("step"), Name("body"), Name("i"));
        Walks(new ForStatementNode(Id(), Location, i, from, to, step, new StatementBlock([body])) { NextExpression = next }, i, from, to, step, body, next);

        var (low, high) = (Name("low"), Name("high"));
        var declared = new ArrayBoundsNode(Id(), Location, [new ArrayDimensionBound("low", "high", low, high)]);
        Walks(new VariableDeclarationNode(Id(), Location, "a", [declared]), declared, low, high);

        var (target, lower, upper) = (Name("a"), Name("lower"), Name("upper"));
        var dimension = new RedimDimensionNode(Id(), Location, lower, upper);
        var bounds = new RedimBoundsNode(Id(), Location, [dimension]);
        Walks(new RedimDeclarationNode(Id(), Location, target, [bounds]), target, bounds, dimension, lower, upper);
    }

    // 10 procedures of 10 loops, each with a condition and one statement: 310 nodes. An object for each node would be at least 7,440 bytes.
    [TestMethod]
    [DataRow("Descendants", 310)]
    [DataRow("WrittenDescendants", 310)]
    [DataRow("WrittenNodesWithParent", 311)]
    public void AWalk_AllocatesNothingForEachNode(string walk, int nodes)
    {
        SyntaxNode Loop() => new WhileWendStatementNode(Id(), Location, new SimpleNameExpressionNode(Id(), Location, "condition"),
            new StatementBlock([new SimpleNameExpressionNode(Id(), Location, "statement")]));
        var module = new ModuleNode(Id(), Location,
            [.. Enumerable.Range(0, 10).Select(_ => new MemberDeclarationNode(Id(), Location, [.. Enumerable.Range(0, 10).Select(_ => Loop())], "P", MemberKind.Procedure))]);

        Assert.AreEqual(nodes, Count(module, walk));
        var before = GC.GetAllocatedBytesForCurrentThread();
        var count = Count(module, walk);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(nodes, count);
        Assert.IsLessThan(4096L, allocated);
    }

    private static int Count(SyntaxNode root, string walk)
    {
        var count = 0;
        switch (walk)
        {
            case "Descendants":
                foreach (var _ in root.Descendants())
                {
                    count++;
                }

                break;

            case "WrittenDescendants":
                foreach (var _ in root.WrittenDescendants())
                {
                    count++;
                }

                break;

            case "WrittenNodesWithParent":
                foreach (var _ in root.WrittenNodesWithParent())
                {
                    count++;
                }

                break;
        }

        return count;
    }

    // a walk keeps nothing between two enumerations: one stopped early, then others of the same enumerable, start at the first node.
    [TestMethod]
    public void AWalkStoppedEarly_AndStartedAgain_GivesTheSameNodes()
    {
        var condition = new SimpleNameExpressionNode(Id(), Location, "condition");
        var statement = new SimpleNameExpressionNode(Id(), Location, "statement");
        var loop = new WhileWendStatementNode(Id(), Location, condition, new StatementBlock([statement]));
        var walk = new ModuleNode(Id(), Location, [loop]).Descendants();

        Assert.AreSame(loop, walk.First());
        CollectionAssert.AreEqual(new SyntaxNode[] { loop, condition, statement }, walk.ToList());
        CollectionAssert.AreEqual(new SyntaxNode[] { loop, condition, statement }, walk.ToList());
    }
}
