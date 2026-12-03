using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Completion;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Semantics.Refactoring;
using RDCore.SDK.Server.Configuration;

namespace RDCore.Tests.Semantics;

/// <summary>
/// A node is where its <see cref="SyntaxNode.SourceLocation"/> says: a node given another place is at that place for every reader of it. The parser folds the
/// sign of <c>-1</c> into the literal it negates, as one literal written from the sign on, and an argument's name is hinted where the argument starts.
/// </summary>
[TestClass]
public sealed class SourceInlayHintLocationTests
{
    private static readonly Uri Document = new("file:///c:/ws/Module1.bas");

    private static SourceLocation At(int start, int end) => new(Document, new SourceRange(0, start, 0, end));

    private static SyntaxNodeId Id(params int[] lineage) => new(Document.AbsoluteUri, [.. lineage]);

    [TestMethod]
    public void ANegatedLiteral_IsHintedAtItsSign()
    {
        // `x = Abs(-1)`: the 1 at columns 9-10, folded with its sign into one literal at 8-10.
        var literal = new LiteralExpressionNode(Id(0, 0, 1), At(9, 10), new VBLongValue(1)) with { SourceLocation = At(8, 10) };
        var call = new IndexExpressionNode(Id(0, 0), At(4, 11), new SimpleNameExpressionNode(Id(0, 0, 0), At(4, 7), "Abs"), [literal]);
        var module = new ModuleNode(Id(), At(0, 11), [call]);
        var signature = new SignatureDescription("Abs(Number)", [new SignatureParameter("Number", 4, 10)]);

        var hints = SourceInlayHints.In(module, new SourceRange(0, 0, 0, 11), new SdkInlayHintOptions(), _ => signature);

        Assert.AreEqual(new SourcePosition(0, 8), hints.Single(hint => hint.Label == "[Number:]").Position, "before the sign, not between it and the 1");
    }
}
