using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;

namespace RDCore.Tests.Model.Values;

/// <summary>
/// The bytes of a record are laid out as MS-VBA lays the record out in memory on 64-bit (<strong>MS-VBAL §2.1</strong> leaves the padding to the
/// implementation): a field on its own width, a nested record on its own alignment, the end padded to the record's alignment, so that the elements of an
/// array of records are as far apart as MS-VBA's. <see cref="RecordShape.IsLaidOutAs"/> says when the bytes are the record's memory image.
/// </summary>
/// <remarks>
/// The expected values are MS-VBA's, observed in 64-bit Excel: the rows marked "Excel" are RDCore's <c>VarPtrAlignmentTests</c> rows (<c>VarPtr</c> of a field
/// minus <c>VarPtr</c> of the record, <c>LenB</c>, and the distance between elements); the rows marked "Excel oracle" are the cases of the record-layout
/// oracle run in 64-bit Excel on 2026-12-19 (<c>VarPtr</c> differences, <c>LenB</c> and <c>Len</c>), every one observed as expected.
/// </remarks>
[TestClass]
[TestCategory("RD-VBAL §2.5 Runtime Values")]
public sealed class RecordShapeLayoutTests
{
    private static int s_types;

    // a type of its own symbol each time, so that no shape is shared between rows.
    private static VBUserDefinedType Udt(params VBType[] fields)
    {
        var name = $"T{Interlocked.Increment(ref s_types)}";
        var uri = TestUri.TestModuleUserDefinedTypeUri(name);
        var symbol = new VBUserDefinedTypeMemberSymbol(uri, uri, name, ScopeKind.Module, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public);
        return new VBUserDefinedType(symbol, [.. fields.Select((type, at) =>
        {
            var fieldUri = TestUri.TestUserDefinedTypeMemberUri($"F{at}", name);
            return new VBUserDefinedTypeFieldSymbol(fieldUri, fieldUri, $"F{at}", type, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public);
        })]);
    }

    private static readonly VBType Byte = VBByteType.TypeInfo;
    private static readonly VBType Integer = VBIntegerType.TypeInfo;
    private static readonly VBType Long = VBLongType.TypeInfo;
    private static readonly VBType Double = VBDoubleType.TypeInfo;
    private static readonly VBType Currency = VBCurrencyType.TypeInfo;

    private static VBUserDefinedType Case(string id) => id switch
    {
        // Excel: TBN, a Byte then a record of a Byte and a Long: Inner at 4, Inner.L at 8, LenB 12.
        "N1" => Udt(Byte, Udt(Byte, Long)),
        // Excel oracle record-layout 2026-12-19, N2: a Byte then a record of a Double: at 8, 16 in all.
        "N2" => Udt(Byte, Udt(Double)),
        // Excel oracle record-layout 2026-12-19, N3: a Byte then a record of an Integer: at 2, 4 in all.
        "N3" => Udt(Byte, Udt(Integer)),
        // Excel oracle record-layout 2026-12-19, N4: a Byte then a record of a Byte: at 1, 2 in all.
        "N4" => Udt(Byte, Udt(Byte)),
        // Excel oracle record-layout 2026-12-19, E1: a Long and an Integer: 8 in all, the last 2 padding (Excel TIB, an Integer and a Byte, is 4 apart in an array).
        "E1" => Udt(Long, Integer),
        // Excel oracle record-layout 2026-12-19, E2: a Byte, a Double and a Byte: 0, 8, 16, 24 in all (Excel TBCB, the same with a Currency: B2 at 16, LenB 24).
        "E2" => Udt(Byte, Double, Byte),
        // Excel TBCB: a Byte, a Currency and a Byte.
        "TBCB" => Udt(Byte, Currency, Byte),
        // Excel oracle record-layout 2026-12-19, E3: a Long then a record of a Long and an Integer, at the end: at 4, 12 in all.
        "E3" => Udt(Long, Udt(Long, Integer)),
        // Excel TBD: a Byte and a Double, 16 apart in an array.
        "TBD" => Udt(Byte, Double),
        // Excel TIB: an Integer and a Byte, 4 apart in an array.
        "TIB" => Udt(Integer, Byte),
        // Excel T3B: three Bytes, 3 apart in an array.
        "T3B" => Udt(Byte, Byte, Byte),
        // no field held as bytes: no bytes.
        "Empty" => Udt(),
        _ => throw new ArgumentOutOfRangeException(nameof(id)),
    };

    // each field's offset, a nested record's fields after it in braces; the record's bytes; its alignment.
    [TestMethod]
    [DataRow("N1", "0,4{0,4}", 12, 4, DisplayName = "Excel: Byte, then a record of a Byte and a Long")]
    [DataRow("N2", "0,8{0}", 16, 8, DisplayName = "Excel oracleN2: Byte, then a record of a Double")]
    [DataRow("N3", "0,2{0}", 4, 2, DisplayName = "Excel oracleN3: Byte, then a record of an Integer")]
    [DataRow("N4", "0,1{0}", 2, 1, DisplayName = "Excel oracleN4: Byte, then a record of a Byte")]
    [DataRow("E1", "0,4", 8, 4, DisplayName = "Excel oracleE1: Long and Integer, padded at the end")]
    [DataRow("E2", "0,8,16", 24, 8, DisplayName = "Excel oracleE2: Byte, Double and Byte, padded at the end")]
    [DataRow("TBCB", "0,8,16", 24, 8, DisplayName = "Excel: Byte, Currency and Byte")]
    [DataRow("E3", "0,4{0,4}", 12, 4, DisplayName = "Excel oracleE3: Long, then a record of a Long and an Integer at the end")]
    [DataRow("TBD", "0,8", 16, 8, DisplayName = "Excel: Double after a Byte")]
    [DataRow("TIB", "0,2", 4, 2, DisplayName = "Excel: Integer and Byte, padded at the end")]
    [DataRow("T3B", "0,1,2", 3, 1, DisplayName = "Excel: three Bytes, no padding")]
    [DataRow("Empty", "", 0, 1, DisplayName = "no field")]
    public void ARecordsBytes_AreLaidOutAsMsVbaLaysTheRecordOut(string id, string offsets, int byteSize, int alignment)
    {
        var type = Case(id);
        var shape = RecordShape.Of(type);

        Assert.AreEqual(offsets, OffsetsOf(shape), "offsets");
        Assert.AreEqual(byteSize, shape.ByteSize, "LenB");
        Assert.AreEqual(alignment, shape.Alignment, "alignment");
        Assert.IsTrue(shape.IsLaidOutAs(VBUserDefinedTypeLayout.Of(type, pointerWidth: 8)), "the bytes are the memory image");
    }

