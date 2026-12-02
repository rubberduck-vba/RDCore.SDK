using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.AST.Statements;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Intrinsic;
using static RDCore.Tests.TestExpressions;

namespace RDCore.Tests.Model.AST;

// what an On Error GoTo does, read from what follows GoTo: a line number is an Integer, Long or LongLong literal, -1 is written with a minus.
[TestClass]
public sealed class OnErrorGoToStatementNodeTests
{
    private static readonly SourceLocation Location = new(TestUri.TestModuleUri(), SourceRange.Empty);

    private static SyntaxNodeId Id() => new(TestUri.TestModuleUri().AbsolutePath, []);

    private static ExpressionNode Negated(VBTypedValue value) => new VBUnaryOperatorExpressionNode("-", Id(), Location, [Literal(value)]);

    public static IEnumerable<object[]> Labels()
    {
        yield return ["0", Literal(new VBIntegerValue(0)), OnErrorGoToBehavior.Disable];
        yield return ["0&", Literal(new VBLongValue(0)), OnErrorGoToBehavior.Disable];
        yield return ["0^", Literal(new VBLongLongValue(0)), OnErrorGoToBehavior.Disable];
        yield return ["-1, one literal", Literal(new VBIntegerValue(-1)), OnErrorGoToBehavior.ClearError];
        yield return ["-1", Negated(new VBIntegerValue(1)), OnErrorGoToBehavior.ClearError];
        yield return ["-1&", Negated(new VBLongValue(1)), OnErrorGoToBehavior.ClearError];
        yield return ["-1^", Negated(new VBLongLongValue(1)), OnErrorGoToBehavior.ClearError];
        yield return ["100", Literal(new VBIntegerValue(100)), OnErrorGoToBehavior.GoToLabel];
        yield return ["Handler", new SimpleNameExpressionNode(Id(), Location, "Handler"), OnErrorGoToBehavior.GoToLabel];
        yield return ["0#", Literal(new VBDoubleValue(0)), OnErrorGoToBehavior.GoToLabel];
        yield return ["-1#", Negated(new VBDoubleValue(1)), OnErrorGoToBehavior.GoToLabel];
    }

    [TestMethod]
    [DynamicData(nameof(Labels))]
    public void Behavior_IsWhatTheNumberAfterGoToSays_OrALabel(string written, ExpressionNode label, OnErrorGoToBehavior expected)
        => Assert.AreEqual(expected, new OnErrorGoToStatementNode(Id(), Location, label).Behavior, written);
}
