using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;

namespace RDCore.Tests.Model.Values;

/// <summary>
/// The elements of an array of a fixed-width intrinsic type are bytes of one block: read and written as payloads without a cell, a cell made each time an
/// element is read through one or given to a caller and not kept, every cell of an element reading every write of it, and copied, let, reset, forgotten
/// and preserved over the bytes.
/// </summary>
[TestClass]
[TestCategory("RD-VBAL §2.5 Runtime Values")]
public sealed class VBArrayValueBlockTests
{
    private static VBFixedSizeArrayValue NewLongs(int uBound) => new([(0, uBound)], VBLongType.TypeInfo);

    private static object? Read(VBArrayValue array, int index) => array.ElementAt(index)!.RuntimeValue.BoxedValue;

    private static bool IsKnown(VBArrayValue array, int index) => ((IKnowledgeBinding)array.CellAt(index)!).IsKnown;

    private static long Payload(VBArrayValue array, int index)
    {
        Assert.IsTrue(array.TryReadElementAt(index, RecordFieldEncoding.Int32, out var integral, out _));
        return integral;
    }

    public static IEnumerable<object[]> Encodings =>
    [
        [VBByteType.TypeInfo, RecordFieldEncoding.Byte],
        [VBIntegerType.TypeInfo, RecordFieldEncoding.Int16],
        [VBBooleanType.TypeInfo, RecordFieldEncoding.Boolean],
        [VBLongType.TypeInfo, RecordFieldEncoding.Int32],
        [VBLongLongType.TypeInfo, RecordFieldEncoding.Int64],
        [VBSingleType.TypeInfo, RecordFieldEncoding.Single],
        [VBDoubleType.TypeInfo, RecordFieldEncoding.Double],
        [VBCurrencyType.TypeInfo, RecordFieldEncoding.Currency],
        [VBDateType.TypeInfo, RecordFieldEncoding.Double],
        [VBStringType.TypeInfo, RecordFieldEncoding.None],
        [VBVariantType.TypeInfo, RecordFieldEncoding.None],
    ];

    // an element is held as bytes as the field of a record of its type is.
    [TestMethod]
    [DynamicData(nameof(Encodings))]
    public void AnElementOfAFixedWidthType_IsHeldAsBytes_AsARecordFieldOfTheType(VBType type, RecordFieldEncoding encoding)
        => Assert.AreEqual(encoding, new VBFixedSizeArrayValue([(1, 3)], type).ElementEncoding);

    [TestMethod]
    public void AnElementWrittenAsAPayload_IsReadBack_AsAPayloadAndAsAValue_AndMakesNoCell()
    {
        var array = NewLongs(9);

        Assert.IsTrue(array.TryWriteElementAt(4, RecordFieldEncoding.Int32, -7, 0));

        Assert.AreEqual(-7L, Payload(array, 4));
        Assert.AreEqual(0L, Payload(array, 5));
        Assert.IsEmpty(array.MadeCells);
        Assert.AreEqual(-7, Read(array, 4));
    }

    [TestMethod]
    public void APayloadOfAnotherEncoding_OrOutOfTheBounds_IsNeitherReadNorWritten()
    {
        var array = NewLongs(9);

        Assert.IsFalse(array.TryWriteElementAt(4, RecordFieldEncoding.Int16, 1, 0));
        Assert.IsFalse(array.TryWriteElementAt(10, RecordFieldEncoding.Int32, 1, 0));
        Assert.IsFalse(array.TryReadElementAt(-1, RecordFieldEncoding.Int32, out _, out _));
        Assert.IsFalse(new VBFixedSizeArrayValue([(0, 9)], VBStringType.TypeInfo).TryReadElementAt(0, RecordFieldEncoding.None, out _, out _));
        Assert.AreEqual(0L, Payload(array, 4));
    }

