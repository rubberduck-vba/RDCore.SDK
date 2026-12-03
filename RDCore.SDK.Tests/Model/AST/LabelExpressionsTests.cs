using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.AST.Statements;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Intrinsic;
using static RDCore.Tests.TestExpressions;

namespace RDCore.Tests.Model.AST;

// the number a label operand writes: an Integer, Long or LongLong literal (MS-VBAL §5.4.1.1's INTEGER), or the negation of one; nothing else is one.
[TestClass]
public sealed class LabelExpressionsTests
{
    private static readonly SourceLocation Location = new(TestUri.TestModuleUri(), SourceRange.Empty);

    private static SyntaxNodeId Id() => new(TestUri.TestModuleUri().AbsolutePath, []);

    private static ExpressionNode Negated(VBTypedValue value) => new VBUnaryOperatorExpressionNode("-", Id(), Location, [Literal(value)]);

    public static IEnumerable<object?[]> Operands()
    {
        yield return ["10", Literal(new VBIntegerValue(10)), 10L];
        yield return ["70000&", Literal(new VBLongValue(70000)), 70000L];
        yield return ["5000000000^", Literal(new VBLongLongValue(5_000_000_000)), 5_000_000_000L];
        yield return ["-1, one literal", Literal(new VBIntegerValue(-1)), -1L];
        yield return ["-1", Negated(new VBIntegerValue(1)), -1L];
        yield return ["-1&", Negated(new VBLongValue(1)), -1L];
        yield return ["-1^", Negated(new VBLongLongValue(1)), -1L];
        yield return ["Handler", new SimpleNameExpressionNode(Id(), Location, "Handler"), null];
        yield return ["0#", Literal(new VBDoubleValue(0)), null];
        yield return ["-1#", Negated(new VBDoubleValue(1)), null];
        yield return ["\"10\"", Literal(new VBStringValue("10")), null];
    }

    [TestMethod]
    [DynamicData(nameof(Operands))]
    public void LineNumberOf_IsTheIntegralLiteralsNumber_OrItsNegation_AndNothingElse(string written, ExpressionNode label, long? expected)
        => Assert.AreEqual(expected, LabelExpressions.LineNumberOf(label), written);
}
