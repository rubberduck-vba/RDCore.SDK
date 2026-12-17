using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;

namespace RDCore.Tests.Model.Values;

/// <summary>
/// A number, a <c>Boolean</c> or a <c>Date</c> an element of an array of <c>Variant</c>s holds in place (<see cref="VBArrayValue.TryWriteVariantAt"/>): it
/// is read, copied, preserved, let, reset and forgotten as one held in a cell is, and its cell, once something is given it, is the element.
/// </summary>
[TestClass]
[TestCategory("RD-VBAL §2.5 Runtime Values")]
public sealed class VBArrayValueVariantTests
{
    private ValueBindingHandle? _made;

    // the cell the runtime would give an element, holding Empty.
    private ValueBindingHandle MakeCell() => _made = new(new VBRuntimeVariantValue(VBVarType.VBEmpty, VBEmptyValue.Empty));

    private VBResizableArrayValue NewArray(int uBound = 4) => new([(0, uBound)], VBVariantType.TypeInfo, elementCell: MakeCell);

    private static VBTypedValue Held(VBArrayValue array, int index) => ((VBRuntimeVariantValue)array.CellAt(index)!.Value).WrappedValue;

    private static void Write(VBArrayValue array, int index, int value) => Assert.IsTrue(array.TryWriteVariantAt(index, VBLongType.TypeInfo, value));

    private static long? Read(VBArrayValue array, int index) => array.TryReadVariantAt(index, out _, out var bits) ? bits : null;

    private static IEnumerable<object[]> Values =>
    [
        [VBByteType.TypeInfo, 200L, (byte)200],
        [VBIntegerType.TypeInfo, -7L, (short)-7],
        [VBLongType.TypeInfo, 70000L, 70000],
        [VBLongLongType.TypeInfo, long.MinValue, long.MinValue],
        [VBSingleType.TypeInfo, BitConverter.DoubleToInt64Bits(1.5), 1.5f],
        [VBDoubleType.TypeInfo, BitConverter.DoubleToInt64Bits(-0.1), -0.1],
        [VBDateType.TypeInfo, BitConverter.DoubleToInt64Bits(36527.25), 36527.25],
    ];

    [TestMethod]
    [DynamicData(nameof(Values))]
    public void AValueHeldInPlace_IsReadInPlace_AndThenInTheCellTheElementIsGiven(VBType type, long bits, object boxed)
    {
        var array = NewArray();

        Assert.IsTrue(array.TryWriteVariantAt(2, type, bits));
        Assert.IsTrue(array.TryReadVariantAt(2, out var read, out var readBits));
        Assert.AreSame(type, read);
        Assert.AreEqual(bits, readBits);
        Assert.IsEmpty(array.MadeCells);

        var held = Held(array, 2);
        Assert.AreEqual(type, held.TypeInfo);
        Assert.AreEqual(boxed, held.RuntimeValue.BoxedValue);
        Assert.IsTrue(((IKnowledgeBinding)array.CellAt(2)!).IsKnown);
    }

    [TestMethod]
    public void ABooleanAndACurrencyHeldInPlace_AreReadAsTheirValues()
    {
        var array = NewArray();
        Assert.IsTrue(array.TryWriteVariantAt(0, VBBooleanType.TypeInfo, -1));
        Assert.IsTrue(array.TryWriteVariantAt(1, VBCurrencyType.TypeInfo, 22500));

        Assert.AreEqual(new VBBooleanValue(true).RuntimeValue, Held(array, 0).RuntimeValue);
        Assert.AreEqual(new VBCurrencyValue(2.25m).RuntimeValue, Held(array, 1).RuntimeValue);
    }

    // the cell may be what a ByRef parameter is bound to, or hold an object: it is the element from there on.
    [TestMethod]
    public void AnElementGivenACell_IsThatCell()
    {
        var array = NewArray();
        Write(array, 1, 10);
        var cell = array.CellAt(1);

        Assert.AreSame(_made, cell, "the cell is not the one the array was told to make");
        Assert.IsFalse(array.TryWriteVariantAt(1, VBLongType.TypeInfo, 11));
        Assert.IsNull(Read(array, 1));
        Assert.AreSame(cell, array.CellAt(1));
        Assert.AreEqual(10, Held(array, 1).RuntimeValue.BoxedValue);
    }

    [TestMethod]
    public void ACopy_HoldsTheValues_AndSharesNoElement()
    {
        var array = NewArray();
        Write(array, 0, 1);
        Write(array, 1, 2);
        _ = array.CellAt(1);

        var copy = array.DataCopy();
        Write(array, 0, 100);
        ((IKnowledgeBinding)array.CellAt(1)!).Store(new VBRuntimeVariantValue(VBVarType.VBLong, new VBLongValue(200)), isKnown: true);

        Assert.AreEqual(1, Read(copy, 0));
        Assert.AreEqual(2, Held(copy, 1).RuntimeValue.BoxedValue);
        Write(copy, 2, 3);
        Assert.IsNull(Read(array, 2));
    }

    // a view given a cell of its own for an element reads that cell, and the other view what the array holds in place.
    [TestMethod]
    public void AViewGivenACellOfItsOwn_IsNotReadInPlaceThere()
    {
        var array = NewArray();
        Write(array, 0, 1);
        var view = array with { };
        Assert.IsTrue(view.TrySetElementAt(0, new ValueBindingHandle(new VBRuntimeVariantValue(VBVarType.VBLong, new VBLongValue(5)))));

        Assert.IsNull(Read(view, 0));
        Assert.IsFalse(view.TryWriteVariantAt(0, VBLongType.TypeInfo, 9));
        Assert.AreEqual(1, Read(array, 0));
        Assert.AreEqual(5, Held(view.DataCopy(), 0).RuntimeValue.BoxedValue);
        Assert.IsNull(Read(view.DataCopy(), 0));
    }