    [TestMethod]
    public void AnElementsCell_IsNotKept_AndReadsAndWritesTheElementsBytes()
    {
        var array = NewLongs(9);
        var cell = array.CellAt(2)!;
        Assert.IsInstanceOfType<BlockBytesCell>(cell);
        _ = array.GetElementHandle(3);
        _ = array.ElementAt(4);
        Assert.IsEmpty(array.MadeCells);

        Assert.IsTrue(array.TryWriteElementAt(2, RecordFieldEncoding.Int32, 11, 0));
        Assert.AreEqual(11, cell.Value.BoxedValue);

        ((IKnowledgeBinding)cell).Store(new VBLongValue(12).RuntimeValue, isKnown: true);
        Assert.AreEqual(12L, Payload(array, 2));
    }

    // two cells of one element are one variable (MS-VBAL §5.3.1.11: a ByRef parameter is the variable it is given): each reads every write of the element,
    // through the other, as a payload, let or rebound, after it has read the element once.
    [TestMethod]
    public void TwoCellsOfOneElement_EachReadEveryWriteOfIt()
    {
        var array = NewLongs(9);
        var held = array.CellAt(3)!;
        var other = (IKnowledgeBinding)array.GetElementHandle(3)!;
        Assert.AreEqual(0, held.Value.BoxedValue, "the premise: the held cell has read the element");
        Assert.AreEqual(0, other.Value.BoxedValue, "the premise: the other cell has read the element");

        other.Store(new VBLongValue(5).RuntimeValue, isKnown: true);
        Assert.AreEqual(5, held.Value.BoxedValue);
        Assert.AreEqual(5, other.Value.BoxedValue);

        Assert.IsTrue(array.TryWriteElementAt(3, RecordFieldEncoding.Int32, 6, 0));
        Assert.AreEqual(6, held.Value.BoxedValue);

        Assert.IsTrue(array.TryLetElementAt(3, new VBLongValue(7)));
        Assert.AreEqual(7, held.Value.BoxedValue);

        Assert.IsTrue(array.TrySetElementAt(3, new ValueBindingHandle(new VBLongValue(8).RuntimeValue)));
        Assert.AreEqual(8, held.Value.BoxedValue);
        Assert.AreEqual(8, other.Value.BoxedValue);
    }

    // the copy an assignment makes holds its elements as the array does: two cells of one of its elements are one variable too.
    [TestMethod]
    public void TwoCellsOfOneElementOfACopy_EachReadEveryWriteOfIt()
    {
        var array = NewLongs(9);
        Assert.IsTrue(array.TryWriteElementAt(3, RecordFieldEncoding.Int32, 4, 0), "the premise: the array's elements are in a block, which the copy copies");
        var copy = array.DataCopy();
        var held = copy.CellAt(3)!;
        var other = (IKnowledgeBinding)copy.GetElementHandle(3)!;
        Assert.AreEqual(4, held.Value.BoxedValue, "the premise: the held cell has read the element");

        other.Store(new VBLongValue(5).RuntimeValue, isKnown: true);

        Assert.AreEqual(5, held.Value.BoxedValue);
        Assert.AreEqual(4, Read(array, 3), "the array copied is not written");
    }

    [TestMethod]
    public void ACellOfAnElement_IsToldByItsArray_AndNotByACopyOrAnotherArray()
    {
        var array = NewLongs(9);
        Assert.IsTrue(array.TryWriteElementAt(2, RecordFieldEncoding.Int32, 3, 0));
        var cell = array.CellAt(2)!;
        var copy = array.DataCopy();

        Assert.IsTrue(array.IsCellOfAnElement(cell));
        Assert.IsTrue(array.IsCellOfAnElement(array.GetElementHandle(7)!));
        Assert.IsTrue((array with { }).IsCellOfAnElement(cell));
        Assert.IsFalse(copy.IsCellOfAnElement(cell));
        Assert.IsFalse(array.IsCellOfAnElement(copy.CellAt(2)!));
        Assert.IsFalse(NewLongs(9).IsCellOfAnElement(cell));
        Assert.IsFalse(array.IsCellOfAnElement(new ValueBindingHandle(new VBLongValue(3).RuntimeValue)));

        // an element held in a cell keeps it: its cell is told by being one of the array's.
        var strings = new VBFixedSizeArrayValue([(1, 3)], VBStringType.TypeInfo);
        var kept = strings.CellAt(2)!;
        Assert.IsTrue(strings.IsCellOfAnElement(kept));
        Assert.IsFalse(strings.IsCellOfAnElement(strings.DataCopy().CellAt(2)!));
    }

