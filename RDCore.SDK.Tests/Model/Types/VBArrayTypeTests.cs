using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Complex;

namespace RDCore.Tests.Model.Types;

/// <summary>
/// <see cref="VBArrayType.SameElementType"/>: whether an array given is an array of the element type a parameter declares.
/// </summary>
[TestClass]
public sealed class VBArrayTypeTests
{
    private static readonly Uri Root = TestUri.WorkspaceRoot();

    private static VBEnumType Enum(string name)
        => new(new VBEnumMemberSymbol(Root, TestUri.TestModuleUri(), name, ScopeKind.Module, SymbolKindExt.Enum,
            VBUnknownType.TypeInfo, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public), members: null);

    [TestMethod]
    public void AnElementTypeOfTheSameKindAndName_IsTheSame()
    {
        Assert.IsTrue(VBArrayType.SameElementType(VBLongType.TypeInfo, VBLongType.TypeInfo));
        Assert.IsTrue(VBArrayType.SameElementType(VBStringType.TypeInfo, VBStringType.TypeInfo));
    }

    [TestMethod]
    public void AnotherIntrinsicType_IsNotTheSame()
    {
        Assert.IsFalse(VBArrayType.SameElementType(VBLongType.TypeInfo, VBIntegerType.TypeInfo));
        Assert.IsFalse(VBArrayType.SameElementType(VBVariantType.TypeInfo, VBLongType.TypeInfo));
    }

    [TestMethod]
    public void AFixedLengthString_IsAStringOfAnotherKind()
    {
        Assert.IsFalse(VBArrayType.SameElementType(VBStringType.TypeInfo, new VBFixedStringType(10)));
        Assert.IsFalse(VBArrayType.SameElementType(new VBFixedStringType(10), VBStringType.TypeInfo));
    }

    [TestMethod]
    public void AnEnum_IsNotALong_AndAnyTwoEnumsAreTheSame()
    {
        Assert.IsFalse(VBArrayType.SameElementType(VBLongType.TypeInfo, Enum("Colour")));
        Assert.IsFalse(VBArrayType.SameElementType(Enum("Colour"), VBLongType.TypeInfo));
        Assert.IsTrue(VBArrayType.SameElementType(Enum("Colour"), Enum("Shape")));
    }

    // MS-VBAL §2.2: an array of either name is given to a parameter declared as an array of the other.
    [TestMethod]
    public void ALongPtr_IsTheTypeItIsAnAliasOf()
    {
        Assert.IsTrue(VBArrayType.SameElementType(VBLongPtrType_x64.TypeInfo, VBLongLongType.TypeInfo), "64-bit, a LongLong array to a LongPtr one");
        Assert.IsTrue(VBArrayType.SameElementType(VBLongLongType.TypeInfo, VBLongPtrType_x64.TypeInfo), "64-bit, a LongPtr array to a LongLong one");
        Assert.IsTrue(VBArrayType.SameElementType(VBLongPtrType_x86.TypeInfo, VBLongType.TypeInfo), "32-bit, a Long array to a LongPtr one");
        Assert.IsTrue(VBArrayType.SameElementType(VBLongType.TypeInfo, VBLongPtrType_x86.TypeInfo), "32-bit, a LongPtr array to a Long one");
        Assert.IsTrue(VBArrayType.SameElementType(VBLongLongType.LongPtr, VBLongLongType.TypeInfo), "the 64-bit alias, a LongLong array to a LongPtr one");
        Assert.IsTrue(VBArrayType.SameElementType(VBLongLongType.TypeInfo, VBLongLongType.LongPtr), "the 64-bit alias, a LongPtr array to a LongLong one");
        Assert.IsTrue(VBArrayType.SameElementType(VBLongType.LongPtr, VBLongType.TypeInfo), "the 32-bit alias, a Long array to a LongPtr one");
        Assert.IsTrue(VBArrayType.SameElementType(VBLongType.TypeInfo, VBLongType.LongPtr), "the 32-bit alias, a LongPtr array to a Long one");
    }

    [TestMethod]
    public void ALongPtr_IsNotTheTypeItIsAnAliasOfInTheOtherBitness()
    {
        Assert.IsFalse(VBArrayType.SameElementType(VBLongPtrType_x64.TypeInfo, VBLongType.TypeInfo), "64-bit, a Long array to a LongPtr one");
        Assert.IsFalse(VBArrayType.SameElementType(VBLongType.TypeInfo, VBLongPtrType_x64.TypeInfo), "64-bit, a LongPtr array to a Long one");
        Assert.IsFalse(VBArrayType.SameElementType(VBLongPtrType_x86.TypeInfo, VBLongLongType.TypeInfo), "32-bit, a LongLong array to a LongPtr one");
        Assert.IsFalse(VBArrayType.SameElementType(VBLongLongType.TypeInfo, VBLongPtrType_x86.TypeInfo), "32-bit, a LongPtr array to a LongLong one");
        Assert.IsFalse(VBArrayType.SameElementType(VBLongLongType.LongPtr, VBLongType.TypeInfo), "the 64-bit alias, a Long array to a LongPtr one");
        Assert.IsFalse(VBArrayType.SameElementType(VBLongLongType.TypeInfo, VBLongType.LongPtr), "the 32-bit alias, a LongPtr array to a LongLong one");
    }

    [TestMethod]
    public void ATypeThatIsNotKnown_IsNotATypeThatDiffers()
    {
        Assert.IsTrue(VBArrayType.SameElementType(VBUnknownType.TypeInfo, VBLongType.TypeInfo));
        Assert.IsTrue(VBArrayType.SameElementType(VBStringType.TypeInfo, VBUnknownType.TypeInfo));
    }

    [TestMethod]
    public void AResizableArrayOfByte_IsTheByteArrayType()
        => Assert.IsInstanceOfType<VBResizableByteArrayType>(VBResizableArrayType.Of(VBByteType.TypeInfo));

    [TestMethod]
    public void AResizableArrayOfAnotherType_IsAnArrayOfThatType()
    {
        var array = VBResizableArrayType.Of(VBLongType.TypeInfo);

        Assert.IsNotInstanceOfType<VBResizableByteArrayType>(array);
        Assert.AreSame(VBLongType.TypeInfo, array.ItemType);
    }
}
