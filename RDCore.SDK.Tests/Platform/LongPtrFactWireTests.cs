using RDCore.SDK.Model;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Semantics;
using RDCore.SDK.Semantics.Facts;
using RDCore.SDK.Semantics.Flow;

namespace RDCore.Tests.Platform;

/// <summary>
/// Whether a type a fact reports is <c>LongPtr</c> (MS-VBAL §2.2) travels with the fact, from the environment host to an analyzer, and whether the
/// environment the module is analyzed for is a 64-bit one travels with the module's model.
/// </summary>
[TestClass]
[TestCategory("MS-VBAL §2.2 Entities and Declared Types")]
public sealed class LongPtrFactWireTests
{
    private static readonly Uri Module = new UriBuilder("file://rdcore-test") { Fragment = "Module1" }.Uri;
    private static readonly SyntaxNodeId Node = new("/Module1.bas", [2, 0]);
    private static readonly SourceLocation Location = new(Module, SourceRange.Empty);

    private static T RoundTrip<T>(T dto) => PlatformJson.Deserialize<T>(PlatformJson.Serialize(dto));

    // two types that differ by the alias alone, or two that nothing is known of: each member of a pair is stated from its own type.
    public static IEnumerable<object?[]> Pairs() =>
    [
        [VBLongLongType.LongPtr, VBLongLongType.TypeInfo, true, false],
        [VBLongLongType.TypeInfo, VBLongLongType.LongPtr, false, true],
        [VBLongType.LongPtr, VBLongType.TypeInfo, true, false],
        [VBLongType.TypeInfo, VBLongType.LongPtr, false, true],
        [VBUnknownType.TypeInfo, VBUnknownType.TypeInfo, null, null],
    ];

    [TestMethod]
    [DynamicData(nameof(Pairs))]
    public void AnExpressionsFact_SaysWhichOfItsTypesIsLongPtr(VBType declared, VBType letValue, bool? isLongPtr, bool? letValueIsLongPtr)
    {
        var fact = new ExpressionFact(Node, Location, declared, ExpressionClassification.Property, null, default) { LetValueType = letValue };

        var read = RoundTrip(ExpressionFactDto.From(fact));

        Assert.AreEqual((isLongPtr, letValueIsLongPtr), (read.IsLongPtr, read.LetValueIsLongPtr));
    }

    [TestMethod]
    [DynamicData(nameof(Pairs))]
    public void AConversionsFact_SaysWhichOfItsTypesIsLongPtr(VBType source, VBType destination, bool? sourceIsLongPtr, bool? destinationIsLongPtr)
    {
        var fact = new ConversionFact(Node, Location, ConversionSite.OperatorOperand, default, source, destination, default, false, null);

        var read = RoundTrip(ConversionFactDto.From(fact));

        Assert.AreEqual((sourceIsLongPtr, destinationIsLongPtr), (read.SourceIsLongPtr, read.DestinationIsLongPtr));
    }

    [TestMethod]
    [DynamicData(nameof(Pairs))]
    public void AStatementsFact_SaysWhichOfItsTypesIsLongPtr(VBType comparedIn, VBType specified, bool? comparedInIsLongPtr, bool? specifiedIsLongPtr)
    {
        var fact = new CaseClauseStatementFact(Node, Location, Tokens.Case, default, false) { ComparedIn = comparedIn, SpecifiedEffectiveType = specified };

        var read = RoundTrip(StatementFactDto.From(fact));

        Assert.AreEqual((comparedInIsLongPtr, specifiedIsLongPtr), (read.ComparedInIsLongPtr, read.SpecifiedEffectiveTypeIsLongPtr));
    }

