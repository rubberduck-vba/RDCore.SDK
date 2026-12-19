using NSubstitute;
using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;

namespace RDCore.Tests.Model.Values;

/// <summary>
/// A user-defined type has one <see cref="RecordShape"/> wherever a declaration names it: each <see cref="VBUserDefinedType"/> made of one symbol and its
/// members has the same shape, so that a record let a record of its type declared elsewhere is a copy of its bytes (<strong>MS-VBAL §5.4.3.8</strong>,
/// <strong>§5.5.1.2.8</strong>); a type of other members has a shape of its own.
/// </summary>
[TestClass]
public sealed class RecordShapeTests
{
    // a Type declared in the test module, with the fields given, as the session holds it: a symbol carrying its members.
    private static VBUserDefinedTypeMemberSymbol Declared(string name, params (string Name, VBType Type)[] fields)
    {
        var uri = TestUri.TestModuleUserDefinedTypeUri(name);
        return new VBUserDefinedTypeMemberSymbol(uri, uri, name, ScopeKind.Module, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public)
        {
            Members = [.. fields.Select(field => Field(name, field.Name, field.Type))],
        };
    }

    private static VBUserDefinedTypeFieldSymbol Field(string typeName, string name, VBType type)
    {
        var uri = TestUri.TestUserDefinedTypeMemberUri(name, typeName);
        return new VBUserDefinedTypeFieldSymbol(uri, uri, name, type, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public);
    }

    // the type a declaration As the symbol's name has: a type of its own for each declaration, as the runtime makes one.
    private static VBUserDefinedType TypeOf(VBUserDefinedTypeMemberSymbol symbol) => (VBUserDefinedType)DeclaredTypes.Of(symbol)!;

    [TestMethod]
    public void TheTypesOfDeclarationsOfOneType_HaveOneShape()
    {
        var symbol = Declared("TLine", ("Quantity", VBLongType.TypeInfo), ("Price", VBDoubleType.TypeInfo));
        var first = TypeOf(symbol);
        var second = TypeOf(symbol);
        Assert.AreNotSame(first, second, "the premise: each declaration has a type of its own");

        Assert.AreSame(RecordShape.Of(first), RecordShape.Of(second));
        Assert.AreSame(new VBUserDefinedTypeValue(first).Shape, new VBUserDefinedTypeValue(second).Shape);
    }

    // a type of other members than its symbol's (a declaration's type before its fields were bound) is laid out by its own members, and so is the type of
    // the symbol's members afterwards: each is asked twice, so that a shape kept for the other is not taken for its own.
    [TestMethod]
    public void ATypeOfOtherMembers_HasAShapeOfItsMembers_AndTheTypeOfTheSymbolsMembersKeepsItsOwn()
    {
        var symbol = Declared("TLine", ("Quantity", VBLongType.TypeInfo));
        var type = TypeOf(symbol);
        var other = (VBUserDefinedType)type.WithMembers([.. symbol.Members, Field("TLine", "Price", VBDoubleType.TypeInfo)]);

        for (var round = 0; round < 2; round++)
        {
            Assert.HasCount(1, RecordShape.Of(type).Fields, $"round {round}");
            Assert.HasCount(2, RecordShape.Of(other).Fields, $"round {round}");
            Assert.AreEqual(2, new VBUserDefinedTypeValue(other).FieldCount, $"round {round}");
        }
    }

    // a Type edited while the program runs is a symbol with other members, which a declaration finds again (CurrentTypes): its records are laid out by its
    // fields now, and a record of the type as it was declared still by the fields it had.
    [TestMethod]
    public void AnEditedType_HasAShapeOfItsFieldsNow_AndTheTypeAsDeclaredKeepsItsOwn()
    {
        var symbol = Declared("TLine", ("Quantity", VBLongType.TypeInfo));
        var declared = TypeOf(symbol);
        var before = RecordShape.Of(declared);
        var edited = symbol with { Members = [.. symbol.Members, Field("TLine", "Price", VBDoubleType.TypeInfo)] };
        var resolver = Substitute.For<ISymbolResolver>();
        resolver.ResolveType("TLine", ScopeKind.Global, symbol.ParentUri).Returns(SymbolResolutionResult.Resolved(edited));

        var current = CurrentTypes.Of(resolver, declared);
        var again = CurrentTypes.Of(resolver, declared);

        Assert.AreNotSame(current, again, "the premise: each is a type of its own");
        Assert.AreSame(RecordShape.Of(current), RecordShape.Of(again));
        Assert.HasCount(2, RecordShape.Of(current).Fields);
        Assert.AreSame(before, RecordShape.Of(declared));
        Assert.HasCount(1, before.Fields);
    }

    // a record of a library's type is of that type, whose records a Variant holds: the shape of the same symbol and members as a type of the workspace's is
    // not its own.
    [TestMethod]
    public void AnExternalTypeOfTheSameSymbol_HasAShapeOfItsOwn_WhoseRecordsAreOfItsType()
    {
        var symbol = Declared("TLine", ("Quantity", VBLongType.TypeInfo));
        _ = RecordShape.Of(TypeOf(symbol));
        var external = new VBExternalUserDefinedType(symbol, symbol.Members);

        Assert.IsInstanceOfType<VBExternalUserDefinedType>(RecordShape.Of(external).Type);
        Assert.IsInstanceOfType<VBExternalUserDefinedType>(new VBUserDefinedTypeValue(external).TypeInfo);
    }

