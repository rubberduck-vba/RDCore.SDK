using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;
using NSubstitute;

namespace RDCore.Tests.Model.Types;

/// <summary>
/// <strong>MS-VBAL §2.1</strong>'s "linear concatenation of the aggregated data values possibly with
/// implementation defined padding between data values", as <see cref="VBUserDefinedTypeLayout"/> lays it out.
/// </summary>
/// <remarks>
/// This is the in-memory size — what <c>LenB</c> reports of a UDT (<strong>§6.1.2.11</strong>). The other
/// size, "as it will be written to the file", has no padding at all and belongs to the record format; these
/// pin the padding so that a change to it has to be deliberate.
/// </remarks>
[TestClass]
[TestCategory("MS-VBAL 2.1 UDT layout")]
public sealed class VBUserDefinedTypeLayoutTests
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

    // one width for a scalar type: what a value of it occupies (VBTypedValue.Size, which Len and LenB of a variable report) is what a field of it does.
    [TestMethod]
    [DataRow(VBTypeNames.VBByte)]
    [DataRow(VBTypeNames.VBBoolean)]
    [DataRow(VBTypeNames.VBInteger)]
    [DataRow(VBTypeNames.VBLong)]
    [DataRow(VBTypeNames.VBLongLong)]
    [DataRow(VBTypeNames.VBSingle)]
    [DataRow(VBTypeNames.VBDouble)]
    [DataRow(VBTypeNames.VBCurrency)]
    [DataRow(VBTypeNames.VBDate)]
    public void AScalarValue_IsAsWideAsAFieldOfItsType(string name)
    {
        Assert.IsTrue(IntrinsicVBTypes.TryResolve(name, is64Bit: true, out var type), name);

        Assert.AreEqual(VBUserDefinedTypeLayout.WidthOf(type, VBUserDefinedTypeLayout.DefaultPointerWidth), type.DefaultValue.Size);
    }

    [TestMethod]
    public void AnEmptyType_HasNoSize()
    {
        var layout = VBUserDefinedTypeLayout.Of(Udt("Empty"));

        Assert.AreEqual(0, layout.Size);
        Assert.IsEmpty(layout.Fields);
    }

    [TestMethod]
    public void FieldsOfEqualWidth_SitBackToBack()
    {
        var layout = VBUserDefinedTypeLayout.Of(Udt("Point", ("X", VBLongType.TypeInfo), ("Y", VBLongType.TypeInfo)));

        Assert.AreSequenceEqual<int>([0, 4], layout.Fields.Select(field => field.Offset));
        Assert.AreEqual(8, layout.Size);
    }

    [TestMethod]
    public void AByteBeforeALong_PadsTheLongOntoItsOwnBoundary()
    {
        // the classic case: 5 bytes of data in 8 bytes of memory, the Long aligned to 4.
        var layout = VBUserDefinedTypeLayout.Of(Udt("Mixed", ("B", VBByteType.TypeInfo), ("L", VBLongType.TypeInfo)));

        Assert.AreSequenceEqual<int>([0, 4], layout.Fields.Select(field => field.Offset));
        Assert.AreEqual(8, layout.Size);
    }

    [TestMethod]
    public void AnIntegerBeforeALong_PadsByTwo()
    {
        var layout = VBUserDefinedTypeLayout.Of(Udt("Mixed", ("I", VBIntegerType.TypeInfo), ("L", VBLongType.TypeInfo)));

        Assert.AreSequenceEqual<int>([0, 4], layout.Fields.Select(field => field.Offset));
        Assert.AreEqual(8, layout.Size);
    }

    [TestMethod]
    public void TwoIntegers_NeedNoPadding()
    {
        var layout = VBUserDefinedTypeLayout.Of(Udt("Pair", ("A", VBIntegerType.TypeInfo), ("B", VBIntegerType.TypeInfo)));

        Assert.AreSequenceEqual<int>([0, 2], layout.Fields.Select(field => field.Offset));
        Assert.AreEqual(4, layout.Size);
    }

    [TestMethod]
    public void ADouble_IsAlignedToEight()
    {
        var layout = VBUserDefinedTypeLayout.Of(Udt("Mixed", ("B", VBByteType.TypeInfo), ("D", VBDoubleType.TypeInfo)));

        Assert.AreSequenceEqual<int>([0, 8], layout.Fields.Select(field => field.Offset));
        Assert.AreEqual(16, layout.Size);
    }

    [TestMethod]
    public void ATypeIsPaddedUpToItsOwnAlignment()
    {
        // trailing padding, so that an array of the type keeps every element on the boundary its fields need.
        var layout = VBUserDefinedTypeLayout.Of(Udt("Mixed", ("L", VBLongType.TypeInfo), ("B", VBByteType.TypeInfo)));

        Assert.AreEqual(4, layout.Alignment);
        Assert.AreEqual(8, layout.Size, "5 bytes of data, rounded up to the Long's own boundary");
    }

    [TestMethod]
    public void AVariableLengthStringField_IsAPointer()
    {
        // a String field holds a pointer to its characters, never the characters - which is exactly why Len
        // "might not be able to determine the actual number of storage bytes required when used with
        // variable-length strings in user-defined data types" (MS-VBAL 6.1.2.11).
        var layout = VBUserDefinedTypeLayout.Of(Udt("Named", ("S", VBStringType.TypeInfo)));

        Assert.AreEqual(VBUserDefinedTypeLayout.DefaultPointerWidth, layout.Size);
    }

    [TestMethod]
    public void AFixedLengthStringField_IsItsCharactersInline_InUnicode()
    {
        // and Unicode in memory, where a record gets the ANSI bytes - the plainest case of Len and LenB
        // disagreeing about a UDT.
        var layout = VBUserDefinedTypeLayout.Of(Udt("Named", ("S", new VBFixedStringType(4))));

        Assert.AreEqual(8, layout.Size);
        Assert.AreEqual(1, layout.Alignment, "characters need no alignment of their own");
    }

    [TestMethod]
    public void ANestedType_ContributesItsOwnPaddedSize()
    {
        var inner = Udt("Inner", ("B", VBByteType.TypeInfo), ("L", VBLongType.TypeInfo));
        var layout = VBUserDefinedTypeLayout.Of(Udt("Outer", ("N", inner), ("B", VBByteType.TypeInfo)));

        Assert.AreSequenceEqual<int>([0, 8], layout.Fields.Select(field => field.Offset));
        Assert.AreEqual(12, layout.Size, "the nested type is 8, then a Byte, rounded up to the nested type's own 4");
    }

    [TestMethod]
    public void ATypeThatNestsItself_HasAFiniteSize()
    {
        // VBA forbids it and nothing in this model does, so measuring it must terminate rather than recur until
        // the stack runs out - the same hazard the type's own Equals override exists for.
        var recursive = Udt("Recursive", ("L", VBLongType.TypeInfo));
        var looped = (VBUserDefinedType)recursive.WithMembers(
            [.. recursive.Members, Field("Recursive", "Self", recursive)]);

        Assert.AreEqual(4, VBUserDefinedTypeLayout.Of(looped).Size);
    }

    [TestMethod]
    public void OffsetOf_FindsAFieldCaseInsensitively()
    {
        var layout = VBUserDefinedTypeLayout.Of(Udt("Point", ("X", VBLongType.TypeInfo), ("Y", VBLongType.TypeInfo)));

        Assert.AreEqual(4, layout.OffsetOf("y"));
    }

    [TestMethod]
    public void OffsetOf_AFieldTheTypeDoesNotDeclare_IsNull()
        => Assert.IsNull(VBUserDefinedTypeLayout.Of(Udt("Point", ("X", VBLongType.TypeInfo))).OffsetOf("Z"));

    [TestMethod]
    public void AWiderPointer_WidensAPointerField()
    {
        // what a 64-bit host would lay the same declaration out as, which is why the width is a parameter
        // rather than a constant in the measuring code.
        var layout = VBUserDefinedTypeLayout.Of(Udt("Named", ("S", VBStringType.TypeInfo)), pointerWidth: 8);

        Assert.AreEqual(8, layout.Size);
    }

    [TestMethod]
    public void AType_IsLaidOutOnce_ForEachPointerWidth()
    {
        var named = Udt("Named", ("S", VBStringType.TypeInfo));

        Assert.AreSame(VBUserDefinedTypeLayout.Of(named), VBUserDefinedTypeLayout.Of(named));
        Assert.AreSame(VBUserDefinedTypeLayout.Of(named, pointerWidth: 8), VBUserDefinedTypeLayout.Of(named, pointerWidth: 8));
        Assert.AreEqual((4, 8), (VBUserDefinedTypeLayout.Of(named).Size, VBUserDefinedTypeLayout.Of(named, pointerWidth: 8).Size));
    }

    [TestMethod]
    public void ATypeGivenAnotherField_IsLaidOutAgain_ThoughItEqualsTheTypeItWas()
    {
        var point = Udt("Point", ("X", VBLongType.TypeInfo));
        var before = VBUserDefinedTypeLayout.Of(point);
        var edited = (VBUserDefinedType)point.WithMembers([.. point.Members, Field("Point", "Y", VBLongType.TypeInfo)]);

        Assert.AreEqual(point, edited, "a type equals another of its name");
        Assert.AreEqual((4, 8), (before.Size, VBUserDefinedTypeLayout.Of(edited).Size));
    }

    [TestMethod]
    public void ARecordWithAFixedSizeArrayField_IsLaidOutFromItsElements_AndOneNestingIt()
    {
        var holder = Udt("Holder", ("Tag", VBByteType.TypeInfo), ("Items", new VBFixedSizeArrayType(VBLongType.TypeInfo)));
        var outer = Udt("Outer", ("H", holder));
        var defaults = Substitute.For<IVariableDefaults>();
        defaults.DefaultValueOf(Arg.Any<Symbol>()).Returns(call => ((ITypedSymbol)call.Arg<Symbol>()).ResolvedType switch
        {
            VBFixedSizeArrayType array => new VBFixedSizeArrayValue([(0, 2)], array.ItemType),
            VBUserDefinedType nested => new VBUserDefinedTypeValue(nested, defaults),
            var type => type.DefaultValue,
        });

        Assert.AreEqual(4, VBUserDefinedTypeLayout.Of(holder).Size, "the type alone: Tag, then Items at 4, with no elements");
        Assert.AreEqual(16, VBUserDefinedTypeLayout.Of(new VBUserDefinedTypeValue(holder, defaults)).Size, "Tag, then 3 Longs at 4");
        Assert.AreEqual(16, VBUserDefinedTypeLayout.Of(new VBUserDefinedTypeValue(outer, defaults)).Size, "the nested record's own elements");
    }

    [TestMethod]
    public void ARecordGivenItsBinding_IsBoundToIt_ItsFieldsStartingAsTheDefaultsSay()
    {
        var holder = Udt("Holder", ("Tag", VBByteType.TypeInfo), ("Items", new VBFixedSizeArrayType(VBLongType.TypeInfo)));
        var binding = new ValueBindingHandle(new VBRuntimeReference(MemoryAddress.Zero));

        var record = new VBUserDefinedTypeValue(binding, holder, Defaults(upper: 2));

        Assert.AreSame(binding, record.Handle);
        Assert.AreEqual(16, VBUserDefinedTypeLayout.Of(record).Size, "Tag, then 3 Longs at 4");
    }

    // the defaults of a session that gives each fixed-size array the bounds 0 To upper, or no elements when upper is null.
    private static IVariableDefaults Defaults(int? upper)
    {
        var defaults = Substitute.For<IVariableDefaults>();
        defaults.DefaultValueOf(Arg.Any<Symbol>()).Returns(call => ((ITypedSymbol)call.Arg<Symbol>()).ResolvedType switch
        {
            VBFixedSizeArrayType array when upper is { } bound => new VBFixedSizeArrayValue([(0, bound)], array.ItemType),
            VBUserDefinedType nested => new VBUserDefinedTypeValue(nested, defaults),
            var type => type.DefaultValue,
        });
        return defaults;
    }

    [TestMethod]
    public void RecordsWithAFixedSizeArrayField_AreLaidOutOnce_ForTheLengthsOfTheirArrays()
    {
        var holder = Udt("Holder", ("Tag", VBByteType.TypeInfo), ("Items", new VBFixedSizeArrayType(VBLongType.TypeInfo)));
        var three = Defaults(upper: 2);
        var first = new VBUserDefinedTypeValue(holder, three);
        var once = VBUserDefinedTypeLayout.Of(first);

        Assert.AreSame(once, VBUserDefinedTypeLayout.Of(new VBUserDefinedTypeValue(holder, three)), "another record, its array of 3 Longs");
        Assert.AreSame(VBUserDefinedTypeLayout.Of(first, pointerWidth: 8), VBUserDefinedTypeLayout.Of(first, pointerWidth: 8));
        Assert.AreEqual(24, VBUserDefinedTypeLayout.Of(new VBUserDefinedTypeValue(holder, Defaults(upper: 4))).Size, "Tag, then 5 Longs at 4");
        Assert.AreEqual(16, VBUserDefinedTypeLayout.Of(first).Size, "Tag, then 3 Longs at 4, after a record of other lengths");
    }

    [TestMethod]
    public void ARecordWhoseArrayHasNoElements_IsLaidOutAsItIs_AndNotKept()
    {
        var holder = Udt("Holder", ("Tag", VBByteType.TypeInfo), ("Items", new VBFixedSizeArrayType(VBLongType.TypeInfo)));
        var kept = VBUserDefinedTypeLayout.Of(new VBUserDefinedTypeValue(holder, Defaults(upper: 2)));
        var empty = new VBUserDefinedTypeValue(holder, Defaults(upper: null));

        Assert.AreEqual(4, VBUserDefinedTypeLayout.Of(empty).Size, "Tag, then Items at 4, with no elements");
        Assert.AreSame(kept, VBUserDefinedTypeLayout.Of(new VBUserDefinedTypeValue(holder, Defaults(upper: 2))));
    }

    [TestMethod]
    public void RecordsNestingOneWithAFixedSizeArrayField_AreLaidOutOnce_ForTheLengthsOfTheNestedArrays()
    {
        var holder = Udt("Holder", ("Tag", VBByteType.TypeInfo), ("Items", new VBFixedSizeArrayType(VBLongType.TypeInfo)));
        var outer = Udt("Outer", ("H", holder), ("After", VBIntegerType.TypeInfo));
        var once = VBUserDefinedTypeLayout.Of(new VBUserDefinedTypeValue(outer, Defaults(upper: 2)));

        Assert.AreSame(once, VBUserDefinedTypeLayout.Of(new VBUserDefinedTypeValue(outer, Defaults(upper: 2))));
        Assert.AreEqual(20, once.Size, "H of 16, then After at 16, padded to 4");
        Assert.AreEqual(28, VBUserDefinedTypeLayout.Of(new VBUserDefinedTypeValue(outer, Defaults(upper: 4))).Size, "H of 24, then After at 24");
    }

    [TestMethod]
    public void AFixedSizeArrayOfRecordsThatHoldArrays_IsAsWideAsItsElementsAre_AndTheFieldAfterItIsAfterThem()
    {
        var row = Udt("Row", ("Cells", new VBFixedSizeArrayType(VBLongType.TypeInfo)));
        var table = Udt("Table", ("Rows", new VBFixedSizeArrayType(row)));
        var outer = Udt("Outer", ("T", table), ("After", VBByteType.TypeInfo));
        var defaults = Substitute.For<IVariableDefaults>();
        defaults.DefaultValueOf(Arg.Any<Symbol>()).Returns(call => ((ITypedSymbol)call.Arg<Symbol>()).ResolvedType switch
        {
            VBFixedSizeArrayType array => new VBFixedSizeArrayValue([(0, 2)], array.ItemType,
                array.ItemType is VBUserDefinedType element ? () => new VBUserDefinedTypeValue(element, defaults) : null),
            VBUserDefinedType nested => new VBUserDefinedTypeValue(nested, defaults),
            var type => type.DefaultValue,
        });
        var layout = VBUserDefinedTypeLayout.Of(new VBUserDefinedTypeValue(outer, defaults));

        Assert.AreEqual(36, layout.Fields[0].Width, "T: 3 Rows of 3 Longs");
        Assert.AreEqual(36, layout.OffsetOf("After"), "After follows T, and does not start where T does");
    }

    // a record of type, each of its fixed-size arrays with the bounds 1 To count. No element of an array is made.
    private static VBUserDefinedTypeValue RecordOf(VBUserDefinedType type, int count)
    {
        var defaults = Substitute.For<IVariableDefaults>();
        defaults.DefaultValueOf(Arg.Any<Symbol>()).Returns(call => ((ITypedSymbol)call.Arg<Symbol>()).ResolvedType switch
        {
            VBFixedSizeArrayType array => new VBFixedSizeArrayValue([(1, count)], array.ItemType),
            VBUserDefinedType nested => new VBUserDefinedTypeValue(nested, defaults),
            var field => field.DefaultValue,
        });
        return new VBUserDefinedTypeValue(type, defaults);
    }

    // 33 Doubles, 264 bytes.
    private static VBUserDefinedType WideRecord()
        => Udt("Wide", [.. Enumerable.Range(0, 33).Select(index => ($"D{index}", (VBType)VBDoubleType.TypeInfo))]);

    private static VBUserDefinedType HolderOf(VBType element)
        => Udt("Holder", ("Tag", VBByteType.TypeInfo), ("Items", new VBFixedSizeArrayType(element)), ("After", VBByteType.TypeInfo));

    [TestMethod]
    public void ARecordPastTheLimit_IsTooLarge_AndSoIsARecordNestingIt()
    {
        var holder = HolderOf(WideRecord());
        var outer = Udt("Outer", ("H", holder), ("After", VBByteType.TypeInfo));

        var layout = VBUserDefinedTypeLayout.Of(RecordOf(holder, 16_000_000));
        var nesting = VBUserDefinedTypeLayout.Of(RecordOf(outer, 16_000_000));

        Assert.IsTrue(layout.IsTooLarge);
        Assert.AreEqual((int.MaxValue, int.MaxValue), (layout.Size, layout.UnpaddedSize));
        Assert.AreSequenceEqual<int>([0, 8, int.MaxValue], layout.Fields.Select(field => field.Offset));
        Assert.AreSequenceEqual<int>([1, int.MaxValue, 1], layout.Fields.Select(field => field.Width));
        Assert.IsTrue(nesting.IsTooLarge);
        Assert.AreEqual(int.MaxValue, nesting.OffsetOf("After"));
    }

    [TestMethod]
    public void ARecordOfAThousandRecords_IsNotTooLarge()
    {
        var holder = Udt("Holder", ("Items", new VBFixedSizeArrayType(WideRecord())));

        var layout = VBUserDefinedTypeLayout.Of(RecordOf(holder, 1_000));

        Assert.IsFalse(layout.IsTooLarge);
        Assert.AreEqual((264_000, 264_000), (layout.Size, layout.UnpaddedSize));
    }

    [TestMethod]
    public void TheLimit_IsTheLongestArrayOfBytes()
    {
        var full = Udt("Full", ("Items", new VBFixedSizeArrayType(VBByteType.TypeInfo)));
        var past = Udt("Past", ("Items", new VBFixedSizeArrayType(VBByteType.TypeInfo)), ("Last", VBByteType.TypeInfo));

        var atLimit = VBUserDefinedTypeLayout.Of(RecordOf(full, Array.MaxLength));
        var pastLimit = VBUserDefinedTypeLayout.Of(RecordOf(past, Array.MaxLength));

        Assert.AreEqual((false, Array.MaxLength), (atLimit.IsTooLarge, atLimit.Size));
        Assert.AreEqual((true, int.MaxValue), (pastLimit.IsTooLarge, pastLimit.Size));
    }

    [TestMethod]
    public void ARecordTooLargeInMemory_HasNoUnpaddedSize_ThoughItsCharactersWouldFit()
    {
        // 16,000,000 String * 100: 3.2 billion bytes in memory, 1.6 billion characters.
        var holder = Udt("Holder", ("Items", new VBFixedSizeArrayType(new VBFixedStringType(100))));

        var layout = VBUserDefinedTypeLayout.Of(RecordOf(holder, 16_000_000));

        Assert.AreEqual((int.MaxValue, int.MaxValue), (layout.Size, layout.UnpaddedSize));
    }

    [TestMethod]
    public void AnArrayOfRecordsWhoseElementWasSet_IsMeasuredFromThatElement()
    {
        var row = Udt("Row", ("Cells", new VBFixedSizeArrayType(VBLongType.TypeInfo)));
        var table = Udt("Table", ("Rows", new VBFixedSizeArrayType(row)));
        var record = RecordOf(table, 2);
        var element = new ValueBindingHandle(new VBRuntimeValue<VBRuntimeUserDefinedTypeValue>(new VBRuntimeUserDefinedTypeValue(RecordOf(row, 3))));

        Assert.IsTrue(((VBArrayValue)record.StoredFieldAt(0)!).TrySetElementAt(0, element));

        Assert.AreEqual(24, VBUserDefinedTypeLayout.Of(record).Size, "2 Rows of 3 Longs");
    }
}
