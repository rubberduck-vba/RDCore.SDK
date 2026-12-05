using RDCore.SDK.Model.AST.Statements;

namespace RDCore.SDK.Model.AST.Abstract;

/// <summary>
/// Walks the syntax tree the way it is written, statements in the blocks of structured statements included.
/// </summary>
/// <remarks>
/// <para>
/// The <see cref="SyntaxNode.Children"/> of a node are the nodes it is made of, but not the statements of the blocks it guards: the body of an <c>If</c>, a loop, a
/// <c>With</c> or a <c>Case</c> is a <see cref="StatementBlock"/> that the statement holds on its own, and so are the <c>ElseIf</c> and <c>Else</c> branches of an
/// <c>If</c> and the <c>Case</c> branches of a <c>Select Case</c>. Walking <see cref="SyntaxNode.Children"/> alone therefore never gets inside any of them: a
/// declaration, or a statement, written in one is not found. This is where the tree is walked for whoever needs to see all of it.
/// </para>
/// <para>
/// The bounds of a declared array (<c>Dim a(1 To n)</c>) are held the same way: an <see cref="Declarations.ArrayBoundsNode"/> has no children, and keeps the
/// expression of each bound in its <see cref="Declarations.ArrayBoundsNode.Bounds"/>. They are walked as what the clause is made of.
/// </para>
/// <para>
/// So is the variable a <c>Next</c> names (<c>Next i</c>): a <c>For</c> or <c>For Each</c> loop keeps it in its <see cref="ForStatementNode.NextExpression"/>
/// or <see cref="ForEachStatementNode.NextExpression"/>, and it is walked after the statements of the loop's body, where it is written. It is a reference to
/// the loop's control variable, which a rename rewrites and a search for references finds.
/// </para>
/// <para>
/// So is the array a <c>ReDim</c> resizes (<c>ReDim a(1 To n)</c>): a <see cref="Declarations.RedimDeclarationNode"/> keeps it in its
/// <see cref="Declarations.RedimDeclarationNode.Target"/>, and it is walked before the bounds, where it is written. It is a reference to the array, or the
/// declaration of a local array it declares.
/// </para>
/// </remarks>
public static class SyntaxNodeWalk
{
    /// <summary>
    /// The nodes <paramref name="node"/> is directly made of: its <see cref="SyntaxNode.Children"/>, the branches of a structured statement, the statements of
    /// its own blocks, the variable the <c>Next</c> of a loop names, the array a <c>ReDim</c> resizes, and the expressions of the bounds of a declared array.
    /// </summary>
    /// <param name="node">A node of the tree.</param>
    /// <returns>The nodes, in the order they are written.</returns>
    public static IEnumerable<SyntaxNode> ChildNodes(this SyntaxNode node)
    {
        // the array a ReDim resizes is written before its bounds.
        if (node is Declarations.RedimDeclarationNode redim)
        {
            yield return redim.Target;
        }

        foreach (var child in node.Children)
        {
            yield return child;
        }

        foreach (var held in HeldNodes(node))
        {
            yield return held;
        }

        foreach (var block in BlocksOf(node))
        {
            foreach (var statement in block.Children)
            {
                yield return statement;
            }
        }

        // the variable a Next names is written after the loop's body.
        if (NextOf(node) is { } next)
        {
            yield return next;
        }
    }

    // the variable named by the Next that ends a loop: Next i.
    private static ExpressionNode? NextOf(SyntaxNode node) => node switch
    {
        ForStatementNode loop => loop.NextExpression,
        ForEachStatementNode loop => loop.NextExpression,
        _ => null,
    };

    /// <summary>
    /// Every node under <paramref name="node"/>, depth first and in the order they are written, however deep in the blocks of structured statements; not the node itself.
    /// </summary>
    /// <param name="node">A node of the tree.</param>
    /// <remarks>
    /// The walk keeps its own stack of the nodes it is in: however deep the tree is, it uses no more of the caller's thread's stack than for a shallow one.
    /// </remarks>
    public static IEnumerable<SyntaxNode> Descendants(this SyntaxNode node) => Walk(node, ChildNodes).Select(each => each.Node);

