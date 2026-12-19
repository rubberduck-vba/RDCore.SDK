using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;
using System.Buffers.Binary;

namespace RDCore.Tests.Model.Values;

/// <summary>
/// A field of a fixed-width type of an element of an array of records that has no cell is read and written in the array's block, and no cell is made
/// (<see cref="VBArrayValue.TryGetRecordField"/>): the element is what the block holds, which the cell made of it later reads, and which copying, letting,
/// resetting and preserving the array copy and reset.
/// </summary>
[TestClass]
[TestCategory("RD-VBAL §2.5 Runtime Values")]
public sealed class VBArrayValueRecordFieldTests
{
    private static VBUserDefinedType Udt(string name, params (string Name, VBType Type)[] fields)
    {
        var uri = TestUri.TestModuleUserDefinedTypeUri(name);
        var symbol = new VBUserDefinedTypeMemberSymbol(uri, uri, name, ScopeKind.Module, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public);
        return new VBUserDefinedType(symbol, [.. fields.Select(field => Field(name, field.Name, field.Type))]);
    }

    private static VBUserDefinedTypeFieldSymbol Field(string typeName, string name, VBType type)
    {
        var uri = TestUri.TestUserDefinedTypeMemberUri(name, typeName);
        return new VBUserDefinedTypeFieldSymbol(uri, uri, name, type, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public);
    }

    // Type TItem: S As String, P As TPair (X As Long, Y As Long), N As Long: a reference slot, a nested record and a bytes field.
    private static readonly VBUserDefinedType Item
        = Udt("TItem", ("S", VBStringType.TypeInfo), ("P", Udt("TPair", ("X", VBLongType.TypeInfo), ("Y", VBLongType.TypeInfo))), ("N", VBLongType.TypeInfo));

    private const int S = 0;
    private const int P = 1;
    private const int N = 2;

    private static readonly RecordShape Shape = RecordShape.Of(Item);

    private static readonly int PlaceOfN = Shape.PlaceOf([N]);

    private static readonly int PlaceOfX = Shape.PlaceOf([P, 0]);

    private static VBUserDefinedTypeValue RecordAt(VBArrayValue array, int index)
        => ((VBRuntimeValue<VBRuntimeUserDefinedTypeValue>)array.CellAt(index)!.Value).StoredValue.UserDefinedType;

    private static object? Read(VBUserDefinedTypeValue record, int index) => record.FieldAt(index)!.RuntimeValue.BoxedValue;

    // N of the element at index written in place, which must be given.
    private static void WriteN(VBArrayValue array, int index, int value)
    {
        Assert.IsTrue(array.TryGetRecordField(index, PlaceOfN, RecordFieldEncoding.Int32, out var bytes), "the premise: the field is given");
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
    }

    private static int ReadN(VBArrayValue array, int index)
        => array.TryGetRecordField(index, PlaceOfN, RecordFieldEncoding.Int32, out var bytes) ? BinaryPrimitives.ReadInt32LittleEndian(bytes) : (int)Read(RecordAt(array, index), N)!;

    [TestMethod]
    public void AFieldOfAnElementWithNoCell_IsWrittenInTheBlock_WithNoCellMade_AndTheCellMadeLaterReadsIt()
    {
        // each element starts as a record whose String field is not empty: the cell made later starts it so, and keeps what was written in place.
        var array = new VBFixedSizeArrayValue([(0, 2)], Item, elementDefault: () =>
        {
            var start = new VBUserDefinedTypeValue(Item);
            Assert.IsTrue(start.TryLetFieldAt(S, new VBStringValue("start")));
            return start;
        });

        WriteN(array, 1, 7);
        Assert.IsTrue(array.TryGetRecordField(1, PlaceOfX, RecordFieldEncoding.Int32, out var x), "a field of a nested record, by its place");
        BinaryPrimitives.WriteInt32LittleEndian(x, 9);

        Assert.IsFalse(array.MadeCells.Any(), "no cell is made of an element whose field is written in place");
        var record = RecordAt(array, 1);
        Assert.AreEqual((7, 9, "start"), (Read(record, N), Read((VBUserDefinedTypeValue)record.StoredFieldAt(P)!, 0), Read(record, S)));
        Assert.AreEqual(0, Read(RecordAt(array, 2), N));
    }