    [TestMethod]
    public void APreservedArray_KeepsTheValuesInItsBounds_AndTheCells()
    {
        var array = NewArray();
        Write(array, 0, 1);
        Write(array, 1, 2);
        Write(array, 4, 5);
        var cell = array.CellAt(1);

        var smaller = NewArray(2);
        Assert.IsTrue(smaller.TryPreserveFrom(array));
        Assert.AreEqual(1, Read(smaller, 0));
        Write(smaller, 0, 9);
        Assert.AreEqual(1, Read(array, 0));
        Assert.AreSame(cell, smaller.CellAt(1));

        var larger = NewArray(9);
        Assert.IsTrue(larger.TryPreserveFrom(array));
        Assert.AreEqual(5, Read(larger, 4));
        Assert.IsNull(Read(larger, 9));
    }

    // a macro's first write to such an array: 1, then 1.5. The element holds the type last written, not the first.
    [TestMethod]
    public void AnElementWrittenAnotherType_HoldsThatType()
    {
        var array = NewArray();
        Write(array, 0, 1);

        Assert.IsTrue(array.TryWriteVariantAt(0, VBDoubleType.TypeInfo, BitConverter.DoubleToInt64Bits(1.5)));
        Assert.IsTrue(array.TryReadVariantAt(0, out var type, out _));
        Assert.AreSame(VBDoubleType.TypeInfo, type);
        Assert.AreEqual(1.5, Held(array, 0).RuntimeValue.BoxedValue);
    }

    // each way an element and the one it is let can be held: in place, in a cell, or never assigned.
    [TestMethod]
    public void AnArrayLetAnother_HoldsWhatItHolds_WhereEachElementIsHeld()
    {
        var (array, source) = (NewArray(), NewArray());
        Write(array, 0, 1);
        Write(array, 1, 1);
        Write(array, 2, 1);
        Write(array, 3, 1);
        var bound = array.CellAt(3);
        Write(source, 0, 10);
        Write(source, 1, 11);
        _ = source.CellAt(1);
        Write(source, 3, 13);
        Write(source, 4, 14);

        Assert.IsTrue(array.TryLetFrom(source));

        Assert.AreEqual(13, ((VBRuntimeVariantValue)bound!.Value).WrappedValue.RuntimeValue.BoxedValue);
        Assert.IsInstanceOfType<VBEmptyValue>(Held(array, 2));
        CollectionAssert.AreEqual(new object[] { 10, 11, 13, 14 }, new[] { 0, 1, 3, 4 }.Select(index => Held(array, index).RuntimeValue.BoxedValue).ToArray());
    }

    // two arrays none of whose elements has a cell.
    [TestMethod]
    public void AnArrayLetAnother_WithNoCell_HoldsItsValuesInPlace()
    {
        var (array, source) = (NewArray(), NewArray());
        Write(array, 0, 1);
        Write(source, 1, 11);

        Assert.IsTrue(array.TryLetFrom(source));

        Assert.IsNull(Read(array, 0));
        Assert.AreEqual(11, Read(array, 1));
        Assert.IsEmpty(array.MadeCells);
    }

    [TestMethod]
    public void AnArrayReset_HoldsEmptyInEachElement()
    {
        var array = NewArray();
        Write(array, 0, 1);

        array.ResetElements();

        Assert.IsNull(Read(array, 0));
        Assert.IsInstanceOfType<VBEmptyValue>(Held(array, 0));
        Write(array, 1, 2);
        Assert.AreEqual(2, Read(array, 1));
    }

    // an element that may have been replaced is not known: it is no longer read in place. One written after that is.
    [TestMethod]
    public void AnElementForgotten_IsNotKnown_UntilItIsWritten()
    {
        var array = NewArray();
        Write(array, 0, 1);

        array.ForgetElements();
        Write(array, 1, 2);

        Assert.IsNull(Read(array, 0));
        Assert.IsFalse(((IKnowledgeBinding)array.CellAt(0)!).IsKnown);
        Assert.IsTrue(((IKnowledgeBinding)array.CellAt(1)!).IsKnown);
        Assert.IsFalse(((IKnowledgeBinding)array.CellAt(2)!).IsKnown);
        var kept = NewArray();
        Write(array, 3, 4);
        Assert.IsTrue(kept.TryPreserveFrom(array));
        Assert.AreEqual(4, Read(kept, 3));
    }

    // what is not a number, a Boolean or a Date of a type a Variant holds is held in a cell, and so is an element of an array of another type.
    [TestMethod]
    public void AnotherType_OrAnotherArray_IsNotHeldInPlace()
    {
        var array = NewArray();

        Assert.IsFalse(array.TryWriteVariantAt(0, VBStringType.TypeInfo, 0));
        Assert.IsFalse(array.TryWriteVariantAt(0, VBLongPtrType_x64.TypeInfo, 0));
        Assert.IsFalse(array.TryWriteVariantAt(5, VBLongType.TypeInfo, 0));
        Assert.IsFalse(array.TryWriteVariantAt(-1, VBLongType.TypeInfo, 0));
        Assert.IsFalse(array.TryReadVariantAt(5, out _, out _));
        Assert.IsFalse(new VBResizableArrayValue([(0, 1)], VBLongType.TypeInfo).TryWriteVariantAt(0, VBLongType.TypeInfo, 1));
        Assert.IsFalse(new VBResizableArrayValue([(0, 1)], VBStringType.TypeInfo).TryWriteVariantAt(0, VBLongType.TypeInfo, 1));
    }
}