    [TestMethod]
    [DynamicData(nameof(Pairs))]
    public void AMemberAccessFact_SaysWhetherTheMembersTypeIsLongPtr(VBType member, VBType other, bool? isLongPtr, bool? otherIsLongPtr)
    {
        foreach (var (type, expected) in new[] { (member, isLongPtr), (other, otherIsLongPtr) })
        {
            var fact = new MemberAccessFact(Node, Location, Tokens.MemberAccess, type, false, null, "Handle", default);

            Assert.AreEqual(expected, RoundTrip(OperatorFactDto.From(fact)).EffectiveTypeIsLongPtr, type.Name);
        }
    }

    [TestMethod]
    [DataRow("LongPtr", true)]
    [DataRow("LongLong", false)]
    [DataRow(null, null)]
    public void ADeclarationsFact_TravelsWithItsTypesName_AndWhetherItIsLongPtr(string? declaredType, bool? isLongPtr)
    {
        var declaration = new DeclarationFact(new SemanticId(new UriBuilder("file://rdcore-test") { Fragment = "Module1.p" }.Uri), "p",
            DeclarationKind.Variable, AccessModifier.Private, false, Location, null) { DeclaredType = declaredType, IsLongPtr = isLongPtr };
        var model = new ModuleSemanticModel(Module, [], []) { Declarations = [declaration] };

        var read = RoundTrip(ModuleSemanticsDto.From(model)).Declarations.Single();

        Assert.AreEqual((declaredType, isLongPtr), (read.DeclaredType, read.IsLongPtr));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TheBitnessOfAModulesEnvironment_IsReadBackAsItWasWritten(bool is64Bit)
        => Assert.AreEqual(is64Bit, RoundTrip(ModuleSemanticsDto.From(new ModuleSemanticModel(Module, [], []) { Is64Bit = is64Bit })).Is64Bit);

    // a host that does not say: nothing is written, and nothing is read as 32-bit.
    [TestMethod]
    public void TheBitnessAHostDoesNotSay_IsNotWritten_AndReadsAsNotKnown()
    {
        var json = PlatformJson.Serialize(ModuleSemanticsDto.From(new ModuleSemanticModel(Module, [], [])));

        Assert.DoesNotContain("is64Bit", json, StringComparison.OrdinalIgnoreCase);
        Assert.IsNull(PlatformJson.Deserialize<ModuleSemanticsDto>(json).Is64Bit);
    }

    [TestMethod]
    public void TheSubtypesOfAVariant_TravelWithWhetherOneOfThemIsLongPtr()
    {
        var subtypes = RoundTrip(VariantSubtypes.OfTypes([VBLongType.LongPtr]));

        Assert.AreEqual(((bool?)true, (string?)"LongPtr"), (subtypes.HasLongPtr, subtypes.OnlySubtype));
    }

    // what they resolve to depends on the environment: a LongPtr is as wide as a Long in a 32-bit one.
    [TestMethod]
    public void TheSubtypesOfAVariant_ResolveAsTheyDidWhereTheyWereWritten()
    {
        var (narrow, wide) = (VariantSubtypes.OfTypes([VBIntegerType.TypeInfo, VBLongType.LongPtr]),
            VariantSubtypes.OfTypes([VBIntegerType.TypeInfo, VBLongLongType.LongPtr]));

        Assert.AreEqual((narrow, wide), (RoundTrip(narrow), RoundTrip(wide)));
        Assert.AreEqual(("LongPtr", (string?)null), (RoundTrip(narrow).Resolve(), RoundTrip(wide).Resolve()));
    }

    // a host that sends the names alone.
    [TestMethod]
    public void TheSubtypesOfAVariant_AreReadFromTheirNamesAlone()
    {
        var json = PlatformJson.Serialize(new VariantSubtypes(["LongPtr"], IsComplete: true));

        Assert.DoesNotContain("is64Bit", json, StringComparison.OrdinalIgnoreCase);
        var read = PlatformJson.Deserialize<VariantSubtypes>(json);
        Assert.AreEqual(("LongPtr", "LongPtr", null, null), (read.OnlySubtype, read.Resolve(), read.HasLongPtr, read.Is64Bit));
    }
}