    [TestMethod]
    public void AFieldIsNotGiven_OfAnElementWithACell_OfForgottenElements_OrOfWhatIsNotABytesFieldOfItsEncoding()
    {
        var array = new VBFixedSizeArrayValue([(0, 2)], Item);
        _ = array.CellAt(1);

        Assert.IsFalse(array.TryGetRecordField(1, PlaceOfN, RecordFieldEncoding.Int32, out var none), "an element with a cell: read in its cell");
        Assert.AreEqual(0, none.Length);
        Assert.IsTrue(array.TryGetRecordField(2, PlaceOfN, RecordFieldEncoding.Int32, out _), "another element has none");
        Assert.IsFalse(array.TryGetRecordField(2, PlaceOfN, RecordFieldEncoding.Int16, out _), "another encoding");
        Assert.IsFalse(array.TryGetRecordField(2, Shape.PlaceOf([S]), RecordFieldEncoding.Int32, out _), "a String field");
        Assert.IsFalse(array.TryGetRecordField(2, Shape.PlaceOf([P]), RecordFieldEncoding.Int32, out _), "a nested record");
        Assert.IsFalse(array.TryGetRecordField(3, PlaceOfN, RecordFieldEncoding.Int32, out _), "no element there");
        Assert.IsFalse(array.TryGetRecordField(-1, PlaceOfN, RecordFieldEncoding.Int32, out _), "no element there");
        Assert.IsFalse(new VBFixedSizeArrayValue([(0, 2)], VBLongType.TypeInfo).TryGetRecordField(0, 0, RecordFieldEncoding.Int32, out _), "not records");

        array.ForgetElements();
        Assert.IsFalse(array.TryGetRecordField(2, PlaceOfN, RecordFieldEncoding.Int32, out _), "the elements with no cell are not known");
    }

    [TestMethod]
    public void ACopyOfTheArray_CopiesAFieldWrittenInPlace_InABlockOfItsOwn()
    {
        var array = new VBFixedSizeArrayValue([(0, 2)], Item);
        WriteN(array, 1, 7);

        var copy = array.DataCopy();
        WriteN(array, 1, 8);

        Assert.AreEqual(7, ReadN(copy, 1));
        Assert.AreEqual(7, Read(RecordAt(copy, 1), N));
    }

    [TestMethod]
    public void TheArrayLetAnother_IsLetTheFieldsWrittenInPlace_InEitherOfThem()
    {
        var target = new VBFixedSizeArrayValue([(0, 2)], Item);
        var source = new VBFixedSizeArrayValue([(0, 2)], Item);
        WriteN(target, 0, 5);
        WriteN(source, 1, 7);

        Assert.IsTrue(target.TryLetFrom(source.DataCopy()));

        Assert.AreEqual((0, 7), (ReadN(target, 0), ReadN(target, 1)));
    }

    [TestMethod]
    public void TheArrayReset_ResetsAFieldWrittenInPlace()
    {
        var array = new VBFixedSizeArrayValue([(0, 2)], Item);
        WriteN(array, 1, 7);

        array.ResetElements();

        Assert.AreEqual(0, ReadN(array, 1));
        Assert.AreEqual(0, Read(RecordAt(array, 1), N));
    }

    [TestMethod]
    public void APreservedArray_KeepsTheFieldsWrittenInPlace()
    {
        var array = new VBResizableArrayValue([(1, 3)], Item);
        WriteN(array, 1, 7);

        var resized = new VBResizableArrayValue([(1, 5)], Item);
        Assert.IsTrue(resized.TryPreserveFrom(array));

        Assert.AreEqual((7, 0), (ReadN(resized, 1), ReadN(resized, 4)));
        Assert.AreEqual(7, Read(RecordAt(resized, 1), N));
    }
}
