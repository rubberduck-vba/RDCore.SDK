using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;

namespace RDCore.Tests.Model.Types;

/// <summary>
/// The declared type <c>LongPtr</c> names: the <c>LongLong</c> type in a 64-bit environment and the <c>Long</c> type in a 32-bit one, under its own name
/// (MS-VBAL §2.2).
/// </summary>
[TestClass]
[TestCategory("MS-VBAL §2.2 Entities and Declared Types")]
public sealed class LongPtrAliasTests
{
    private static VBType AliasOf(bool is64Bit) => is64Bit ? VBLongLongType.LongPtr : VBLongType.LongPtr;

    private static VBType OrdinaryOf(bool is64Bit) => is64Bit ? VBLongLongType.TypeInfo : VBLongType.TypeInfo;

    // everything a comparison of two types goes through: Equals and == over the base type, the hash a set finds a type by, and a tuple of types.
    private static void AssertSameType(VBType left, VBType right)
    {
        Assert.IsTrue(left.Equals(right), "Equals");
        Assert.IsTrue(right.Equals(left), "Equals, the other way");
        Assert.IsTrue(left.Equals((object)right), "Equals of an object");
        Assert.IsTrue(left == right, "==");
        Assert.IsFalse(right != left, "!=");
        Assert.IsTrue(new HashSet<VBType> { left }.Contains(right), "a set");
        Assert.IsTrue(new HashSet<VBType> { right }.Contains(left), "a set, the other way");
        Assert.IsTrue(new HashSet<(VBType, VBType)> { (left, right) }.Contains((right, left)), "a tuple");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ALongPtr_IsEqualToTheTypeItStandsFor(bool is64Bit) => AssertSameType(AliasOf(is64Bit), OrdinaryOf(is64Bit));

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnArrayOfLongPtr_IsEqualToAnArrayOfTheTypeItStandsFor(bool is64Bit)
    {
        AssertSameType(new VBResizableArrayType(AliasOf(is64Bit)), new VBResizableArrayType(OrdinaryOf(is64Bit)));
        AssertSameType(new VBFixedSizeArrayType(AliasOf(is64Bit)), new VBFixedSizeArrayType(OrdinaryOf(is64Bit)));
    }

    // the two typed operators, which a comparison of variables declared as the class itself binds to.
    [TestMethod]
    public void TheTypedOperators_FindTheAliasEqual()
    {
        Assert.IsTrue(VBLongLongType.LongPtr == VBLongLongType.TypeInfo);
        Assert.IsTrue(VBLongType.LongPtr == VBLongType.TypeInfo);
        Assert.IsFalse(VBLongLongType.TypeInfo == null);
        Assert.IsFalse(VBLongType.TypeInfo == null);
    }

    [TestMethod]
    public void ALongPtr_IsNotEqualToTheTypeItStandsForInTheOtherBitness()
    {
        Assert.AreNotEqual(AliasOf(is64Bit: true), OrdinaryOf(is64Bit: false));
        Assert.AreNotEqual(OrdinaryOf(is64Bit: true), AliasOf(is64Bit: false));
        Assert.AreNotEqual(AliasOf(is64Bit: true), AliasOf(is64Bit: false));
        Assert.AreNotEqual(OrdinaryOf(is64Bit: true), OrdinaryOf(is64Bit: false));
    }

    [TestMethod]
    [DataRow(true, "LongLong")]
    [DataRow(false, "Long")]
    public void TheAliasAlone_IsNamedLongPtr(bool is64Bit, string ordinary)
    {
        Assert.AreEqual("LongPtr", AliasOf(is64Bit).Name);
        Assert.AreEqual(ordinary, OrdinaryOf(is64Bit).Name);
    }

    [TestMethod]
    public void IsLongPtr_ForEveryTypeTheAliasIs()
    {
        VBType[] types = [VBLongLongType.LongPtr, VBLongType.LongPtr, VBLongPtrType_x64.TypeInfo, VBLongPtrType_x86.TypeInfo];

        foreach (var type in types)
        {
            Assert.IsTrue(type.IsLongPtr, type.GetType().Name);
            Assert.IsTrue((type with { IsHidden = true }).IsLongPtr, $"a copy of {type.GetType().Name}");
            Assert.IsFalse((type with { Name = "LongLong" }).IsLongPtr, $"{type.GetType().Name}, given another name");
        }
    }

    [TestMethod]
    public void IsLongPtr_IsFalseForAnyOtherType_OneNamedLongPtrIncluded()
    {
        var root = new Uri("file:///c:/ws/");
        VBType[] types =
        [
            VBLongLongType.TypeInfo, VBLongType.TypeInfo, VBIntegerType.TypeInfo, VBVariantType.TypeInfo,
            new VBResizableArrayType(VBLongLongType.LongPtr),
            new VBFixedSizeArrayType(VBLongType.LongPtr),
            new VBClassType(new VBClassModuleSymbol(root, root, "LongPtr"), []),
            Record("LongPtr"),
        ];

        foreach (var type in types)
        {
            Assert.IsFalse(type.IsLongPtr, type.GetType().Name);
        }
    }

    // a declaration edited from As LongLong to As LongPtr: the type of the same symbol, made of other members, is not given the shape or the layout held.
    [TestMethod]
    public void AFieldEditedToLongPtr_IsLongPtrInTheRecordsShapeAndLayout()
    {
        var before = Record("T", VBLongLongType.TypeInfo);
        Assert.IsFalse(RecordShape.Of(before).Fields[0].Symbol.ResolvedType.IsLongPtr, "the premise: a shape is held for the symbol");
        Assert.IsFalse(VBUserDefinedTypeLayout.Of(before, pointerWidth: 8).Fields[0].Symbol.ResolvedType.IsLongPtr, "the premise: a layout is held");

        var after = before with { Members = [Field(VBLongLongType.LongPtr)] };

        Assert.AreEqual(before, after, "the premise: the two types are equal");
        Assert.IsTrue(RecordShape.Of(after).Fields[0].Symbol.ResolvedType.IsLongPtr);
        Assert.IsTrue(VBUserDefinedTypeLayout.Of(after, pointerWidth: 8).Fields[0].Symbol.ResolvedType.IsLongPtr);
    }

    // MS-VBAL §5.4.3.8: an array let or preserved from an equal type keeps the element type its own declaration names, either way.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnArrayWrittenFromAnother_KeepsItsOwnElementType(bool isLongPtr)
    {
        var (own, other) = isLongPtr ? (VBLongLongType.LongPtr, VBLongLongType.TypeInfo) : (VBLongLongType.TypeInfo, VBLongLongType.LongPtr);
        var array = new VBFixedSizeArrayValue([(0, 2)], own);

        Assert.IsTrue(array.TryLetFrom(new VBFixedSizeArrayValue([(0, 2)], other)), "let");
        Assert.IsTrue(array.TryPreserveFrom(new VBFixedSizeArrayValue([(0, 1)], other)), "preserved");

        Assert.AreEqual(isLongPtr, array.ItemType.IsLongPtr);
        Assert.AreEqual(isLongPtr, array.DataCopy().ItemType.IsLongPtr, "a copy");
    }

    private static readonly Uri RecordUri = new("file:///c:/ws/#Module1.T");

    private static VBUserDefinedTypeFieldSymbol Field(VBType type)
        => new(RecordUri, RecordUri, "Handle", type, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public);

    private static VBUserDefinedType Record(string name, params VBType[] fields)
        => new(
            new VBUserDefinedTypeMemberSymbol(RecordUri, RecordUri, name, ScopeKind.Module, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public),
            [.. fields.Select(Field)]);

    // a value does not hold the name it was declared with: TypeName of a LongPtr variable is LongLong in 64-bit VBA.
    [TestMethod]
    public void AValueOfALongPtr_IsOfTheTypeItStandsFor()
    {
        var wide = VBLongLongType.LongPtr.CreateValue(new ValueBindingHandle(new VBRuntimeValue<long>(1234L)));
        Assert.AreEqual(new VBLongLongValue(1234L), wide);
        Assert.AreSame(VBLongLongType.TypeInfo, wide.TypeInfo);
        Assert.AreEqual(new VBLongLongValue(0L), VBLongLongType.LongPtr.DefaultValue);

        var narrow = VBLongType.LongPtr.CreateValue(new ValueBindingHandle(new VBRuntimeValue<int>(1234)));
        Assert.AreEqual(new VBLongValue(1234), narrow);
        Assert.AreSame(VBLongType.TypeInfo, narrow.TypeInfo);
        Assert.AreEqual(new VBLongValue(0), VBLongType.LongPtr.DefaultValue);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TheNameLongPtr_ResolvesToTheAliasOfTheEnvironment(bool is64Bit)
    {
        Assert.IsTrue(IntrinsicVBTypes.TryResolve("longptr", is64Bit, out var type));

        Assert.AreSame(AliasOf(is64Bit), type);
        Assert.AreSame(type, IntrinsicVBTypes.LongPtrOf(is64Bit));
        Assert.AreSame(OrdinaryOf(is64Bit), IntrinsicVBTypes.AliasedTypeOf(type));
    }

    // MS-VBAL §5.3.1.5: an element of a param array given a LongPtr variable is that variable, which holds what a Variant holds as a LongLong or a Long.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ALongPtrVariable_IsWrittenThroughAParamArrayElement(bool is64Bit)
    {
        var variable = new ValueBindingHandle(OrdinaryOf(is64Bit).DefaultValue.RuntimeValue);
        var element = new VariantReferenceBindingHandle(variable, AliasOf(is64Bit));

        element.SetValue(null!, Variant(is64Bit));

        Assert.AreEqual(is64Bit ? (object)42L : 42, variable.Value.BoxedValue);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ALongPtrVariable_IsNotWrittenAValueOfTheOtherWidth(bool is64Bit)
    {
        var element = new VariantReferenceBindingHandle(new ValueBindingHandle(OrdinaryOf(is64Bit).DefaultValue.RuntimeValue), AliasOf(is64Bit));

        Assert.ThrowsExactly<InvalidOperationException>(() => element.SetValue(null!, Variant(!is64Bit)));
    }

    private static VBRuntimeVariantValue Variant(bool isLongLong)
        => isLongLong ? new(VBVarType.VBLongLong, new VBLongLongValue(42L)) : new(VBVarType.VBLong, new VBLongValue(42));
}
