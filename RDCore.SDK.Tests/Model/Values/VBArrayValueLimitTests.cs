using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;

namespace RDCore.Tests.Model.Values;

/// <summary>
/// How many elements an array holds: as many as the offsets of their bytes, which are an <see cref="int"/>, let one block hold. No test here makes the block
/// of a large array.
/// </summary>
[TestClass]
[TestCategory("MS-VBAL 5.4.3.3 ReDim Statement")]
public sealed class VBArrayValueLimitTests
{
    // a record of so many Doubles, each 8 bytes of it.
    private static VBUserDefinedType RecordOfDoubles(int count)
    {
        const string name = "TWide";
        var uri = TestUri.TestModuleUserDefinedTypeUri(name);
        var symbol = new VBUserDefinedTypeMemberSymbol(uri, uri, name, ScopeKind.Module, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public);
        return new VBUserDefinedType(symbol, [.. Enumerable.Range(1, count).Select(number => Field(name, $"F{number}", VBDoubleType.TypeInfo))]);
    }

    private static VBUserDefinedTypeFieldSymbol Field(string typeName, string name, VBType type)
    {
        var uri = TestUri.TestUserDefinedTypeMemberUri(name, typeName);
        return new VBUserDefinedTypeFieldSymbol(uri, uri, name, type, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public);
    }

    public static IEnumerable<object[]> FixedWidthTypes =>
    [
        [VBByteType.TypeInfo, 2_147_483_591L],
        [VBIntegerType.TypeInfo, 1_073_741_795L],
        [VBBooleanType.TypeInfo, 1_073_741_795L],
        [VBLongType.TypeInfo, 536_870_897L],
        [VBSingleType.TypeInfo, 536_870_897L],
        [new VBEnumType(RecordOfDoubles(1).Symbol), 536_870_897L],
        [VBLongLongType.TypeInfo, 268_435_448L],
        [VBDoubleType.TypeInfo, 268_435_448L],
        [VBCurrencyType.TypeInfo, 268_435_448L],
        [VBDateType.TypeInfo, 268_435_448L],
    ];

    // the bytes of the most elements are at offsets an int counts, and those of one more element are not in the largest block.
    [TestMethod]
    [DynamicData(nameof(FixedWidthTypes))]
    public void AnArrayOfAFixedWidthType_HoldsAsManyElementsAsItsBytesLetOneBlockHold(VBType type, long expected)
    {
        var width = RecordShape.WidthOf(new VBResizableArrayValue([(1, 1)], type).ElementEncoding);

        Assert.AreEqual(expected, VBArrayValue.MaximumLengthOf(type));
        Assert.IsLessThanOrEqualTo(Array.MaxLength, expected * width);
        Assert.IsGreaterThan(Array.MaxLength, (expected + 1) * width);
        Assert.AreEqual((int)expected, new VBResizableArrayValue([(1, (int)expected)], type).Length);
    }

    [TestMethod]
    public void AnArrayWhoseElementsAreInCells_HoldsTwoToTheTwentyFourth()
    {
        Assert.AreEqual(16_777_216L, VBArrayValue.MaximumLengthOf(VBStringType.TypeInfo));
        Assert.AreEqual(16_777_216L, VBArrayValue.MaximumLengthOf(VBVariantType.TypeInfo));
        Assert.AreEqual(16_777_216L, VBArrayValue.MaximumLengthOf(VBObjectType.TypeInfo));
    }

    // the last subscripts of an array of two dimensions are those of its last element, past 2^24.
    [TestMethod]
    public void TheLastElementOfALargeArray_IsAtItsFlatIndex()
    {
        var array = new VBResizableArrayValue([(1, 40_000), (1, 50_000)], VBByteType.TypeInfo);

        Assert.AreEqual(1_999_999_999, array.IndexOf([40_000, 50_000]));
        Assert.AreEqual(-1, array.IndexOf([40_001, 50_000]));
    }

    [TestMethod]
    public void ADeclaration_IsHeldToTheLimitOfItsElementType_AndAFieldToTheLimitOfARecord()
    {
        var bytes = new VBFixedSizeArrayType(VBByteType.TypeInfo);

        Assert.AreEqual(2_147_483_591L, VBArrayValue.MaximumLengthOf(Variable(bytes)));
        Assert.AreEqual(16_777_216L, VBArrayValue.MaximumLengthOf(Variable(new VBFixedSizeArrayType(VBStringType.TypeInfo))));
        Assert.AreEqual(16_777_216L, VBArrayValue.MaximumLengthOf(Variable(new VBFixedSizeArrayType(RecordOfDoubles(33)))));
        Assert.AreEqual((long)Array.MaxLength, VBArrayValue.MaximumLengthOf(Variable(new VBFixedSizeArrayType(new VBUnresolvedType("Colour")))));
        Assert.AreEqual(16_777_216L, VBArrayValue.MaximumLengthOf(Field("TWide", "Buffer", bytes)));
    }