    // a nested record is laid out by its type's shape, so that a record let into it is a copy of its bytes.
    [TestMethod]
    public void ANestedRecord_IsLaidOutByTheShapeOfItsType()
    {
        var inner = Declared("TPrice", ("Amount", VBDoubleType.TypeInfo), ("Currency", VBStringType.TypeInfo));
        var outer = Declared("TLine", ("Quantity", VBLongType.TypeInfo), ("Price", TypeOf(inner)));

        var nested = RecordShape.Of(TypeOf(outer)).Fields[1];

        Assert.AreEqual(RecordFieldKind.Nested, nested.Kind);
        Assert.AreSame(RecordShape.Of(TypeOf(inner)), nested.Nested);
    }

    // a field of a type whose shape is being made, a cycle no record holds, is a reference slot: making the shape ends.
    [TestMethod]
    public void AFieldOfATypeBeingLaidOut_IsAReferenceSlot()
    {
        var again = TypeOf(Declared("TNode"));
        var child = Declared("TChild", ("Parent", again));
        var node = Declared("TNode", ("Child", TypeOf(child)));

        var shape = RecordShape.Of(TypeOf(node));

        Assert.AreEqual(RecordFieldKind.Nested, shape.Fields[0].Kind);
        Assert.AreEqual(RecordFieldKind.Reference, shape.Fields[0].Nested!.Fields[0].Kind, "TChild.Parent is a TNode, whose shape is being made");
    }

    // what the source's block has made of its fields: a cell of a bytes field, a view of a nested record.
    private static int MadeOf(VBUserDefinedTypeValue record)
        => Enumerable.Range(0, record.Shape.PlaceCount).Count(place => record.Block.MadeAt(record.PlaceOffset + place) is not null);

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

    private static long ElementOf(VBUserDefinedTypeValue record)
    {
        Assert.IsTrue(((VBArrayValue)record.StoredFieldAt(Items)!).TryReadElementAt(0, RecordFieldEncoding.Int32, out var integral, out _));
        return integral;
    }

    private const int Items = 5;

    // a record let a record of its type declared elsewhere (Copies(I) = Lines(I)) is a copy of it, field by field of each kind, that shares nothing with
    // it, and nothing is made of the source's fields to read them.
    [TestMethod]
    public void ARecordLetARecordOfItsTypeDeclaredElsewhere_IsACopyOfEachField_AndMakesNothingOfTheSource()
    {
        var price = Declared("TPrice", ("Amount", VBDoubleType.TypeInfo), ("Currency", VBStringType.TypeInfo));
        var line = Declared("TLine", ("Quantity", VBLongType.TypeInfo), ("Discount", VBDoubleType.TypeInfo), ("Name", VBStringType.TypeInfo),
            ("Note", VBVariantType.TypeInfo), ("Price", TypeOf(price)), ("Items", new VBFixedSizeArrayType(VBLongType.TypeInfo)),
            ("Owner", VBObjectType.TypeInfo));
        var defaults = ThreeElementsPerArray();
        var source = new VBUserDefinedTypeValue(TypeOf(line), defaults);
        var target = new VBUserDefinedTypeValue(TypeOf(line), defaults);
        var owner = new VBObjectValue(new VBRuntimeObjectId());
        var amount = source.Shape.PlaceOf([4, 0]);
        Assert.IsTrue(source.TryWriteBytesField(0, RecordFieldEncoding.Int32, 7, 0));
        Assert.IsTrue(source.TryWriteBytesField(1, RecordFieldEncoding.Double, 0, 0.25));
        Assert.IsTrue(source.TryLetFieldAt(2, new VBStringValue("bolt")));
        Assert.IsTrue(source.TryLetFieldAt(3, new VBVariantValue(new VBLongValue(9))));
        Assert.IsTrue(source.TryWriteBytesField(amount, RecordFieldEncoding.Double, 0, 1.5));
        Assert.IsTrue(((VBUserDefinedTypeValue)source.StoredFieldAt(4)!).TryLetFieldAt(1, new VBStringValue("CAD")));
        Assert.IsTrue(((VBArrayValue)source.StoredFieldAt(Items)!).TryWriteElementAt(0, RecordFieldEncoding.Int32, 5, 0));
        Assert.IsTrue(source.TryLetFieldAt(6, owner));
        var made = MadeOf(source);

        Assert.IsTrue(target.TryLetFrom(source));

        Assert.AreEqual(made, MadeOf(source), "nothing is made of the source's fields");
        AssertHolds(target, 7, 0.25, "bolt", 9, 1.5, "CAD", 5, owner);

        Assert.IsTrue(source.TryWriteBytesField(0, RecordFieldEncoding.Int32, 70, 0));
        Assert.IsTrue(source.TryWriteBytesField(1, RecordFieldEncoding.Double, 0, 2.5));
        Assert.IsTrue(source.TryLetFieldAt(2, new VBStringValue("nut")));
        Assert.IsTrue(source.TryLetFieldAt(3, new VBVariantValue(new VBLongValue(90))));
        Assert.IsTrue(source.TryWriteBytesField(amount, RecordFieldEncoding.Double, 0, 15));
        Assert.IsTrue(((VBUserDefinedTypeValue)source.StoredFieldAt(4)!).TryLetFieldAt(1, new VBStringValue("EUR")));
        Assert.IsTrue(((VBArrayValue)source.StoredFieldAt(Items)!).TryWriteElementAt(0, RecordFieldEncoding.Int32, 50, 0));
        Assert.IsTrue(source.TryLetFieldAt(6, new VBObjectValue(new VBRuntimeObjectId())));

        AssertHolds(target, 7, 0.25, "bolt", 9, 1.5, "CAD", 5, owner);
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
        Assert.AreEqual(item, ElementOf(record));
        Assert.AreEqual(owner.Value, ((VBObjectValue)record.FieldAt(6)!).Value);
    }
}
