using RDCore.SDK.Model;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Semantics;
using RDCore.SDK.Semantics.Facts;

namespace RDCore.Tests.Semantics;

/// <summary>
/// A fact told twice is kept once, and of two facts that differ by the name <c>LongPtr</c> alone (MS-VBAL §2.2), the one kept says <c>LongPtr</c>, whichever
/// was told first.
/// </summary>
[TestClass]
[TestCategory("MS-VBAL §2.2 Entities and Declared Types")]
public sealed class AnalysisFactCollectorTests
{
    private static readonly SourceLocation Location = new(new Uri("file://rdcore-test/Module1.bas"), SourceRange.Empty);
    private static readonly SyntaxNodeId Node = new("/Module1.bas", [2, 0]);
    private static readonly SyntaxNodeId Other = new("/Module1.bas", [3, 0]);

    // the two types of the fact told first, and those of the equal fact told later. Between them they name the first type LongPtr, or both.
    public static IEnumerable<object[]> Told()
    {
        foreach (var (alias, type) in new (VBType, VBType)[]
        {
            (VBLongLongType.LongPtr, VBLongLongType.TypeInfo),
            (VBLongType.LongPtr, VBLongType.TypeInfo),
            (new VBResizableArrayType(VBLongLongType.LongPtr), new VBResizableArrayType(VBLongLongType.TypeInfo)),
        })
        {
            yield return [alias, type, type, type, false];
            yield return [type, type, alias, type, false];
            yield return [alias, type, type, alias, true];
            yield return [type, alias, alias, type, true];
        }
    }

    private static (bool?, bool?) LongPtrs(VBType? first, VBType? second) => (DeclaredTypeKinds.IsLongPtr(first), DeclaredTypeKinds.IsLongPtr(second));

    [TestMethod]
    [DynamicData(nameof(Told))]
    public void AConversionToldUnderBothNames_IsOneFact_ThatSaysLongPtr(VBType source, VBType destination, VBType laterSource, VBType laterTarget, bool both)
    {
        static ConversionFact Conversion(SyntaxNodeId node, VBType source, VBType destination)
            => new(node, Location, ConversionSite.OperatorOperand, default, source, destination, default, false, null);

        var collector = new AnalysisFactCollector();
        collector.OnConversion(Conversion(Node, source, destination));
        collector.OnConversion(Conversion(Other, VBStringType.TypeInfo, VBStringType.TypeInfo));
        collector.OnConversion(Conversion(Node, laterSource, laterTarget));

        var facts = collector.Take(isFullyAnalyzed: true).Conversions;

        CollectionAssert.AreEqual(new[] { Node, Other }, facts.Select(fact => fact.Node).ToArray());
        Assert.AreEqual(((bool?)true, (bool?)both), LongPtrs(facts[0].Source, facts[0].Destination));
    }

    [TestMethod]
    [DynamicData(nameof(Told))]
    public void AStatementToldUnderBothNames_IsOneFact_ThatSaysLongPtr(VBType compared, VBType specified, VBType laterCompared, VBType laterSpecified, bool both)
    {
        static CaseClauseStatementFact Clause(SyntaxNodeId node, VBType compared, VBType specified)
            => new(node, Location, Tokens.Case, default, false) { ComparedIn = compared, SpecifiedEffectiveType = specified };

        var collector = new AnalysisFactCollector();
        collector.OnStatement(Clause(Node, compared, specified));
        collector.OnStatement(Clause(Other, VBStringType.TypeInfo, VBStringType.TypeInfo));
        collector.OnStatement(Clause(Node, laterCompared, laterSpecified));

        var facts = collector.Take(isFullyAnalyzed: true).Statements;

        CollectionAssert.AreEqual(new[] { Node, Other }, facts.Select(fact => fact.Node).ToArray());
        var kept = (CaseClauseStatementFact)facts[0];
        Assert.AreEqual(((bool?)true, (bool?)both), LongPtrs(kept.ComparedIn, kept.SpecifiedEffectiveType));
    }

    // an operation has one type.
    public static IEnumerable<object[]> ToldOfOneType() => Told().Where(told => !(bool)told[4]).Select(told => new[] { told[0], told[2] });

    [TestMethod]
    [DynamicData(nameof(ToldOfOneType))]
    public void AnOperationToldUnderBothNames_IsOneFact_ThatSaysLongPtr(VBType type, VBType laterType)
    {
        static MemberAccessFact Access(SyntaxNodeId node, VBType type) => new(node, Location, Tokens.MemberAccess, type, false, null, "Handle", default);

        var collector = new AnalysisFactCollector();
        collector.OnOperation(Access(Node, type));
        collector.OnOperation(Access(Other, VBStringType.TypeInfo));
        collector.OnOperation(Access(Node, laterType));

        var facts = collector.Take(isFullyAnalyzed: true).Operations;

        CollectionAssert.AreEqual(new[] { Node, Other }, facts.Select(fact => fact.Node).ToArray());
        Assert.IsTrue(DeclaredTypeKinds.IsLongPtr(facts[0].EffectiveType));
    }

    [TestMethod]
    public void AFactToldAgainAfterItWasTaken_IsAFactOfTheNextProcedure()
    {
        var fact = new MemberAccessFact(Node, Location, Tokens.MemberAccess, VBLongLongType.LongPtr, false, null, "Handle", default);
        var collector = new AnalysisFactCollector();
        collector.OnOperation(fact);
        _ = collector.Take(isFullyAnalyzed: true);

        collector.OnOperation(fact);

        CollectionAssert.AreEqual(new OperatorFact[] { fact }, collector.Take(isFullyAnalyzed: true).Operations.ToArray());
    }
}