    [TestMethod]
    public void AnArrayAndItsViews_ShareTheirElements_AndACopyOrAnotherArrayDoesNot()
    {
        var array = NewLongs(9);
        var view = array with { };

        Assert.IsTrue(array.SharesElementsWith(array));
        Assert.IsTrue(view.SharesElementsWith(array));
        Assert.IsTrue(array.SharesElementsWith(view));
        Assert.IsFalse(array.DataCopy().SharesElementsWith(array));
        Assert.IsFalse(NewLongs(9).SharesElementsWith(array));
        Assert.IsFalse(new VBResizableArrayValue([], VBLongType.TypeInfo).SharesElementsWith(new VBResizableArrayValue([], VBLongType.TypeInfo)));

        // a view given a cell of its own for an element holds the array's elements too.
        var strings = new VBFixedSizeArrayValue([(0, 2)], VBStringType.TypeInfo);
        var rebound = strings with { };
        Assert.IsTrue(rebound.TrySetElementAt(0, new ValueBindingHandle(new VBStringValue("x").RuntimeValue)));
        Assert.AreNotSame(strings.CellAt(0), rebound.CellAt(0), "the premise: the view's element 0 has a cell of its own");
        Assert.IsTrue(rebound.SharesElementsWith(strings));
    }

    // an element held as bytes is written where it is: a binding given it is written, not kept, and the cell made before reads it.
    [TestMethod]
    public void AnElementGivenABinding_IsWrittenWhatItHolds_WhichACellMadeBeforeReads()
    {
        var array = NewLongs(9);
        var cell = array.CellAt(1)!;
        var binding = new ValueBindingHandle(new VBLongValue(9).RuntimeValue);

        Assert.IsTrue(array.TrySetElementAt(1, binding));
        Assert.IsTrue(array.TryLetElementAt(3, new VBLongValue(5)));

        Assert.AreNotSame(binding, array.CellAt(1));
        Assert.AreEqual(9, cell.Value.BoxedValue);
        Assert.AreEqual(5L, Payload(array, 3));
    }

    [TestMethod]
    public void ACopy_SharesNoElement_AndMakesNoCell()
    {
        var array = NewLongs(999);
        Assert.IsTrue(array.TryWriteElementAt(10, RecordFieldEncoding.Int32, 3, 0));
        var cell = array.CellAt(10)!;

        var copy = array.DataCopy();
        Assert.IsEmpty(copy.MadeCells);
        Assert.IsTrue(copy.TryWriteElementAt(10, RecordFieldEncoding.Int32, 4, 0));

        Assert.AreEqual(3, cell.Value.BoxedValue);
        Assert.AreEqual(4L, Payload(copy, 10));
        Assert.AreNotSame(cell, copy.CellAt(10));
    }

    // MS-VBAL §5.4.3.8: the elements are let in place, which a cell made of one before reads.
    [TestMethod]
    public void AnArrayLetAnother_IsWrittenWhereItIs_WhichItsCellsRead()
    {
        var array = NewLongs(9);
        var cell = array.CellAt(4)!;
        Assert.AreEqual(0, cell.Value.BoxedValue);
        var source = NewLongs(9);
        Assert.IsTrue(source.TryWriteElementAt(4, RecordFieldEncoding.Int32, 8, 0));

        Assert.IsTrue(array.TryLetFrom(source.DataCopy()));

        Assert.AreEqual(8, cell.Value.BoxedValue);
        Assert.IsFalse(array.TryLetFrom(NewLongs(8)), "the premise: an array of other bounds is not let");
    }

