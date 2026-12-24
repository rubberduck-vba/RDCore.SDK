using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Semantics.Flow;

namespace RDCore.Tests.Semantics;

/// <summary>
/// The subtypes a <c>Variant</c> may hold (<see cref="VariantSubtypes"/>): the same whatever order the code gives them in, and one subtype only when every
/// value is known to have it.
/// </summary>
[TestClass]
public sealed class VariantSubtypesTests
{
    [TestMethod]
    public void TheOrderTheCodeGivesTheSubtypesIn_DoesNotChangeThem()
    {
        // If c Then v = 1 Else v = "a", and the same with the branches swapped.
        var written = VariantSubtypes.Of(["Integer", "String"], isComplete: true, is64Bit: null);
        var swapped = VariantSubtypes.Of(["String", "Integer"], isComplete: true, is64Bit: null);

        Assert.AreEqual(written, swapped);
        Assert.AreEqual(written.GetHashCode(), swapped.GetHashCode());
    }

    [TestMethod]
    public void ASubtypeGivenTwice_IsOneSubtype()
        => CollectionAssert.AreEqual(new[] { "Integer" }, VariantSubtypes.Of(["Integer", "Integer"], isComplete: true, is64Bit: null).Subtypes.ToArray());

    [TestMethod]
    [DataRow("Integer", true, "Integer", DisplayName = "one known subtype")]
    [DataRow("Integer Integer", true, "Integer", DisplayName = "the same subtype from two writes")]
    [DataRow("Integer String", true, null, DisplayName = "two subtypes")]
    [DataRow("Integer Empty", true, null, DisplayName = "a write on one path, the initial value on the other")]
    [DataRow("Integer", false, null, DisplayName = "a value whose subtype is not known also reaches it")]
    public void OnlySubtype(string subtypes, bool isComplete, string? only)
        => Assert.AreEqual(only, VariantSubtypes.Of(subtypes.Split(' '), isComplete, is64Bit: null).OnlySubtype);

    public static IEnumerable<object?[]> DeclaredTypes() =>
    [
        [new VBType?[] { VBLongLongType.LongPtr }, true, true],
        [new VBType?[] { VBLongType.TypeInfo, new VBResizableArrayType(VBLongType.LongPtr) }, true, true],
        [new VBType?[] { VBLongLongType.TypeInfo, VBEmptyType.TypeInfo }, false, true],
        [new VBType?[] { VBLongType.LongPtr, null }, true, false],
        [new VBType?[] { VBLongType.TypeInfo, null }, null, false],
    ];

    // MS-VBAL §2.2: a value declared LongPtr is told from one of the type it is an alias of; an unknown value leaves "none is one" unsaid.
    [TestMethod]
    [DynamicData(nameof(DeclaredTypes))]
    public void SubtypesOfDeclaredTypes_SayWhetherOneIsLongPtr(VBType?[] types, bool? hasLongPtr, bool isComplete)
    {
        var subtypes = VariantSubtypes.OfTypes(types);

        Assert.AreEqual((hasLongPtr, isComplete), (subtypes.HasLongPtr, subtypes.IsComplete));
        CollectionAssert.AreEqual(VariantSubtypes.Of(types.OfType<VBType>().Select(type => type.Name), isComplete, is64Bit: null).Subtypes, subtypes.Subtypes);
    }

    // MS-VBAL §2.2: LongPtr is an alias of LongLong in a 64-bit environment, and of Long in a 32-bit one.
    public static IEnumerable<object[]> Aliases() =>
    [
        [VBLongLongType.LongPtr, VBLongLongType.TypeInfo, true],
        [VBLongLongType.TypeInfo, VBLongLongType.LongPtr, true],
        [VBLongType.LongPtr, VBLongType.TypeInfo, false],
        [VBLongType.TypeInfo, VBLongType.LongPtr, false],
    ];

    [TestMethod]
    [DynamicData(nameof(Aliases))]
    public void TheTwoNamesOfOneType_AreOneSubtype_NamedLongPtr(VBType first, VBType second, bool is64Bit)
    {
        var subtypes = VariantSubtypes.OfTypes([first, second]);

        CollectionAssert.AreEqual(new[] { "LongPtr" }, subtypes.Subtypes.ToArray());
        Assert.AreEqual(("LongPtr", "LongPtr", (bool?)true, (bool?)is64Bit), (subtypes.OnlySubtype, subtypes.Resolve(), subtypes.HasLongPtr, subtypes.Is64Bit));
        Assert.AreEqual(VariantSubtypes.Of([first.Name, second.Name], isComplete: true, is64Bit), subtypes);
    }

    [TestMethod]
    [DataRow("LongPtr Long", true, DisplayName = "a 64-bit environment, where LongPtr is not a Long")]
    [DataRow("LongLong LongPtr", false, DisplayName = "a 32-bit environment, where LongPtr is not a LongLong")]
    [DataRow("LongLong LongPtr", null, DisplayName = "an environment that is not known")]
    public void LongPtrAndATypeItIsNotKnownToBe_AreTwoSubtypes(string subtypes, bool? is64Bit)
        => Assert.HasCount(2, VariantSubtypes.Of(subtypes.Split(' '), isComplete: true, is64Bit).Subtypes);

