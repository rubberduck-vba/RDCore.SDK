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

    private static SimpleNameExpressionNode Name(string name) => new(Id(), Location, name);

    [TestMethod]
    public void TheOperandOfAJumpToOneLabel_IsItsTarget()
    {
        var label = Name("Done");

        foreach (StatementNode jump in new StatementNode[]
        {
            new GoToStatementNode(Id(), Location, label),
            new GoSubStatementNode(Id(), Location, label),
            new OnErrorGoToStatementNode(Id(), Location, label),
            new ResumeStatementNode(Id(), Location, label),
        })
        {
            Assert.AreSame(label, jump.JumpTargets().Single(), jump.GetType().Name);
        }
    }

    [TestMethod]
    public void TheLabelsOfAnOnJump_AreItsTargets_InOrder_WithoutItsSelector()
    {
        var (selector, first, second) = (Name("index"), Name("One"), Name("Two"));

        foreach (StatementNode jump in new StatementNode[]
        {
            new OnGoToStatementNode(Id(), Location, selector, [first, second]),
            new OnGoSubStatementNode(Id(), Location, selector, [first, second]),
        })
        {
            var targets = jump.JumpTargets();
            Assert.HasCount(2, targets, jump.GetType().Name);
            Assert.AreSame(first, targets[0]);
            Assert.AreSame(second, targets[1]);
        }
    }

    [TestMethod]
    public void TheZeroAndMinusOneOfAnErrorJump_AreYieldedAsWritten_ThoughTheyNameNoLabel()
    {
        var zero = Literal(new VBIntegerValue(0));
        var minusOne = Negated(new VBIntegerValue(1));

        Assert.AreSame(zero, new OnErrorGoToStatementNode(Id(), Location, zero).JumpTargets().Single(), "On Error GoTo 0");
        Assert.AreSame(minusOne, new OnErrorGoToStatementNode(Id(), Location, minusOne).JumpTargets().Single(), "On Error GoTo -1");
        Assert.AreSame(zero, new ResumeStatementNode(Id(), Location, zero).JumpTargets().Single(), "Resume 0");
    }

    [TestMethod]
    public void ABareResume_JumpsToNoLabel()
        => Assert.IsEmpty(new ResumeStatementNode(Id(), Location, null).JumpTargets());

    [TestMethod]
    public void AStatementThatIsNotAJump_JumpsToNoLabel()
        => Assert.IsEmpty(new CallStatementNode(Id(), Location, Name("Done"), [], IsExplicitCall: false).JumpTargets());

    [TestMethod]
    public void LabelNameOf_IsANamesIdentifier_OrANonNegativeLineNumbersDigits_AndNothingElse()
    {
        Assert.AreEqual("Done", LabelExpressions.LabelNameOf(Name("Done")));
        Assert.AreEqual("10", LabelExpressions.LabelNameOf(Literal(new VBIntegerValue(10))));
        Assert.AreEqual("0", LabelExpressions.LabelNameOf(Literal(new VBLongValue(0))));
        Assert.IsNull(LabelExpressions.LabelNameOf(Negated(new VBIntegerValue(1))));
        Assert.IsNull(LabelExpressions.LabelNameOf(Literal(new VBStringValue("Done"))));
    }
}
