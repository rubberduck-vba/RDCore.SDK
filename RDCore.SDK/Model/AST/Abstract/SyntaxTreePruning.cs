using System.Reflection;

namespace RDCore.SDK.Model.AST.Abstract;

/// <summary>
/// Replaces nodes of a syntax tree with others, and rebuilds the nodes that hold them.
/// </summary>
/// <remarks>
/// A rebuilt node is a copy, as a record is copied <c>with</c> new values, with what it holds through its properties replaced: a node, an
/// <see cref="System.Collections.Immutable.ImmutableArray{T}"/> or an array of nodes, a <see cref="Statements.StatementBlock"/>, the expressions of
/// <see cref="Declarations.ArrayBoundsNode.Bounds"/>. A property that only reads what the node holds reads the new one. Nodes are told apart by reference:
/// two equal nodes are not the same node.
/// </remarks>
public static class SyntaxTreePruning
{
    private static readonly MethodInfo Clone = typeof(object).GetMethod(nameof(MemberwiseClone), BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <summary>
    /// Whether a node holds another only where an expression of any kind may be held: an operand, an argument, a child. The name of a member access is
    /// held where only a name may be.
    /// </summary>
    /// <param name="holder">The node that holds <paramref name="node"/>.</param>
    /// <param name="node">The node held.</param>
    /// <returns>
    /// <see langword="true"/> when every property of <paramref name="holder"/> that holds <paramref name="node"/> may hold an
    /// <see cref="UnbuiltExpressionTriviaNode"/>.
    /// </returns>
    public static bool HoldsAnyExpressionWhere(SyntaxNode holder, SyntaxNode node)
        => SyntaxNodeSlots.Of(holder.GetType()).All(slot => !slot.HeldBy(holder).Any(held => ReferenceEquals(held, node))
            || slot.HeldType.IsAssignableFrom(typeof(UnbuiltExpressionTriviaNode)));

    /// <summary>
    /// A tree with nodes replaced, and each node that holds one rebuilt with the nodes it holds replaced or rebuilt.
    /// </summary>
    /// <param name="root">The tree.</param>
    /// <param name="replacements">The nodes to replace, and what replaces each.</param>
    /// <param name="holders">
    /// The nodes that hold a node to replace, however deep, each with its depth in the tree: <paramref name="root"/> is one, if anything is replaced.
    /// </param>
    /// <returns><paramref name="root"/> rebuilt, or <paramref name="root"/> itself when it holds nothing to replace.</returns>
    /// <exception cref="InvalidOperationException">A node holds a node to replace in a way it cannot be given another.</exception>
    public static SyntaxNode Replaced(SyntaxNode root, IReadOnlyDictionary<SyntaxNode, SyntaxNode> replacements, IReadOnlyDictionary<SyntaxNode, int> holders)
    {
        var rebuilt = new Dictionary<SyntaxNode, SyntaxNode>(replacements, ReferenceEqualityComparer.Instance);

        // what a node holds is rebuilt before it is: the deepest first.
        foreach (var holder in holders.OrderByDescending(holder => holder.Value).Select(holder => holder.Key))
        {
            if (!rebuilt.ContainsKey(holder))
            {
                rebuilt[holder] = Rebuilt(holder, rebuilt);
            }
        }

        return rebuilt.GetValueOrDefault(root, root);
    }

    private static SyntaxNode Rebuilt(SyntaxNode node, IReadOnlyDictionary<SyntaxNode, SyntaxNode> rebuilt)
    {
        var copy = (SyntaxNode)Clone.Invoke(node, null)!;
        foreach (var slot in SyntaxNodeSlots.Of(node.GetType()))
        {
            if (slot.Replace is not null && slot.Property.GetValue(node) is { } value)
            {
                slot.Property.SetValue(copy, slot.Replace(value, rebuilt));
            }
        }

        // a node that holds one in some other way still holds the one it was copied with.
        if (copy.ChildNodes().FirstOrDefault(child => rebuilt.ContainsKey(child)) is { } kept)
        {
            throw new InvalidOperationException($"{node.GetType().Name} holds a {kept.GetType().Name} that cannot be replaced.");
        }

        return copy;
    }
}