    // LongPtr widens as the type it is an alias of does: a Long does, and a LongLong resolves to itself only alone.
    [TestMethod]
    [DataRow("Integer LongPtr", false, "LongPtr")]
    [DataRow("LongPtr Integer", false, "LongPtr")]
    [DataRow("LongPtr Double", false, "Double")]
    [DataRow("Integer LongPtr", true, null)]
    [DataRow("LongPtr Integer", true, null)]
    [DataRow("Integer LongPtr", null, null, DisplayName = "an environment that is not known is read as a 64-bit one")]
    public void Resolve_TakesLongPtrAsTheTypeOfTheEnvironment(string subtypes, bool? is64Bit, string? resolved)
        => Assert.AreEqual(resolved, VariantSubtypes.Of(subtypes.Split(' '), isComplete: true, is64Bit).Resolve());

    [TestMethod]
    public void ATypeOfTheProjectNamedLongPtr_IsNotAnotherNameOfLongLong()
    {
        var root = new Uri("file://rdcore-test");
        var named = new VBEnumType(new VBEnumMemberSymbol(root, root, "LongPtr", ScopeKind.Module, SymbolKindExt.Enum, VBUnknownType.TypeInfo,
            SourceRange.Empty, SourceRange.Empty, AccessModifier.Public));

        var subtypes = VariantSubtypes.OfTypes([named, VBLongLongType.TypeInfo]);

        Assert.HasCount(2, subtypes.Subtypes);
        Assert.AreEqual((false, null), (subtypes.HasLongPtr, subtypes.Is64Bit));
    }

    // two subtypes that resolve to different types are not the same, and a bitness that changes nothing does not tell two apart.
    [TestMethod]
    public void TheBitness_TellsSubtypesApart_WhereOneIsLongPtr()
    {
        Assert.AreNotEqual(VariantSubtypes.Of(["LongPtr"], isComplete: true, is64Bit: true), VariantSubtypes.Of(["LongPtr"], isComplete: true, is64Bit: false));
        Assert.AreEqual(VariantSubtypes.Of(["Long"], isComplete: true, is64Bit: true), VariantSubtypes.Of(["Long"], isComplete: true, is64Bit: false));
    }

    [TestMethod]
    public void SubtypesThatAreComplete_AreNotTheSameAsTheSameSubtypesThatAreNot()
        => Assert.AreNotEqual(VariantSubtypes.Of(["Long"], isComplete: true, is64Bit: null), VariantSubtypes.Of(["Long"], isComplete: false, is64Bit: null));

    [TestMethod]
    [DataRow("Integer", "Integer", DisplayName = "one subtype keeps its exact type")]
    [DataRow("Byte Integer", "Integer", DisplayName = "the widest number")]
    [DataRow("Integer Long", "Long")]
    [DataRow("Long Single", "Single")]
    [DataRow("Byte Integer Long Single Double", "Double")]
    [DataRow("Boolean", "Boolean")]
    [DataRow("Boolean Integer", null, DisplayName = "Boolean is never widened to a number")]
    [DataRow("Boolean Double", null)]
    [DataRow("String", "String")]
    [DataRow("Date", "Date")]
    [DataRow("Currency", "Currency")]
    [DataRow("Decimal", "Decimal")]
    [DataRow("LongLong", "LongLong")]
    [DataRow("String Integer", null, DisplayName = "any other mix")]
    [DataRow("Currency Long", null)]
    [DataRow("LongLong Long", null, DisplayName = "LongLong is all-or-nothing")]
    [DataRow("Scripting.Dictionary", "Scripting.Dictionary", DisplayName = "one class")]
    [DataRow("Collection Scripting.Dictionary", "Object", DisplayName = "several classes")]
    [DataRow("Collection Object", "Object")]
    [DataRow("Collection Long", null, DisplayName = "a class and a value")]
    [DataRow("Empty", null, DisplayName = "the initial value alone is not a type")]
    [DataRow("Integer Empty", null, DisplayName = "the initial value on one path")]
    [DataRow("Null", null)]
    public void Resolve_GivesTheTypeADeclarationStates(string subtypes, string? resolved)
        => Assert.AreEqual(resolved, VariantSubtypes.Of(subtypes.Split(' '), isComplete: true, is64Bit: null).Resolve());

    [TestMethod]
    public void Resolve_GivesNoType_WhenAValueOfNoKnownSubtypeAlsoReachesIt()
        => Assert.IsNull(VariantSubtypes.Of(["Integer"], isComplete: false, is64Bit: null).Resolve());

    [TestMethod]
    public void Resolve_GivesNoType_WhenThereAreNoSubtypes()
        => Assert.IsNull(VariantSubtypes.Of([], isComplete: true, is64Bit: null).Resolve());
}