    private static string OffsetsOf(RecordShape shape)
        => string.Join(",", shape.Fields.Select(field => field.Nested is { } nested ? $"{field.Offset}{{{OffsetsOf(nested)}}}" : $"{field.Offset}"));

    // the elements of an array of records are the padded size apart: VarPtr(a(1)) - VarPtr(a(0)), and a field of the second element from the first.
    [TestMethod]
    [DataRow("TBD", 16, DisplayName = "Excel: Byte and Double")]
    [DataRow("TIB", 4, DisplayName = "Excel: Integer and Byte")]
    [DataRow("T3B", 3, DisplayName = "Excel: three Bytes")]
    [DataRow("E1", 8, DisplayName = "Excel oracleS1: Long and Integer")]
    [DataRow("N1", 12, DisplayName = "Excel oracleS2: Byte, then a record of a Byte and a Long")]
    public void TheElementsOfAnArrayOfRecords_AreThePaddedSizeApart(string id, int stride)
    {
        var array = new VBFixedSizeArrayValue([(0, 2)], Case(id));

        var (first, second) = (RecordAt(array, 0), RecordAt(array, 1));

        Assert.AreSame(first.Block, second.Block, "the premise: the elements are one block");
        Assert.AreEqual(stride, second.ByteOffset - first.ByteOffset);
        Assert.AreEqual(3 * stride, first.Block.Bytes.Length, "the block holds three elements");
    }

    private static VBUserDefinedTypeValue RecordAt(VBArrayValue array, int index)
        => ((VBRuntimeValue<VBRuntimeUserDefinedTypeValue>)array.CellAt(index)!.Value).StoredValue.UserDefinedType;

    // a field held in a reference slot is not in the bytes, which are then not the record's memory image.
    [TestMethod]
    [DataRow("String")]
    [DataRow("Variant")]
    [DataRow("Object")]
    [DataRow("Nested String")]
    public void ARecordWithAFieldHeldInAReferenceSlot_IsNotLaidOutAsItsMemoryImage(string kind)
    {
        var type = kind switch
        {
            "String" => Udt(Long, VBStringType.TypeInfo),
            "Variant" => Udt(Long, VBVariantType.TypeInfo),
            "Object" => Udt(Long, VBObjectType.TypeInfo),
            _ => Udt(Long, Udt(Long, VBStringType.TypeInfo)),
        };

        Assert.IsFalse(RecordShape.Of(type).IsLaidOutAs(VBUserDefinedTypeLayout.Of(type, pointerWidth: 8)));
    }

    // a layout whose fields are as far apart and as large in all, but one of them of another width, is not the record's.
    [TestMethod]
    public void ALayoutOfFieldsOfOtherWidths_AtTheSameOffsets_IsNotTheRecords()
    {
        var shape = RecordShape.Of(Udt(Long, Integer));
        var layout = VBUserDefinedTypeLayout.Of(Udt(Long, Long), pointerWidth: 8);
        Assert.AreEqual((8, 4), (layout.Size, layout.Fields[1].Offset), "the premise: the same size, the second field at the same offset");

        Assert.IsFalse(shape.IsLaidOutAs(layout));
    }

    // a LongPtr is as wide as the pointer width the layout was made for: a 32-bit LongPtr field is the record's memory image for 4 and not for 8, a nested
    // one included, where the nested record is as large and at the same offset either way.
    [TestMethod]
    public void ALongPtrField_IsLaidOutAsTheLayoutsPointerWidthOnly_NestedIncluded()
    {
        var inner = Udt(Double, VBLongPtrType_x86.TypeInfo);
        var outer = Udt(Double, inner);
        var narrow = VBUserDefinedTypeLayout.Of(outer, pointerWidth: 4);
        var wide = VBUserDefinedTypeLayout.Of(outer, pointerWidth: 8);
        Assert.AreEqual((wide.Size, wide.Fields[1].Offset, wide.Fields[1].Width), (narrow.Size, narrow.Fields[1].Offset, narrow.Fields[1].Width),
            "the premise: the nested record is 16 bytes at 8 for either width, only its LongPtr is not");

        Assert.IsTrue(RecordShape.Of(inner).IsLaidOutAs(VBUserDefinedTypeLayout.Of(inner, pointerWidth: 4)), "inner, 4");
        Assert.IsFalse(RecordShape.Of(inner).IsLaidOutAs(VBUserDefinedTypeLayout.Of(inner, pointerWidth: 8)), "inner, 8");
        Assert.IsTrue(RecordShape.Of(outer).IsLaidOutAs(narrow), "outer, 4");
        Assert.IsFalse(RecordShape.Of(outer).IsLaidOutAs(wide), "outer, 8");
    }
}