    [TestMethod]
    public void ResettingTheElements_GivesEachTheDefault_WhichItsCellReads_AndMakesThemKnown()
    {
        var array = NewLongs(9);
        Assert.IsTrue(array.TryLetElementAt(4, new VBLongValue(6)));
        var cell = array.CellAt(4)!;
        Assert.AreEqual(6, cell.Value.BoxedValue);
        array.ForgetElements();

        array.ResetElements();

        Assert.AreEqual(0, cell.Value.BoxedValue);
        Assert.IsTrue(IsKnown(array, 4));
        Assert.IsTrue(IsKnown(array, 9));
    }

    [TestMethod]
    public void ForgettingTheElements_ForAValue_KeepsTheElementsThatHoldIt_AndACopyOrALetKnowsWhatItKnows()
    {
        var array = NewLongs(9);
        Assert.IsTrue(array.TryWriteElementAt(1, RecordFieldEncoding.Int32, 2, 0));

        array.ForgetElements(new VBLongValue(2).RuntimeValue);

        Assert.IsTrue(IsKnown(array, 1));
        Assert.IsFalse(IsKnown(array, 2));
        var copy = array.DataCopy();
        Assert.IsTrue(IsKnown(copy, 1));
        Assert.IsFalse(IsKnown(copy, 2));
        var let = NewLongs(9);
        Assert.IsTrue(let.TryLetFrom(copy));
        Assert.IsFalse(IsKnown(let, 2));
        Assert.IsTrue(let.TryWriteElementAt(2, RecordFieldEncoding.Int32, 5, 0));
        Assert.IsTrue(IsKnown(let, 2));
    }

    [TestMethod]
    public void ForgettingTheElements_ForTheDefault_KeepsThemKnown_AndForNoValue_ForgetsThem()
    {
        var array = NewLongs(9);

        array.ForgetElements(VBLongType.TypeInfo.DefaultValue.RuntimeValue);
        Assert.IsTrue(IsKnown(array, 9));

        array.ForgetElements();
        Assert.IsFalse(IsKnown(array, 9));
    }

    // MS-VBAL §5.4.3.3: a ReDim Preserve changes the upper bound of the last dimension only, so each element kept is at the flat index it was at.
    [TestMethod]
    [DataRow(4, DisplayName = "grown")]
    [DataRow(1, DisplayName = "shrunk")]
    public void APreservedArray_KeepsEachElementStillInItsBounds_AndAnElementGainedIsTheDefault(int lastUpper)
    {
        var array = new VBResizableArrayValue([(0, 1), (1, 2)], VBDoubleType.TypeInfo);
        for (var index = 0; index < array.Length; index++)
        {
            Assert.IsTrue(array.TryWriteElementAt(index, RecordFieldEncoding.Double, 0, index + 0.5));
        }

        var resized = new VBResizableArrayValue([(0, 1), (1, lastUpper)], VBDoubleType.TypeInfo);
        Assert.IsTrue(resized.TryPreserveFrom(array));

        for (var index = 0; index < resized.Length; index++)
        {
            Assert.IsTrue(resized.TryReadElementAt(index, RecordFieldEncoding.Double, out _, out var floating));
            Assert.AreEqual(index < array.Length ? index + 0.5 : 0d, floating, $"element {index}");
        }

        Assert.IsEmpty(resized.MadeCells);
    }

    [TestMethod]
    [DataRow(0, 1, 1, 3, DisplayName = "another lower bound of the last dimension")]
    [DataRow(0, 2, 1, 2, DisplayName = "another bound of the first dimension")]
    public void AnArrayOfOtherBoundsThanTheLastUpperOne_IsNotPreserved(int firstLower, int firstUpper, int lastLower, int lastUpper)
    {
        var array = new VBResizableArrayValue([(0, 1), (1, 2)], VBLongType.TypeInfo);
        Assert.IsTrue(array.TryWriteElementAt(0, RecordFieldEncoding.Int32, 1, 0));
        var other = new VBResizableArrayValue([(firstLower, firstUpper), (lastLower == 1 ? 0 : lastLower, lastUpper)], VBLongType.TypeInfo);

        Assert.IsFalse(other.TryPreserveFrom(array));
        Assert.AreEqual(0L, Payload(other, 0));
    }

