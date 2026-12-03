using RDCore.SDK.Model.AST;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.AST.Statements;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Platform.Protocol;

namespace RDCore.Tests.Platform;

/// <summary>
/// The name an index expression is called by travels with the module's parse with the number of arguments it is called with
/// (<see cref="SimpleNameExpressionNode.IndexArgumentCount"/>), and is the node the index expression holds.
/// </summary>
[TestClass]
public sealed class IndexArgumentCountWireTests
{
    private static readonly Uri Module = new("file:///c:/ws/Module1.bas");

    private static SyntaxNodeId Id(params int[] path) => new(Module.AbsolutePath, [.. path]);

    private static SourceLocation At(int start, int end) => new(Module, new SourceRange(1, start, 1, end));

    // `Debug.Print Left(s, 2)`: the name Left, called with 2 arguments.
    [TestMethod]
    public void TheNameAnIndexExpressionIsCalledBy_IsReadBackWithTheNumberOfItsArguments()
    {
        var callee = new SimpleNameExpressionNode(Id(0, 0, 0, 0, 0), At(16, 20), "Left") { IndexArgumentCount = 2 };
        var call = new IndexExpressionNode(Id(0, 0, 0, 0), At(16, 26), callee,
            [new SimpleNameExpressionNode(Id(0, 0, 0, 0, 1), At(21, 22), "s"), new SimpleNameExpressionNode(Id(0, 0, 0, 0, 2), At(24, 25), "n")]);
        var print = new DebugPrintStatementNode(Id(0, 0), At(4, 26), [new PrintOutputItemNode(Id(0, 0, 0), At(16, 26), call, null)]);
        var module = new ModuleNode(Id(0), new SourceLocation(Module, new SourceRange(0, 0, 2, 0)), [print]);

        var readPrint = (DebugPrintStatementNode)PlatformJson.Deserialize<ModuleParseResult>(PlatformJson.Serialize(ModuleParseResult.Success(module)))
            .SyntaxTree!.Children.Single();
        var read = (IndexExpressionNode)readPrint.Items.Single().Value!;

        Assert.AreEqual(2, ((SimpleNameExpressionNode)read.Callee).IndexArgumentCount);
        Assert.AreSame(read.Callee, read.Children[0], "the callee is the index expression's first node");
        Assert.IsNull(((SimpleNameExpressionNode)read.Arguments[0]).IndexArgumentCount, "an argument is called by no index expression");
    }
}