    private static VBLocalVariableSymbol Variable(VBType type)
        => new(TestUri.WorkspaceRoot(), TestUri.TestSubProcUri(), "b", ScopeKind.Local, SourceRange.Empty, SourceRange.Empty, ResolvedType: type);

    [TestMethod]
    public void ForgettingTheElementsOfALargeArray_TakesNoMemory_AndNoneIsKnown_WhateverIsWritten()
    {
        var array = new VBResizableArrayValue([(0, 100_000_000)], VBLongType.TypeInfo);
        var start = GC.GetAllocatedBytesForCurrentThread();

        array.ForgetElements(new VBLongValue(0).RuntimeValue);
        Assert.IsTrue(array.TryWriteElementAt(3, RecordFieldEncoding.Int32, 5, 0));
        Assert.IsTrue(array.TryLetElementAt(4, new VBLongValue(6)));
        Assert.IsTrue(array.TryReserveElements());
        var copy = array.DataCopy();
        var longer = new VBResizableArrayValue([(0, 100_000_001)], VBLongType.TypeInfo);
        Assert.IsTrue(longer.TryPreserveFrom(array));
        array.ResetElements();

        foreach (var forgotten in new VBArrayValue[] { array, copy, longer })
        {
            Assert.IsFalse(IsKnown(forgotten, 3));
            Assert.IsFalse(IsKnown(forgotten, 4));
            Assert.IsFalse(IsKnown(forgotten, 100_000_000));
        }

        Assert.IsLessThan(1L << 20, GC.GetAllocatedBytesForCurrentThread() - start);
    }

    private static bool IsKnown(VBArrayValue array, int index) => ((IKnowledgeBinding)array.CellAt(index)!).IsKnown;

    [TestMethod]
    [DataRow(1, 16_777_216L, DisplayName = "of 8 bytes: the most of any record")]
    [DataRow(16, 16_777_215L, DisplayName = "of 128 bytes: 2^24 of them are 2^31 bytes")]
    [DataRow(33, 8_134_407L, DisplayName = "of 264 bytes: 2^24 of them are more than 2^32 bytes")]
    public void AnArrayOfRecords_HoldsAsManyAsTheirBytesLetOneBlockHold(int doubles, long expected)
    {
        var record = RecordOfDoubles(doubles);

        Assert.AreEqual(expected, VBArrayValue.MaximumLengthOf(record));
        Assert.IsLessThanOrEqualTo(Array.MaxLength, expected * RecordShape.Of(record).ByteSize);
    }

    // counted in 32 bits, the bytes of 2^24 records of 264 bytes are 134,217,728, a block in which two elements would share bytes.
    [TestMethod]
    [DataRow(16, DisplayName = "2^31 bytes")]
    [DataRow(33, DisplayName = "more than 2^32 bytes")]
    public void TheBlockOfMoreRecordsThanItsBytesCanCount_IsNotMade(int doubles)
    {
        var array = new VBResizableArrayValue([(1, 1 << 24)], RecordOfDoubles(doubles));

        Assert.ThrowsExactly<OverflowException>(() => array.TryGetRecordField(0, 0, RecordFieldEncoding.Double, out _));
    }

    [TestMethod]
    [DataRow(16_777_215, false, DisplayName = "one byte less than 16 MB")]
    [DataRow(16_777_216, true, DisplayName = "16 MB")]
    public void AnArray_IsLarge_FromSixteenMegabytesOfElements(int bytes, bool expected)
    {
        Assert.AreEqual(expected, new VBResizableArrayValue([(1, bytes)], VBByteType.TypeInfo).IsLarge);
        Assert.AreEqual(expected, new VBResizableArrayValue([(1, bytes / 2)], VBIntegerType.TypeInfo).IsLarge);
        Assert.IsFalse(new VBResizableArrayValue([(1, bytes)], VBStringType.TypeInfo).IsLarge, "the elements are held in cells, made one by one");
    }

    // the memory a thread was given says when the block is made.
    [TestMethod]
    public void TheElementsReserved_AreNotMadeAgainByTheFirstWrite()
    {
        var array = new VBResizableArrayValue([(1, 1 << 24)], VBByteType.TypeInfo);
        var start = GC.GetAllocatedBytesForCurrentThread();

        Assert.IsTrue(array.TryReserveElements());
        var reserved = GC.GetAllocatedBytesForCurrentThread();
        Assert.IsTrue(array.TryWriteElementAt((1 << 24) - 1, RecordFieldEncoding.Byte, 7, 0));
        var written = GC.GetAllocatedBytesForCurrentThread();

        Assert.IsGreaterThanOrEqualTo(1L << 24, reserved - start);
        Assert.IsLessThan(1L << 20, written - reserved);
        Assert.AreEqual((byte)7, array.ElementAt((1 << 24) - 1)!.RuntimeValue.BoxedValue);
    }

