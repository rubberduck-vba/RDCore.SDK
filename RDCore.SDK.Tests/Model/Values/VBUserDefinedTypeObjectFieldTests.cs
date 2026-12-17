using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;

namespace RDCore.Tests.Model.Values;

/// <summary>
/// A record's field that holds an object is a variable's cell holding a reference (MS-VBAL §5.4.3.8, §5.5.1.2.13): it starts as the reference to Nothing,
/// in a cell of its own, and what is Set into it is the object, never the Nothing literal, so that every reader sees the object it holds.
/// </summary>
[TestClass]
[TestCategory("RD-VBAL §2.5 Runtime Values")]
public sealed class VBUserDefinedTypeObjectFieldTests
{
    private static readonly VBType Class = new VBDeferredClassType("Quiet", new Uri("file:///c:/ws/#Quiet"));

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

    // Type TPair: N As Long, C As <the type>: a bytes field before the reference field, so that C's slot is not the first one.
    private static VBUserDefinedType Pair(VBType objectType) => Udt("TPair", ("N", VBLongType.TypeInfo), ("C", objectType));

    private const int C = 1;

    public static IEnumerable<object[]> ObjectTypes()
    {
        yield return [Class];
        yield return [VBObjectType.TypeInfo];
    }

    private static VBObjectValue AnObject() => new(new VBRuntimeObjectId());

    private static void AssertHolds(VBObjectValue expected, VBTypedValue? field)
    {
        Assert.IsInstanceOfType<VBObjectValue>(field);
        Assert.IsNotInstanceOfType<VBNothingValue>(field, "the field's value is a reference, not the Nothing literal");
        Assert.IsFalse(((VBObjectValue)field).IsNothing());
        Assert.AreEqual(expected.Value, ((VBObjectValue)field).Value);
    }

    [TestMethod]
    [DynamicData(nameof(ObjectTypes))]
    public void AFieldThatHoldsAnObject_IsNotTheNothingLiteral_AndReadsTheObject(VBType type)
    {
        var record = new VBUserDefinedTypeValue(Pair(type));
        var held = AnObject();

        Assert.IsTrue(record.TryLetFieldAt(C, held));

        AssertHolds(held, record.StoredFieldAt(C));
        AssertHolds(held, record.FieldAt(C));
    }

    [TestMethod]
    [DynamicData(nameof(ObjectTypes))]
    public void AFieldThatHoldsNothing_IsNothing_UntilAnObjectIsSet_AndAgainAfterNothingIsSet(VBType type)
    {
        var record = new VBUserDefinedTypeValue(Pair(type));
        Assert.IsTrue(((VBObjectValue)record.FieldAt(C)!).IsNothing());

        Assert.IsTrue(record.TryLetFieldAt(C, AnObject()));
        Assert.IsTrue(record.TryLetFieldAt(C, VBObjectValue.Nothing));

        Assert.IsTrue(((VBObjectValue)record.FieldAt(C)!).IsNothing());
        Assert.IsTrue(VBObjectValue.Nothing.IsNothing(), "the one Nothing every caller shares was not written");
    }

    [TestMethod]
    [DynamicData(nameof(ObjectTypes))]
    public void TwoRecords_ShareNoCellOfTheirObjectField(VBType type)
    {
        var pair = Pair(type);
        var first = new VBUserDefinedTypeValue(pair);
        var second = new VBUserDefinedTypeValue(pair);

        Assert.IsTrue(first.TryLetFieldAt(C, AnObject()));

        Assert.IsFalse(((VBObjectValue)first.FieldAt(C)!).IsNothing());
        Assert.IsTrue(((VBObjectValue)second.FieldAt(C)!).IsNothing());
        Assert.AreNotSame(first.StoredFieldAt(C)!.Handle, second.StoredFieldAt(C)!.Handle);
    }

    [TestMethod]
    [DynamicData(nameof(ObjectTypes))]
    public void TheFieldOfANestedRecord_HoldsTheObjectSetInIt(VBType type)
    {
        var outer = new VBUserDefinedTypeValue(Udt("TOuter", ("Inner", Pair(type))));
        var inner = (VBUserDefinedTypeValue)outer.StoredFieldAt(0)!;
        var held = AnObject();

        Assert.IsTrue(inner.TryLetFieldAt(C, held));

        AssertHolds(held, ((VBUserDefinedTypeValue)outer.StoredFieldAt(0)!).StoredFieldAt(C));
    }

    [TestMethod]
    [DynamicData(nameof(ObjectTypes))]
    public void TheFieldOfAnElementOfAnArrayOfRecords_HoldsTheObjectSetInIt(VBType type)
    {
        var array = new VBFixedSizeArrayValue([(0, 1)], Pair(type));
        var element = ((VBRuntimeValue<VBRuntimeUserDefinedTypeValue>)array.CellAt(1)!.Value).StoredValue.UserDefinedType;
        var held = AnObject();

        Assert.IsTrue(element.TryLetFieldAt(C, held));

        var again = ((VBRuntimeValue<VBRuntimeUserDefinedTypeValue>)array.CellAt(1)!.Value).StoredValue.UserDefinedType;
        AssertHolds(held, again.StoredFieldAt(C));
        Assert.IsTrue(((VBObjectValue)((VBRuntimeValue<VBRuntimeUserDefinedTypeValue>)array.CellAt(0)!.Value).StoredValue.UserDefinedType.FieldAt(C)!).IsNothing());
    }

    [TestMethod]
    [DynamicData(nameof(ObjectTypes))]
    public void ACopyOfARecord_HoldsTheObject_InACellOfItsOwn(VBType type)
    {
        var record = new VBUserDefinedTypeValue(Pair(type));
        var held = AnObject();
        Assert.IsTrue(record.TryLetFieldAt(C, held));

        var copy = record.DataCopy();

        AssertHolds(held, copy.StoredFieldAt(C));
        Assert.IsTrue(record.TryLetFieldAt(C, VBObjectValue.Nothing));
        AssertHolds(held, copy.StoredFieldAt(C));
    }

    [TestMethod]
    [DynamicData(nameof(ObjectTypes))]
    public void ACopyOfARecordThatHoldsNothing_TakesAnObjectInACellOfItsOwn(VBType type)
    {
        var record = new VBUserDefinedTypeValue(Pair(type));
        var copy = record.DataCopy();
        var held = AnObject();

        Assert.IsTrue(copy.TryLetFieldAt(C, held));

        AssertHolds(held, copy.StoredFieldAt(C));
        Assert.IsTrue(((VBObjectValue)record.FieldAt(C)!).IsNothing());
    }
}