    // an element held in a cell keeps its cell, which a ByRef parameter given it may be bound to.
    [TestMethod]
    public void APreservedArrayOfCells_KeepsTheCellsOfTheElementsKept()
    {
        var array = new VBResizableArrayValue([(1, 3)], VBStringType.TypeInfo);
        Assert.IsTrue(array.TryLetElementAt(1, new VBStringValue("kept")));
        var cell = array.CellAt(1)!;
        var dropped = array.CellAt(2)!;

        var resized = new VBResizableArrayValue([(1, 2)], VBStringType.TypeInfo);
        Assert.IsTrue(resized.TryPreserveFrom(array));

        Assert.AreSame(cell, resized.CellAt(1));
        Assert.AreEqual("kept", Read(resized, 1));
        Assert.IsFalse(resized.MadeCells.Any(made => ReferenceEquals(made.Cell, dropped)));
    }

    private static short Int16At(byte[] bytes, int index) => System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(index * 2));

    [TestMethod]
    public void TheBytesOfElementsNeverWritten_AreZeros_AndCopyingThemMakesNoCell()
    {
        var array = NewLongs(2);
        var bytes = new byte[12];
        bytes.AsSpan().Fill(0xAA);

        Assert.IsTrue(array.TryCopyElementBytesTo(bytes));

        CollectionAssert.AreEqual(new byte[12], bytes);
        Assert.IsEmpty(array.MadeCells);
    }

    // MS-VBAL §5.4.2.4.1: the elements are in the order every flat index reads them, the first subscript varying fastest, one element's width apart.
    [TestMethod]
    public void TheBytesOfARankTwoArray_AreEachElementLittleEndian_TheFirstSubscriptVaryingFastest()
    {
        var array = new VBFixedSizeArrayValue([(0, 1), (1, 3)], VBIntegerType.TypeInfo);
        foreach (var subscripts in array.Subscripts())
        {
            Assert.IsTrue(array.TryWriteElementAt(array.IndexOf(subscripts), RecordFieldEncoding.Int16, -(10 * subscripts[0] + subscripts[1]), 0));
        }

        var bytes = new byte[array.Length * RecordShape.WidthOf(RecordFieldEncoding.Int16)];
        Assert.IsTrue(array.TryCopyElementBytesTo(bytes));

        // (0, 1), (1, 1), (0, 2), (1, 2), (0, 3), (1, 3)
        CollectionAssert.AreEqual(new short[] { -1, -11, -2, -12, -3, -13 }, Enumerable.Range(0, 6).Select(index => Int16At(bytes, index)).ToArray());
    }

    [TestMethod]
    public void TheBytesLetIn_AreTheElements_WhichACellMadeBeforeReads_AndAreKnown()
    {
        var array = NewLongs(2);
        var cell = array.CellAt(2)!;
        array.ForgetElements();

        Assert.IsTrue(array.TryLetElementBytesFrom([1, 0, 0, 0, 0xFE, 0xFF, 0xFF, 0xFF, 7, 1, 0, 0]));

        Assert.AreEqual(1L, Payload(array, 0));
        Assert.AreEqual(-2L, Payload(array, 1));
        Assert.AreEqual(263, cell.Value.BoxedValue);
        Assert.IsFalse(array.MadeCells.Any(), "an element held as bytes keeps no cell");
        Assert.IsTrue(array.IsCellOfAnElement(cell));
        Assert.IsTrue(IsKnown(array, 0) && IsKnown(array, 1) && IsKnown(array, 2));
    }

    [TestMethod]
    public void TheBytesCopiedOutOfARankTwoArray_LetIntoAnother_GiveItTheSameElements()
    {
        var array = new VBFixedSizeArrayValue([(0, 1), (1, 3)], VBDoubleType.TypeInfo);
        for (var index = 0; index < array.Length; index++)
        {
            Assert.IsTrue(array.TryWriteElementAt(index, RecordFieldEncoding.Double, 0, index + 0.25));
        }

        var bytes = new byte[array.Length * RecordShape.WidthOf(RecordFieldEncoding.Double)];
        var other = new VBFixedSizeArrayValue([(0, 1), (1, 3)], VBDoubleType.TypeInfo);
        Assert.IsTrue(array.TryCopyElementBytesTo(bytes));
        Assert.IsTrue(other.TryLetElementBytesFrom(bytes));

        for (var index = 0; index < other.Length; index++)
        {
            Assert.AreEqual(index + 0.25, Read(other, index));
        }
    }

    // the bytes are let as given: a caller that wants a Boolean's -1 or 0 normalizes them first.
    [TestMethod]
    public void ABooleanElementLetBytesOfOne_HoldsOne()
    {
        var array = new VBFixedSizeArrayValue([(0, 1)], VBBooleanType.TypeInfo);

        Assert.IsTrue(array.TryLetElementBytesFrom([0xFF, 0xFF, 1, 0]));

        Assert.IsTrue(array.TryReadElementAt(0, RecordFieldEncoding.Boolean, out var first, out _));
        Assert.IsTrue(array.TryReadElementAt(1, RecordFieldEncoding.Boolean, out var second, out _));
        Assert.AreEqual(-1L, first);
        Assert.AreEqual(1L, second);
    }

    [TestMethod]
    public void TheBytesOfAnArrayOfNoElement_AreNone()
    {
        var array = new VBResizableArrayValue([], VBLongType.TypeInfo);

        Assert.IsTrue(array.TryCopyElementBytesTo([]));
        Assert.IsTrue(array.TryLetElementBytesFrom([]));
        Assert.IsFalse(array.TryLetElementBytesFrom([0, 0, 0, 0]));
    }

    [TestMethod]
    [DataRow(11, DisplayName = "one byte short")]
    [DataRow(16, DisplayName = "one element too many")]
    public void BytesNotTheLengthOfTheElements_AreNeitherCopiedNorLet(int length)
    {
        var array = NewLongs(2);
        Assert.IsTrue(array.TryWriteElementAt(0, RecordFieldEncoding.Int32, 5, 0));
        var bytes = new byte[length];
        bytes.AsSpan().Fill(0xAA);

        Assert.IsFalse(array.TryCopyElementBytesTo(bytes));
        Assert.IsFalse(array.TryLetElementBytesFrom(bytes));

        Assert.IsTrue(bytes.All(value => value == 0xAA));
        Assert.AreEqual(5L, Payload(array, 0));
    }

    public static IEnumerable<object[]> ElementsHeldInCells =>
    [
        [VBStringType.TypeInfo],
        [VBVariantType.TypeInfo],
    ];

    [TestMethod]
    [DynamicData(nameof(ElementsHeldInCells))]
    public void TheElementsOfAnArrayHeldInCells_AreNeitherCopiedNorLetAsBytes(VBType type)
    {
        var array = new VBFixedSizeArrayValue([(0, 1)], type);
        var bytes = new byte[2 * RecordShape.WidthOf(RecordFieldEncoding.Int32)];

        Assert.AreEqual(RecordFieldEncoding.None, array.ElementEncoding, "the premise: the elements are held in cells");
        Assert.IsFalse(array.TryCopyElementBytesTo(bytes));
        Assert.IsFalse(array.TryLetElementBytesFrom(bytes));
        // an element held in a cell is 0 bytes wide (RecordShape.WidthOf), so no bytes are Length times that width and still refused
        Assert.IsFalse(array.TryCopyElementBytesTo([]));
        Assert.IsFalse(array.TryLetElementBytesFrom([]));
        Assert.IsEmpty(array.MadeCells);
    }
}