    [TestMethod]
    public void AnArrayThatIsNotLarge_ReservesNothing()
    {
        var array = new VBResizableArrayValue([(1, (1 << 24) - 1)], VBByteType.TypeInfo);
        var start = GC.GetAllocatedBytesForCurrentThread();

        Assert.IsTrue(array.TryReserveElements());

        Assert.IsLessThan(1L << 20, GC.GetAllocatedBytesForCurrentThread() - start);
    }

    [TestMethod]
    [DataRow(16)]
    [DataRow(33)]
    public void TheElementsOfMoreRecordsThanOneBlockHolds_AreNotReserved(int doubles)
        => Assert.IsFalse(new VBResizableArrayValue([(1, 1 << 24)], RecordOfDoubles(doubles)).TryReserveElements());

    [TestMethod]
    public void ACopyThatHasItsMemory_IsTheCopyAnAssignmentMakes()
    {
        var array = new VBResizableArrayValue([(1, 3)], VBLongType.TypeInfo);
        Assert.IsTrue(array.TryWriteElementAt(1, RecordFieldEncoding.Int32, 5, 0));

        Assert.IsTrue(array.TryDataCopy(out var copy));
        Assert.IsTrue(array.TryWriteElementAt(1, RecordFieldEncoding.Int32, 6, 0));

        Assert.AreEqual(5, copy.ElementAt(1)!.RuntimeValue.BoxedValue);
    }

    [TestMethod]
    public void TheSizeOfAnArray_IsNeverLessThanItsBytes()
        => Assert.AreEqual(int.MaxValue, new VBResizableArrayValue([(1, 1 << 24)], RecordOfDoubles(33)).Size);

    [TestMethod]
    public void AnArrayOfMoreElementsThanAnyHolds_IsNotMadeWithAnotherLength()
    {
        Assert.ThrowsExactly<InsufficientMemoryException>(() => new VBResizableArrayValue([(0, int.MaxValue)], VBByteType.TypeInfo));
        Assert.ThrowsExactly<InsufficientMemoryException>(() => new VBResizableArrayValue([(0, 65535), (0, 65535)], VBByteType.TypeInfo));
        Assert.ThrowsExactly<InsufficientMemoryException>(() => new VBResizableArrayValue([(0, 65535), (0, 65536)], VBByteType.TypeInfo));
        Assert.AreEqual(0, new VBResizableArrayValue([(0, int.MaxValue), (5, 4)], VBByteType.TypeInfo).Length);
    }

    [TestMethod]
    public void TheLengthOfBounds_IsCountedPastWhatAnyArrayHolds()
    {
        Assert.AreEqual(100_000_001L, VBArrayValue.LengthOf([(0, 100_000_000)]));
        Assert.AreEqual(int.MaxValue + 1L, VBArrayValue.LengthOf([(0, int.MaxValue)]));
        Assert.AreEqual(int.MaxValue + 1L, VBArrayValue.LengthOf([(int.MinValue, int.MaxValue), (int.MinValue, int.MaxValue), (int.MinValue, int.MaxValue)]));
        Assert.AreEqual(0L, VBArrayValue.LengthOf([(0, int.MaxValue), (0, int.MaxValue), (5, 4)]));
    }

    private static readonly (int, int) AllOfInt = (int.MinValue, int.MaxValue);
    private static readonly (int, int) NoElement = (5, 4);

    // the product of the lengths of two dimensions of 2^32 is 2^64, and that of 2^31 and 2^32 is 2^63: neither fits a long.
    public static IEnumerable<object[]> TooManyElements =>
    [
        [new[] { AllOfInt, AllOfInt }],
        [new[] { AllOfInt, AllOfInt, AllOfInt }],
        [new[] { (0, int.MaxValue), AllOfInt }],
    ];

    public static IEnumerable<object[]> NoElements =>
    [
        [new[] { NoElement, AllOfInt }],
        [new[] { AllOfInt, NoElement }],
        [new[] { AllOfInt, AllOfInt, NoElement }],
        [new[] { NoElement, AllOfInt, AllOfInt }],
    ];

    [TestMethod]
    [DynamicData(nameof(TooManyElements))]
    public void DimensionsWhoseProductOverflowsALong_AreMoreElementsThanAnyArrayHolds((int, int)[] bounds)
    {
        Assert.AreEqual(int.MaxValue + 1L, VBArrayValue.LengthOf(bounds));
        Assert.ThrowsExactly<InsufficientMemoryException>(() => new VBResizableArrayValue(bounds, VBByteType.TypeInfo));
    }

    [TestMethod]
    [DynamicData(nameof(NoElements))]
    public void ADimensionOfNoElements_MakesNone_WhereverItStands((int, int)[] bounds)
    {
        Assert.AreEqual(0L, VBArrayValue.LengthOf(bounds));
        Assert.AreEqual(0, new VBResizableArrayValue(bounds, VBByteType.TypeInfo).Length);
    }
}