    /// <summary>
    /// The nodes written in the source that <paramref name="node"/> is directly made of: its <see cref="ChildNodes"/>, and, for a procedure whose header is
    /// written once in each branch of a <c>#If</c> block, each of its other headers (<see cref="Declarations.MemberDeclarationNode.HeaderAlternatives"/>),
    /// in the order they are written.
    /// </summary>
    /// <param name="node">A node of the tree.</param>
    /// <remarks>
    /// A header written in each branch of a conditional compilation block (MS-VBAL §3.4) is a
    /// <see cref="Declarations.MemberDeclarationNode.HeaderAlternatives">header alternative</see>.
    /// <see cref="ChildNodes"/> leaves the other headers out: each one declares the same procedure, which a walk for what is declared would find more than once.
    /// A walk for what is written where needs them (a name to rename, a reference to find, a hint to show): a name written in the header of a branch that is
    /// not compiled is still written there. Each header is walked with what it declares, its parameters and its <c>As</c> clause.
    /// </remarks>
    /// <returns>The nodes, in the order they are written.</returns>
    public static IEnumerable<SyntaxNode> WrittenChildNodes(this SyntaxNode node)
    {
        if (node is not Declarations.MemberDeclarationNode { HeaderAlternatives.IsDefaultOrEmpty: false } procedure)
        {
            foreach (var child in node.ChildNodes())
            {
                yield return child;
            }

            yield break;
        }

        // each header, and what the procedure holds, by where it starts: a branch's statements are written between its header and the next, which the
        // procedure's children keep after its own header's. The sort is stable.
        foreach (var written in procedure.HeaderAlternatives.Concat(procedure.ChildNodes()).OrderBy(written => written.SourceLocation.Range.Start))
        {
            yield return written;
        }
    }

    /// <summary>
    /// Every node written in the source under <paramref name="node"/>, as <see cref="Descendants"/> walks it, with the other headers of a procedure whose header
    /// is written once in each branch of a <c>#If</c> block (<see cref="WrittenChildNodes"/>); not the node itself.
    /// </summary>
    /// <param name="node">A node of the tree.</param>
    public static IEnumerable<SyntaxNode> WrittenDescendants(this SyntaxNode node) => Walk(node, WrittenChildNodes).Select(each => each.Node);

    /// <summary>
    /// Every node written in the source from <paramref name="root"/> down, each with the node it is written in: <paramref name="root"/> first, with no
    /// parent, then its <see cref="WrittenDescendants"/> in the same order, depth first and as they are written.
    /// </summary>
    /// <param name="root">The node to start from.</param>
    /// <remarks>
    /// <para>
    /// The parent of a node is the node whose <see cref="WrittenChildNodes"/> it is one of: the statement of a block is the child of the structured
    /// statement that guards the block (<see cref="StatementBlock"/> is not a node), and a header alternative of a procedure written in each branch of a
    /// <c>#If</c> block (MS-VBAL §3.4) is the child of that procedure, so the walk reaches the names written in a branch that is not compiled.
    /// </para>
    /// </remarks>
    /// <returns>Each node with its parent, which is <see langword="null"/> for <paramref name="root"/> alone.</returns>
    public static IEnumerable<(SyntaxNode Node, SyntaxNode? Parent)> WrittenNodesWithParent(this SyntaxNode root)
        => Walk(root, WrittenChildNodes).Prepend((root, null));

    /// <summary>
    /// The node each node under <paramref name="root"/> is written in, as <see cref="WrittenNodesWithParent"/> pairs them: a lookup of the parent of a node of
    /// the tree.
    /// </summary>
    /// <param name="root">The node to start from.</param>
    /// <remarks>
    /// The nodes are compared by reference: two nodes that are equal records at two places in the tree are two entries. <paramref name="root"/> has no entry, nor has a
    /// node that is not under it.
    /// </remarks>
    /// <returns>The parent of each node written under <paramref name="root"/>, by reference.</returns>
    public static IReadOnlyDictionary<SyntaxNode, SyntaxNode> WrittenParents(this SyntaxNode root)
    {
        var parents = new Dictionary<SyntaxNode, SyntaxNode>(ReferenceEqualityComparer.Instance);
        foreach (var (node, parent) in Walk(root, WrittenChildNodes))
        {
            parents[node] = parent!;
        }

        return parents;
    }

