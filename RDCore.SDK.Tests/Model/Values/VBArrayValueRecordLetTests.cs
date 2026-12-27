using NSubstitute;
using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;
using System.Buffers.Binary;

namespace RDCore.Tests.Model.Values;

/// <summary>
/// A whole record let into an element of an array of records, out of one, or from one element to another (<see cref="VBArrayValue.TryLetRecordAt(int,
/// VBUserDefinedTypeValue)"/>, <see cref="VBArrayValue.TryLetRecordAt(int, VBArrayValue, int)"/>, <see cref="VBUserDefinedTypeValue.TryLetFromElement"/>)
/// is a copy of it (MS-VBAL §5.5.1.2.8) written where the target is (§5.4.3.8), with no cell made of an element of a record of bytes alone; and the record of
/// an element, given with no cell made (<see cref="VBArrayValue.TryGetRecordAt"/>), is the element.
/// </summary>
[TestClass]
[TestCategory("RD-VBAL §2.5 Runtime Values")]
public sealed class VBArrayValueRecordLetTests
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

    // Type TLine: Quantity As Long, Price As Double, At As TSpot (X As Long, Y As Double): a record of bytes alone, one nested.
    private static readonly VBUserDefinedType Line = Udt("TLine", ("Quantity", VBLongType.TypeInfo), ("Price", VBDoubleType.TypeInfo),
        ("At", Udt("TSpot", ("X", VBLongType.TypeInfo), ("Y", VBDoubleType.TypeInfo))));

    private static readonly RecordShape LineShape = RecordShape.Of(Line);

    private static readonly int Quantity = LineShape.PlaceOf([0]);

    private static readonly int Price = LineShape.PlaceOf([1]);

    private static readonly int X = LineShape.PlaceOf([2, 0]);

    private static readonly int Y = LineShape.PlaceOf([2, 1]);

    private static VBFixedSizeArrayValue Lines() => new([(1, 3)], Line);

    private static VBUserDefinedTypeValue NewLine(int quantity, double price, int x, double y)
    {
        var line = new VBUserDefinedTypeValue(Line);
        Write(line, quantity, price, x, y);
        return line;
    }

    private static void Write(VBUserDefinedTypeValue line, int quantity, double price, int x, double y)
    {
        Assert.IsTrue(line.TryWriteBytesField(Quantity, RecordFieldEncoding.Int32, quantity, 0));
        Assert.IsTrue(line.TryWriteBytesField(Price, RecordFieldEncoding.Double, 0, price));
        Assert.IsTrue(line.TryWriteBytesField(X, RecordFieldEncoding.Int32, x, 0));
        Assert.IsTrue(line.TryWriteBytesField(Y, RecordFieldEncoding.Double, 0, y));
    }

    private static (long, double, long, double) Read(VBUserDefinedTypeValue line)
    {
        Assert.IsTrue(line.TryReadBytesField(Quantity, RecordFieldEncoding.Int32, out var quantity, out _));
        Assert.IsTrue(line.TryReadBytesField(Price, RecordFieldEncoding.Double, out _, out var price));
        Assert.IsTrue(line.TryReadBytesField(X, RecordFieldEncoding.Int32, out var x, out _));
        Assert.IsTrue(line.TryReadBytesField(Y, RecordFieldEncoding.Double, out _, out var y));
        return (quantity, price, x, y);
    }

    // the field at a place of the element with no cell, read in place: given only while the element has no cell and the field is known.
    private static (long, double, long, double) ReadInPlace(VBArrayValue array, int index)
    {
        Assert.IsTrue(array.TryGetRecordField(index, Quantity, RecordFieldEncoding.Int32, out var quantity), "the field stays in place");
        Assert.IsTrue(array.TryGetRecordField(index, Price, RecordFieldEncoding.Double, out var price));
        Assert.IsTrue(array.TryGetRecordField(index, X, RecordFieldEncoding.Int32, out var x));
        Assert.IsTrue(array.TryGetRecordField(index, Y, RecordFieldEncoding.Double, out var y));
        return (BinaryPrimitives.ReadInt32LittleEndian(quantity), BinaryPrimitives.ReadDoubleLittleEndian(price), BinaryPrimitives.ReadInt32LittleEndian(x),
            BinaryPrimitives.ReadDoubleLittleEndian(y));
    }

    private static VBUserDefinedTypeValue CellRecordAt(VBArrayValue array, int index)
        => ((VBRuntimeValue<VBRuntimeUserDefinedTypeValue>)array.CellAt(index)!.Value).StoredValue.UserDefinedType;

    // Lines(1) = Line, Copies(2) = Lines(1), Other = Copies(2): each a copy, independent of its source once it is rewritten, and no cell made of an element.
    [TestMethod]
    public void ARecordOfBytesAlone_LetIntoAndOutOfElements_IsACopy_AndMakesNoCellOfAnElement()
    {
        var lines = Lines();
        var copies = Lines();
        var line = NewLine(7, 0.25, 3, 1.5);
        var other = new VBUserDefinedTypeValue(Line);

        Assert.IsTrue(lines.TryLetRecordAt(0, line));
        Assert.IsTrue(copies.TryLetRecordAt(1, lines, 0));
        Assert.IsTrue(other.TryLetFromElement(copies, 1));

        Assert.IsFalse(lines.MadeCells.Any() || copies.MadeCells.Any(), "no cell is made of an element");
        Assert.AreEqual((7L, 0.25, 3L, 1.5), ReadInPlace(lines, 0));
        Assert.AreEqual((7L, 0.25, 3L, 1.5), ReadInPlace(copies, 1));
        Assert.AreEqual((7L, 0.25, 3L, 1.5), Read(other));
        Assert.AreEqual((0L, 0.0, 0L, 0.0), ReadInPlace(copies, 0), "another element is not written");

        Write(line, 70, 2.5, 30, 15);
        Assert.IsTrue(copies.TryLetRecordAt(1, line));
        Assert.AreEqual((7L, 0.25, 3L, 1.5), ReadInPlace(lines, 0), "an element is a copy of the record, not the record");
        Assert.AreEqual((7L, 0.25, 3L, 1.5), Read(other), "a record is a copy of the element, not the element");
        Assert.IsTrue(lines.TryLetRecordAt(0, copies, 1));
        Write(line, 1, 1, 1, 1);
        Assert.IsTrue(copies.TryLetRecordAt(1, line));
        Assert.AreEqual((70L, 2.5, 30L, 15.0), ReadInPlace(lines, 0), "an element is a copy of the other element, not the element");

        // the cell made of an element afterwards reads what was let in place.
        Assert.AreEqual((70L, 2.5, 30L, 15.0), Read(CellRecordAt(lines, 0)));
    }

    // a field not known is copied not known, and a known one known, in either direction, at the first element and past it.
    [TestMethod]
    [DataRow(0, DisplayName = "the first element")]
    [DataRow(2, DisplayName = "an element past the first")]
    public void WhetherEachFieldIsKnown_IsCopiedWithIt(int index)
    {
        var lines = Lines();
        var line = NewLine(7, 0.25, 3, 1.5);
        Assert.IsTrue(line.TryLetFieldAt(1, new VBDoubleValue(0.5).AsIndeterminate()));

        Assert.IsTrue(lines.TryLetRecordAt(index, line));

        Assert.IsFalse(lines.TryGetRecordField(index, Price, RecordFieldEncoding.Double, out _), "the field is not known: not read in place");
        Assert.IsTrue(lines.TryGetRecordField(index, Quantity, RecordFieldEncoding.Int32, out _), "the others are");
        var back = NewLine(1, 1, 1, 1);
        Assert.IsTrue(back.TryLetFromElement(lines, index));
        Assert.IsTrue(back.FieldAt(1)!.IsIndeterminate);
        Assert.IsFalse(back.FieldAt(0)!.IsIndeterminate);

        Assert.IsTrue(lines.TryLetRecordAt(index, NewLine(2, 2, 2, 2)));
        Assert.IsTrue(lines.TryGetRecordField(index, Price, RecordFieldEncoding.Double, out _), "a known field let over it is known again");
    }

    // the same for a field of the record inside the record, the outer record's own fields all known.
    [TestMethod]
    public void AFieldNotKnownOfANestedRecord_IsCopiedNotKnown()
    {
        var lines = Lines();
        var line = NewLine(7, 0.25, 3, 1.5);
        Assert.IsTrue(((VBUserDefinedTypeValue)line.FieldAt(2)!).TryLetFieldAt(0, new VBLongValue(4).AsIndeterminate()));

        Assert.IsTrue(lines.TryLetRecordAt(1, line));

        Assert.IsFalse(lines.TryGetRecordField(1, X, RecordFieldEncoding.Int32, out _), "At.X is not known: not read in place");
        Assert.IsTrue(lines.TryGetRecordField(1, Y, RecordFieldEncoding.Double, out _), "At.Y is");
        var back = NewLine(1, 1, 1, 1);
        Assert.IsTrue(back.TryLetFromElement(lines, 1));
        Assert.IsTrue(((VBUserDefinedTypeValue)back.FieldAt(2)!).FieldAt(0)!.IsIndeterminate);

        Assert.IsTrue(lines.TryLetRecordAt(1, NewLine(2, 2, 2, 2)));
        Assert.IsTrue(lines.TryGetRecordField(1, X, RecordFieldEncoding.Int32, out _), "a known field let over it is known again");
    }

    // an element let from an element at another index of another array takes the knowledge of each field of its source, as a record let field by field
    // from the same record does, and its neighbours keep theirs.
    [TestMethod]
    public void WhetherEachFieldIsKnown_IsCopiedBetweenElementsAtOtherIndices()
    {
        var lines = Lines();
        var copies = Lines();
        var line = NewLine(7, 0.25, 3, 1.5);
        Assert.IsTrue(line.TryLetFieldAt(1, new VBDoubleValue(0.5).AsIndeterminate()));
        var byFields = NewLine(1, 1, 1, 1);
        Assert.IsTrue(byFields.TryLetFrom(line));
        var expected = new[] { !byFields.FieldAt(0)!.IsIndeterminate, !byFields.FieldAt(1)!.IsIndeterminate };
        Assert.IsFalse(expected[1], "the premise: the field-by-field let copies the Price not known");
        Assert.IsTrue(expected[0], "the premise: and the Quantity known");

        Assert.IsTrue(lines.TryLetRecordAt(2, line));
        Assert.IsTrue(copies.TryLetRecordAt(1, lines, 2));

        Assert.AreEqual(expected[1], lines.TryGetRecordField(2, Price, RecordFieldEncoding.Double, out _), "lines(2).Price");
        Assert.AreEqual(expected[0], lines.TryGetRecordField(2, Quantity, RecordFieldEncoding.Int32, out _), "lines(2).Quantity");
        Assert.AreEqual(expected[1], copies.TryGetRecordField(1, Price, RecordFieldEncoding.Double, out _), "copies(1).Price");
        Assert.AreEqual(expected[0], copies.TryGetRecordField(1, Quantity, RecordFieldEncoding.Int32, out _), "copies(1).Quantity");
        Assert.IsTrue(copies.TryGetRecordField(1, Quantity, RecordFieldEncoding.Int32, out var quantity) && BinaryPrimitives.ReadInt32LittleEndian(quantity) == 7, "copies(1).Quantity is 7");
        foreach (var (array, index) in new[] { (lines, 0), (lines, 1), (copies, 0), (copies, 2) })
        {
            foreach (var (place, encoding) in new[] { (Quantity, RecordFieldEncoding.Int32), (Price, RecordFieldEncoding.Double), (X, RecordFieldEncoding.Int32), (Y, RecordFieldEncoding.Double) })
            {
                Assert.IsTrue(array.TryGetRecordField(index, place, encoding, out _), $"{(ReferenceEquals(array, lines) ? "lines" : "copies")}({index}) place {place} keeps its knowledge");
            }
        }

        var back = NewLine(1, 1, 1, 1);
        Assert.IsTrue(back.TryLetFromElement(copies, 1));
        Assert.AreEqual(!expected[1], back.FieldAt(1)!.IsIndeterminate, "back.Price");
        Assert.AreEqual(!expected[0], back.FieldAt(0)!.IsIndeterminate, "back.Quantity");
        Assert.AreEqual(7, back.FieldAt(0)!.RuntimeValue.BoxedValue);
        Assert.IsFalse(lines.MadeCells.Any() || copies.MadeCells.Any(), "no cell is made of an element");
    }

    // an element with a cell is written where the record its cell holds is, which a ByRef parameter given the element or a field is bound to.
    [TestMethod]
    public void AnElementWithACell_IsWrittenAndReadWhereItsCellsRecordIs()
    {
        var lines = Lines();
        var held = CellRecordAt(lines, 0);
        var quantity = held.StoredFieldAt(0)!;
        Assert.AreEqual(0, quantity.RuntimeValue.BoxedValue, "the premise: the field's cell read the element before the let");

        Assert.IsTrue(lines.TryLetRecordAt(0, NewLine(7, 0.25, 3, 1.5)));

        Assert.AreEqual(7, quantity.RuntimeValue.BoxedValue, "the field's cell reads the copy");
        Assert.AreEqual((7L, 0.25, 3L, 1.5), Read(held));
        var other = new VBUserDefinedTypeValue(Line);
        Assert.IsTrue(other.TryLetFromElement(lines, 0));
        Assert.AreEqual((7L, 0.25, 3L, 1.5), Read(other));
    }

    // MS-VBA lets the record whatever its fields are: each kind is copied, and shares nothing with its source. A record with reference fields fills them
    // when its cell is made, so its elements are let through their cells.
    [TestMethod]
    public void ARecordOfEveryFieldKind_LetIntoAndOutOfElements_IsACopyOfEachField()
    {
        var price = Udt("TPrice", ("Amount", VBDoubleType.TypeInfo), ("Currency", VBStringType.TypeInfo));
        var item = Udt("TItem", ("Quantity", VBLongType.TypeInfo), ("Discount", VBDoubleType.TypeInfo), ("Name", VBStringType.TypeInfo),
            ("Note", VBVariantType.TypeInfo), ("Price", price), ("Items", new VBFixedSizeArrayType(VBLongType.TypeInfo)), ("Owner", VBObjectType.TypeInfo));
        var defaults = ThreeElementsPerArray();
        var items = new VBFixedSizeArrayValue([(1, 3)], item, elementDefault: () => new VBUserDefinedTypeValue(item, defaults));
        var copies = new VBFixedSizeArrayValue([(1, 3)], item, elementDefault: () => new VBUserDefinedTypeValue(item, defaults));
        var source = new VBUserDefinedTypeValue(item, defaults);
        var target = new VBUserDefinedTypeValue(item, defaults);
        var owner = new VBObjectValue(new VBRuntimeObjectId());
        Fill(source, 7, 0.25, "bolt", 9, 1.5, "CAD", 5, owner);

        Assert.IsTrue(items.TryLetRecordAt(0, source));
        Assert.IsTrue(copies.TryLetRecordAt(2, items, 0));
        Assert.IsTrue(target.TryLetFromElement(copies, 2));

        Fill(source, 70, 2.5, "nut", 90, 15, "EUR", 50, new VBObjectValue(new VBRuntimeObjectId()));
        AssertHolds(CellRecordAt(items, 0), 7, 0.25, "bolt", 9, 1.5, "CAD", 5, owner);
        Assert.IsTrue(items.TryLetRecordAt(0, source));
        AssertHolds(CellRecordAt(copies, 2), 7, 0.25, "bolt", 9, 1.5, "CAD", 5, owner);
        Fill(CellRecordAt(copies, 2), 71, 2.5, "nut", 91, 15, "EUR", 51, new VBObjectValue(new VBRuntimeObjectId()));
        AssertHolds(target, 7, 0.25, "bolt", 9, 1.5, "CAD", 5, owner);
    }

    private static IVariableDefaults ThreeElementsPerArray()
    {
        var defaults = Substitute.For<IVariableDefaults>();
        defaults.DefaultValueOf(Arg.Any<Symbol>()).Returns(call => ((ITypedSymbol)call.Arg<Symbol>()).ResolvedType switch
        {
            VBFixedSizeArrayType array => new VBFixedSizeArrayValue([(0, 2)], array.ItemType),
            VBUserDefinedType nested => new VBUserDefinedTypeValue(nested, defaults),
            var type => type.DefaultValue,
        });
        return defaults;
    }

    private static void Fill(
        VBUserDefinedTypeValue record, int quantity, double discount, string name, int note, double amount, string currency, int item, VBObjectValue owner)
    {
        Assert.IsTrue(record.TryLetFieldAt(0, new VBLongValue(quantity)));
        Assert.IsTrue(record.TryLetFieldAt(1, new VBDoubleValue(discount)));
        Assert.IsTrue(record.TryLetFieldAt(2, new VBStringValue(name)));
        Assert.IsTrue(record.TryLetFieldAt(3, new VBVariantValue(new VBLongValue(note))));
        var price = (VBUserDefinedTypeValue)record.StoredFieldAt(4)!;
        Assert.IsTrue(price.TryLetFieldAt(0, new VBDoubleValue(amount)));
        Assert.IsTrue(price.TryLetFieldAt(1, new VBStringValue(currency)));
        Assert.IsTrue(((VBArrayValue)record.StoredFieldAt(5)!).TryWriteElementAt(0, RecordFieldEncoding.Int32, item, 0));
        Assert.IsTrue(record.TryLetFieldAt(6, owner));
    }

    private static void AssertHolds(
        VBUserDefinedTypeValue record, int quantity, double discount, string name, int note, double amount, string currency, int item, VBObjectValue owner)
    {
        var price = (VBUserDefinedTypeValue)record.StoredFieldAt(4)!;
        Assert.AreEqual(new VBLongValue(quantity).RuntimeValue, record.FieldAt(0)!.RuntimeValue);
        Assert.AreEqual(new VBDoubleValue(discount).RuntimeValue, record.FieldAt(1)!.RuntimeValue);
        Assert.AreEqual(name, record.FieldAt(2)!.RuntimeValue.BoxedValue);
        Assert.AreEqual(new VBLongValue(note).RuntimeValue, ((VBVariantValue)record.StoredFieldAt(3)!).TypedValue.RuntimeValue);
        Assert.AreEqual(new VBDoubleValue(amount).RuntimeValue, price.FieldAt(0)!.RuntimeValue);
        Assert.AreEqual(currency, price.FieldAt(1)!.RuntimeValue.BoxedValue);
        Assert.IsTrue(((VBArrayValue)record.StoredFieldAt(5)!).TryReadElementAt(0, RecordFieldEncoding.Int32, out var element, out _));
        Assert.AreEqual(item, element);
        Assert.AreEqual(owner.Value, ((VBObjectValue)record.FieldAt(6)!).Value);
    }

    // an element that is not known (ForgetElements) is not let or read in place, and nothing is made of it: the caller reads it in its cell, which says so.
    [TestMethod]
    public void AnElementNotKnown_IsNotLetOrGiven_AndItsCellSaysItIsNotKnown()
    {
        var lines = Lines();
        _ = lines.CellAt(2);
        lines.ForgetElements();
        var line = NewLine(7, 0.25, 3, 1.5);

        Assert.IsFalse(lines.TryLetRecordAt(0, line), "an element with no cell");
        Assert.IsFalse(line.TryLetFromElement(lines, 0));
        Assert.IsFalse(Lines().TryLetRecordAt(0, lines, 0));
        Assert.IsFalse(lines.TryGetRecordAt(0, out _));
        Assert.AreEqual(2, lines.MadeCells.Single().FlatIndex, "nothing is made of an element not known");
        Assert.IsFalse(lines.TryLetRecordAt(2, line), "an element whose cell is not known");
        Assert.IsFalse(lines.TryGetRecordAt(2, out _));

        Assert.AreEqual((7L, 0.25, 3L, 1.5), Read(line), "nothing is written");
        Assert.IsFalse(((IKnowledgeBinding)lines.CellAt(0)!).IsKnown, "the element read in its cell is not known");
    }

    // an array whose elements start as records of another shape (a type of the same symbol with another members array: one edited) holds each in a record
    // of its own once made, not in the block: no element of it is let or given in the block.
    [TestMethod]
    public void AnElementThatStartsAsARecordOfAnotherShape_IsNotLetOrGivenInTheBlock()
    {
        // a type of its own: the shapes are cached by symbol, which other tests running at the same time read.
        var declared = Udt("TDeclared", ("N", VBLongType.TypeInfo), ("D", VBDoubleType.TypeInfo));
        var edited = new VBUserDefinedType(declared.Symbol, [.. declared.Members]);
        var lines = new VBFixedSizeArrayValue([(1, 3)], declared, elementDefault: () => new VBUserDefinedTypeValue(edited));
        var line = new VBUserDefinedTypeValue(declared);
        Assert.IsTrue(line.TryWriteBytesField(0, RecordFieldEncoding.Int32, 7, 0));
        Assert.AreNotSame(line.Shape, RecordShape.Of(edited), "the premise: another members array is another shape");

        Assert.IsFalse(lines.TryGetRecordAt(1, out _));
        Assert.IsFalse(line.TryLetFromElement(lines, 2));
        Assert.IsFalse(lines.TryLetRecordAt(0, line));

        Assert.AreEqual(7, line.FieldAt(0)!.RuntimeValue.BoxedValue, "nothing is written");
    }

    [TestMethod]
    public void ARecordOfAnotherShape_AnArrayOfAnotherKind_NoElement_OrASourceNotKnown_IsNotLet()
    {
        var lines = Lines();
        var spot = Udt("TSpot2", ("X", VBLongType.TypeInfo), ("Y", VBDoubleType.TypeInfo));
        var spots = new VBFixedSizeArrayValue([(1, 3)], spot);
        var longs = new VBFixedSizeArrayValue([(1, 3)], VBLongType.TypeInfo);
        var line = NewLine(7, 0.25, 3, 1.5);

        Assert.IsFalse(lines.TryLetRecordAt(0, new VBUserDefinedTypeValue(spot)), "a record of another type");
        Assert.IsFalse(lines.TryLetRecordAt(0, spots, 0), "an element of another type");
        Assert.IsFalse(line.TryLetFromElement(spots, 0));
        Assert.IsFalse(longs.TryLetRecordAt(0, line), "not an array of records");
        Assert.IsFalse(longs.TryLetRecordAt(0, lines, 0));
        Assert.IsFalse(line.TryLetFromElement(longs, 0));
        Assert.IsFalse(lines.TryLetRecordAt(3, line), "no element there");
        Assert.IsFalse(lines.TryLetRecordAt(-1, line));
        Assert.IsFalse(line.TryLetFromElement(lines, 3));
        Assert.IsFalse(lines.TryLetRecordAt(0, lines, 3));
        Assert.IsFalse(lines.TryLetRecordAt(0, (VBUserDefinedTypeValue)line.AsIndeterminate()), "a record not known");
        Assert.IsFalse(line.TryLetFromElement((VBArrayValue)lines.AsIndeterminate(), 0), "an array not known");

        Assert.AreEqual((7L, 0.25, 3L, 1.5), Read(line), "nothing is written");
        Assert.AreEqual((0L, 0.0, 0L, 0.0), ReadInPlace(lines, 0));
    }

    // the record of an element with no cell, given as a view of the block: written in it, it is the element, which its cell made later reads.
    [TestMethod]
    public void TheRecordOfAnElementWithNoCell_IsTheElement_AndNoCellIsMade()
    {
        var lines = Lines();

        Assert.IsTrue(lines.TryGetRecordAt(1, out var record));
        Write(record, 7, 0.25, 3, 1.5);
        Assert.IsTrue(((VBUserDefinedTypeValue)record.StoredFieldAt(2)!).TryLetFieldAt(0, new VBLongValue(4)), "a field of the nested record");

        Assert.IsFalse(lines.MadeCells.Any(), "no cell is made of the element");
        Assert.IsTrue(lines.TryGetRecordAt(1, out var again));
        Assert.AreEqual((7L, 0.25, 4L, 1.5), Read(again));
        Assert.AreEqual((7L, 0.25, 4L, 1.5), Read(CellRecordAt(lines, 1)), "the cell made later reads it");
        Assert.AreEqual((0L, 0.0, 0L, 0.0), Read(CellRecordAt(lines, 0)), "another element is not written");
    }

    [TestMethod]
    public void TheRecordOfAnElementWithACell_IsTheRecordItsCellHolds()
    {
        var lines = Lines();
        var held = CellRecordAt(lines, 1);

        Assert.IsTrue(lines.TryGetRecordAt(1, out var record));

        Assert.AreSame(held, record);
    }

    // a record with reference fields fills them when its cell is made: a view of one with no cell would have none, so none is given.
    [TestMethod]
    public void TheRecordOfAnElementWithNoCell_WithAReferenceField_IsNotGiven()
    {
        var named = Udt("TNamed", ("Quantity", VBLongType.TypeInfo), ("Name", VBStringType.TypeInfo));
        var array = new VBFixedSizeArrayValue([(1, 3)], named);

        Assert.IsFalse(array.TryGetRecordAt(0, out var none));
        Assert.IsNull(none);
        Assert.IsFalse(array.MadeCells.Any(), "nothing is made");
        Assert.IsFalse(Lines().TryGetRecordAt(3, out _), "no element there");
        Assert.IsFalse(new VBFixedSizeArrayValue([(1, 3)], VBLongType.TypeInfo).TryGetRecordAt(0, out _), "not an array of records");
    }

    // a ReDim Preserve makes another array (MS-VBAL §5.4.3.3): the record given of an element of the one before is not an element of it.
    [TestMethod]
    public void TheRecordOfAnElement_IsNotAnElementOfTheArrayAReDimPreserveMakes()
    {
        var lines = new VBResizableArrayValue([(1, 2)], Line);
        Assert.IsTrue(lines.TryGetRecordAt(0, out var record));
        Write(record, 7, 0.25, 3, 1.5);

        var resized = new VBResizableArrayValue([(1, 3)], Line);
        Assert.IsTrue(resized.TryPreserveFrom(lines));
        Write(record, 70, 2.5, 30, 15);

        Assert.AreEqual((7L, 0.25, 3L, 1.5), ReadInPlace(resized, 0), "the array made keeps what was there, and no write since");
    }

    // the binding of an element with no cell (RecordElementAt): one object, the view of the element, which is its own binding and its own record; no cell
    // is made.
    [TestMethod]
    public void TheBindingOfAnElementWithNoCell_IsTheElementItself_OneObject()
    {
        var lines = Lines();

        var binding = lines.RecordElementAt(1)!;
        Write(binding.Record, 7, 0.25, 3, 1.5);

        Assert.AreSame(lines, binding.Array);
        Assert.AreEqual(1, binding.FlatIndex);
        Assert.AreSame<object>(binding, binding.Record, "the binding is the record");
        Assert.AreSame<object>(binding, binding.Record.Handle, "the record is bound to itself");
        Assert.IsFalse(lines.MadeCells.Any(), "no cell is made of the element");
        Assert.AreEqual((7L, 0.25, 3L, 1.5), ReadInPlace(lines, 1));
        Assert.AreEqual((0L, 0.0, 0L, 0.0), ReadInPlace(lines, 0), "another element is not written");
    }

    // what a call that gives an element to a ByRef parameter allocates: one object, not a binding and a view (two, about 120 bytes).
    [TestMethod]
    public void TheBindingOfAnElementWithNoCell_AllocatesOneObjectPerCall()
    {
        const int calls = 1000;
        var lines = new VBFixedSizeArrayValue([(1, calls)], Line);
        GC.KeepAlive(lines.RecordElementAt(0));

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < calls; index++)
        {
            GC.KeepAlive(lines.RecordElementAt(index));
        }

        var perCall = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)calls;
        Assert.IsTrue(perCall <= 96, $"{perCall} bytes a call");
    }

    [TestMethod]
    public void TheValueOfTheBinding_IsItsRecordBoxed_TheSameObjectAtEachRead()
    {
        var binding = Lines().RecordElementAt(0)!;

        var value = binding.GetValue(Substitute.For<IRuntimeSymbolResolver>());

        Assert.AreSame(binding.Record, ((VBRuntimeValue<VBRuntimeUserDefinedTypeValue>)value).StoredValue.UserDefinedType);
        Assert.AreSame(value, binding.Value);
    }

    // the record is its own handle: printing it prints neither, or it would print itself forever.
    [TestMethod]
    public void TheBindingOfAnElementWithNoCell_PrintsItsIndex()
    {
        var binding = Lines().RecordElementAt(1)!;

        StringAssert.Contains(binding.ToString(), "FlatIndex = 1");
    }

    // a record with reference fields has none in a view: its binding holds the record its cell holds, made then.
    [TestMethod]
    public void TheBindingOfAnElementWithAReferenceField_HoldsTheRecordItsCellHolds()
    {
        var named = Udt("TNamedBound", ("Quantity", VBLongType.TypeInfo), ("Name", VBStringType.TypeInfo));
        var array = new VBFixedSizeArrayValue([(1, 3)], named);

        var binding = array.RecordElementAt(2)!;

        Assert.IsInstanceOfType<RecordElementBinding>(binding);
        Assert.AreSame(CellRecordAt(array, 2), binding.Record);
        Assert.AreEqual(2, binding.FlatIndex);
    }

    // an element with a cell already made is the record its cell holds, not a view beside it.
    [TestMethod]
    public void TheBindingOfAnElementWithACell_HoldsTheRecordItsCellHolds()
    {
        var lines = Lines();
        var record = CellRecordAt(lines, 1);

        var binding = lines.RecordElementAt(1)!;

        Assert.IsInstanceOfType<RecordElementBinding>(binding);
        Assert.AreSame(record, binding.Record);
    }

    // a record let to the binding (MS-VBAL §5.4.3.8) is a copy written in the element, where it is.
    [TestMethod]
    public void ARecordLetToTheBinding_IsWrittenInTheElement()
    {
        var lines = Lines();
        var binding = lines.RecordElementAt(1)!;
        var record = binding.Record;

        binding.SetValue(Substitute.For<IRuntimeSymbolResolver>(),
            new VBRuntimeValue<VBRuntimeUserDefinedTypeValue>(new VBRuntimeUserDefinedTypeValue(NewLine(7, 0.25, 3, 1.5))));

        Assert.AreEqual((7L, 0.25, 3L, 1.5), ReadInPlace(lines, 1));
        Assert.AreSame(record, binding.Record, "the element is still the record");
    }

    [TestMethod]
    public void NoElement_OrNoArrayOfRecords_HasNoBinding()
    {
        Assert.IsNull(Lines().RecordElementAt(3), "no element there");
        Assert.IsNull(Lines().RecordElementAt(-1));
        Assert.IsNull(new VBFixedSizeArrayValue([(1, 3)], VBLongType.TypeInfo).RecordElementAt(0), "not an array of records");
    }
}
