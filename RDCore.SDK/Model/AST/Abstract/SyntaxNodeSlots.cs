using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.AST.Statements;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;

namespace RDCore.SDK.Model.AST.Abstract;

// a property of a node type that holds nodes: the type of each node it holds, and how a copy of the node is given others (null for a property that only
// reads what the node holds: VBBinaryOperatorExpressionNode.Left reads Children[0]).
internal sealed record SyntaxNodeSlot(PropertyInfo Property, Type HeldType, Func<object, IReadOnlyDictionary<SyntaxNode, SyntaxNode>, object>? Replace)
{
    // the nodes the property holds, in order: a node, those of an ImmutableArray, an array or a StatementBlock, the expressions of array bounds.
    public IEnumerable<SyntaxNode> HeldBy(object node) => Property.GetValue(node) switch
    {
        SyntaxNode held => [held],
        StatementBlock block => block.Children,
        ImmutableArray<ArrayDimensionBound> bounds => SyntaxNodeSlots.ExpressionsOf(bounds),
        IEnumerable nodes => nodes.OfType<SyntaxNode>(),
        _ => [],
    };
}

// the properties of each node type that hold nodes, read once per type: what a node holds through its properties, and how a copy of it is given others.
internal static class SyntaxNodeSlots
{
    private const BindingFlags Private = BindingFlags.Static | BindingFlags.NonPublic;
    private static readonly MethodInfo ReplacedArrayOf = typeof(SyntaxNodeSlots).GetMethod(nameof(ReplacedArray), Private)!;
    private static readonly MethodInfo ReplacedImmutableArrayOf = typeof(SyntaxNodeSlots).GetMethod(nameof(ReplacedImmutableArray), Private)!;
    private static readonly ConcurrentDictionary<Type, SyntaxNodeSlot[]> Slots = new();

    public static SyntaxNodeSlot[] Of(Type type)
        => Slots.GetOrAdd(type, static type => [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.GetIndexParameters().Length == 0 && property.CanRead)
            .Select(SlotOf)
            .OfType<SyntaxNodeSlot>()]);

    // the expressions of the bounds of a declared array, each bound's lower one before its upper one.
    public static IEnumerable<SyntaxNode> ExpressionsOf(ImmutableArray<ArrayDimensionBound> bounds)
        => bounds.IsDefault ? [] : bounds.SelectMany(bound => new[] { bound.LowerExpression, bound.UpperExpression }).OfType<SyntaxNode>();

    private static SyntaxNodeSlot? SlotOf(PropertyInfo property)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        var writable = property.CanWrite;

        if (typeof(SyntaxNode).IsAssignableFrom(type))
        {
            return new(property, type, writable ? static (value, rebuilt) => rebuilt.GetValueOrDefault((SyntaxNode)value, (SyntaxNode)value) : null);
        }

        if (type == typeof(StatementBlock))
        {
            return new(property, typeof(StatementBlock), writable ? static (value, rebuilt) => ReplacedBlock((StatementBlock)value, rebuilt) : null);
        }

        // the bounds of a declared array hold their expressions in a struct of their own.
        if (type == typeof(ImmutableArray<ArrayDimensionBound>))
        {
            return new(property, typeof(ExpressionNode),
                writable ? static (value, rebuilt) => ReplacedBounds((ImmutableArray<ArrayDimensionBound>)value, rebuilt) : null);
        }

        if (type.IsArray && type.GetElementType() is { } element && typeof(SyntaxNode).IsAssignableFrom(element))
        {
            return new(property, element, writable ? Replacing(ReplacedArrayOf.MakeGenericMethod(element)) : null);
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ImmutableArray<>) && type.GetGenericArguments()[0] is var item
            && typeof(SyntaxNode).IsAssignableFrom(item))
        {
            return new(property, item, writable ? Replacing(ReplacedImmutableArrayOf.MakeGenericMethod(item)) : null);
        }

        return null;
    }

    private static Func<object, IReadOnlyDictionary<SyntaxNode, SyntaxNode>, object> Replacing(MethodInfo replaced)
        => (value, rebuilt) => replaced.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [value, rebuilt], null)!;

    private static StatementBlock ReplacedBlock(StatementBlock block, IReadOnlyDictionary<SyntaxNode, SyntaxNode> rebuilt)
        => block with { Children = ReplacedImmutableArray(block.Children, rebuilt) };

    private static ImmutableArray<ArrayDimensionBound> ReplacedBounds(ImmutableArray<ArrayDimensionBound> bounds,
        IReadOnlyDictionary<SyntaxNode, SyntaxNode> rebuilt)
    {
        ExpressionNode? Replaced(ExpressionNode? expression) => expression is null ? null : (ExpressionNode)rebuilt.GetValueOrDefault(expression, expression);

        return !ExpressionsOf(bounds).Any(rebuilt.ContainsKey)
            ? bounds
            : [.. bounds.Select(bound => bound with { LowerExpression = Replaced(bound.LowerExpression), UpperExpression = Replaced(bound.UpperExpression) })];
    }

    // a node replaced with one of a type its holder cannot hold is a cast that fails, not a node that is silently left out. An omitted argument is a null
    // element (GraphicsMethodStatementNode.Arguments), and stays one.
    private static ImmutableArray<T> ReplacedImmutableArray<T>(ImmutableArray<T> nodes, IReadOnlyDictionary<SyntaxNode, SyntaxNode> rebuilt)
        where T : SyntaxNode
        => nodes.IsDefault || !nodes.Any(node => node is not null && rebuilt.ContainsKey(node))
            ? nodes
            : [.. nodes.Select(node => ReplacedNode(node, rebuilt))];

    private static T[] ReplacedArray<T>(T[] nodes, IReadOnlyDictionary<SyntaxNode, SyntaxNode> rebuilt) where T : SyntaxNode
        => !nodes.Any(node => node is not null && rebuilt.ContainsKey(node)) ? nodes : [.. nodes.Select(node => ReplacedNode(node, rebuilt))];

    private static T ReplacedNode<T>(T node, IReadOnlyDictionary<SyntaxNode, SyntaxNode> rebuilt) where T : SyntaxNode
        => node is null ? node : (T)rebuilt.GetValueOrDefault(node, node);
}