    // depth first, with a stack of its own: however deep the tree is, the walk uses no more of the caller's thread's stack than for a shallow one.
    // Each node under the first comes with the node it is a child of.
    private static IEnumerable<(SyntaxNode Node, SyntaxNode? Parent)> Walk(SyntaxNode node, Func<SyntaxNode, IEnumerable<SyntaxNode>> childrenOf)
    {
        var pending = new Stack<(SyntaxNode Parent, IEnumerator<SyntaxNode> Siblings)>();
        pending.Push((node, childrenOf(node).GetEnumerator()));
        try
        {
            while (pending.TryPeek(out var level))
            {
                if (!level.Siblings.MoveNext())
                {
                    pending.Pop().Siblings.Dispose();
                    continue;
                }

                var child = level.Siblings.Current;
                yield return (child, level.Parent);
                pending.Push((child, childrenOf(child).GetEnumerator()));
            }
        }
        finally
        {
            while (pending.TryPop(out var unfinished))
            {
                unfinished.Siblings.Dispose();
            }
        }
    }

    /// <summary>
    /// The lists of sibling nodes that <paramref name="node"/> holds: its <see cref="SyntaxNode.Children"/>, and the statements of each block it holds, each a list of
    /// its own.
    /// </summary>
    /// <param name="node">A node of the tree.</param>
    /// <remarks>
    /// Whether one node follows another is a question about siblings: the statements of two blocks are not each other's, however they are written.
    /// </remarks>
    public static IEnumerable<IReadOnlyList<SyntaxNode>> SiblingLists(this SyntaxNode node)
    {
        yield return node.Children;
        foreach (var block in BlocksOf(node))
        {
            yield return block.Children;
        }
    }

    // the branches that a structured statement holds as nodes of their own, which are not among its children.
    private static IEnumerable<SyntaxNode> HeldNodes(SyntaxNode node)
    {
        switch (node)
        {
            case IfBlockStatementNode ifBlock:
                foreach (var elseIf in ifBlock.ElseIfBlocks)
                {
                    yield return elseIf;
                }

                if (ifBlock.ElseBlock is { } elseBlock)
                {
                    yield return elseBlock;
                }

                break;

            case SelectCaseStatementNode select:
                foreach (var caseBlock in select.CaseExpressionBlocks)
                {
                    yield return caseBlock;
                }

                if (select.CaseElseBlock is { } caseElse)
                {
                    yield return caseElse;
                }

                break;

            case Declarations.ArrayBoundsNode arrayBounds when !arrayBounds.Bounds.IsDefault:
                foreach (var bound in arrayBounds.Bounds)
                {
                    if (bound.LowerExpression is { } lower)
                    {
                        yield return lower;
                    }

                    if (bound.UpperExpression is { } upper)
                    {
                        yield return upper;
                    }
                }

                break;
        }
    }

    // the blocks of statements that a statement guards.
    private static IEnumerable<StatementBlock> BlocksOf(SyntaxNode node)
    {
        switch (node)
        {
            case IfBlockStatementNode statement:
                yield return statement.Body;
                break;
            case ElseIfBlockStatementNode statement:
                yield return statement.Body;
                break;
            case ElseBlockStatementNode statement:
                yield return statement.Body;
                break;
            case InlineIfStatementNode statement:
                yield return statement.ThenBody;
                if (statement.ElseBody is { } elseBody)
                {
                    yield return elseBody;
                }

                break;
            case CaseExpressionStatementNode statement:
                yield return statement.Block;
                break;
            case CaseElseClauseStatementNode statement:
                yield return statement.Body;
                break;
            case WhileWendStatementNode statement:
                yield return statement.Body;
                break;
            case DoLoopStatementNode statement:
                yield return statement.Body;
                break;
            case DoWhileLoopStatementNode statement:
                yield return statement.Body;
                break;
            case DoUntilLoopStatementNode statement:
                yield return statement.Body;
                break;
            case DoLoopWhileStatementNode statement:
                yield return statement.Body;
                break;
            case DoLoopUntilStatementNode statement:
                yield return statement.Body;
                break;
            case ForStatementNode statement:
                yield return statement.Body;
                break;
            case ForEachStatementNode statement:
                yield return statement.Body;
                break;
            case WithStatementNode statement:
                yield return statement.Body;
                break;
        }
    }
}
