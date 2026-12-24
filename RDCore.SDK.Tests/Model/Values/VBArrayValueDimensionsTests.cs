using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;

namespace RDCore.Tests.Model.Values;

/// <summary>
/// A <c>with</c> that replaces the bounds of an array makes a view of its elements with as many as the bounds say, up to those the array was made with; one
/// that replaces the element type gives a type whose elements are held as the array's are.
/// </summary>
[TestClass]
[TestCategory("RD-VBAL §2.5 Runtime Values")]
public sealed class VBArrayValueDimensionsTests
{
    private const int Made = 10;

    // an array of ten Longs, each ten times its flat index.
    private static VBResizableArrayValue Longs()
    {
        var array = new VBResizableArrayValue([(0, Made - 1)], VBLongType.TypeInfo);
        for (var index = 0; index < Made; index++)
        {
            Assert.IsTrue(array.TryWriteElementAt(index, RecordFieldEncoding.Int32, index * 10, 0));
        }

        return array;
    }

    private static VBArrayValue View(VBArrayValue array, params (int LBound, int UBound)[] bounds)
        => array with { Dimensions = [.. bounds.Select(bound => new VBArrayValue.VBArrayDimension(bound.LBound, bound.UBound))] };

    private static long LongAt(VBArrayValue array, int index)
    {
        Assert.IsTrue(array.TryReadElementAt(index, RecordFieldEncoding.Int32, out var value, out _), $"there is no element {index}");
        return value;
    }

    public static IEnumerable<object[]> SmallerBounds =>
    [
        [new[] { (0, 3) }, 4],
        [new[] { (5, 7) }, 3],
        [new[] { (0, 1), (1, 3) }, 6],
        [new[] { (0, 9), (1, 0) }, 0],
        [Array.Empty<(int, int)>(), 0],
    ];

    [TestMethod]
    [DynamicData(nameof(SmallerBounds))]
    public void AViewWithFewerElements_HasAsManyAsItsBoundsSay((int, int)[] bounds, int expected)
    {
        var array = Longs();

        var view = View(array, bounds);

        Assert.AreEqual(expected, view.Length);
        Assert.IsNull(view.CellAt(expected), "an element past the view's bounds");
        Assert.IsTrue(view.TryCopyElementBytesTo(new byte[expected * sizeof(int)]), "the bytes of the view's elements alone");
        for (var index = 0; index < expected; index++)
        {
            Assert.AreEqual(index * 10L, LongAt(view, index));
        }

        Assert.AreEqual(Made, array.Length, "the array the view is of keeps its bounds");
    }

    [TestMethod]
    public void AViewWithMoreElementsThanTheViewItIsOf_HasThoseOfTheArrayBack()
    {
        var smaller = View(Longs(), (0, 2));

        var larger = View(smaller, (1, 6));

        Assert.AreEqual(6, larger.Length);
        Assert.AreEqual(5, larger.IndexOf([6]));
        Assert.AreEqual(50L, LongAt(larger, 5));
        Assert.AreEqual(3, smaller.Length);
    }

    [TestMethod]
    public void AViewWithMoreElementsThanTheViewItIsOf_KeepsTheCellsThatOneWasGiven()
    {
        var smaller = View(new VBResizableArrayValue([(0, Made - 1)], VBStringType.TypeInfo), (0, 2));
        var cell = new ValueBindingHandle(new VBStringValue("9").RuntimeValue);
        Assert.IsTrue(smaller.TrySetElementAt(1, cell));

        var larger = View(smaller, (0, Made - 1));

        Assert.AreSame(cell, larger.CellAt(1));
        Assert.IsNotNull(larger.CellAt(Made - 1));
    }

    public static IEnumerable<object[]> LargerBounds =>
    [
        [new[] { (0, Made) }],
        [new[] { (1, int.MaxValue), (1, int.MaxValue), (1, int.MaxValue) }],
    ];

    [TestMethod]
    [DynamicData(nameof(LargerBounds))]
    public void AViewWithMoreElementsThanTheArrayWasMadeWith_IsRefused((int, int)[] bounds)
    {
        var array = Longs();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => View(array, bounds));
    }

    [TestMethod]
    public void AVariantHeldInPlace_IsNotRead_PastTheBoundsOfAView()
    {
        var array = new VBResizableArrayValue([(0, Made - 1)], VBVariantType.TypeInfo);
        Assert.IsTrue(array.TryWriteVariantAt(2, VBLongType.TypeInfo, 20));
        Assert.IsTrue(array.TryWriteVariantAt(3, VBLongType.TypeInfo, 30));

        var view = View(array, (0, 2));

        Assert.IsTrue(view.TryReadVariantAt(2, out _, out var last));
        Assert.AreEqual(20L, last);
        Assert.IsFalse(view.TryReadVariantAt(3, out _, out _));
    }

    [TestMethod]
    public void AnotherElementType_IsOneWhoseElementsAreHeldTheSameWay()
    {
        const string name = "Colours";
        var uri = TestUri.TestModuleUserDefinedTypeUri(name);
        var symbol = new VBUserDefinedTypeMemberSymbol(uri, uri, name, ScopeKind.Module, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public);
        var colours = new VBEnumType(symbol);

        var view = Longs() with { ItemType = colours };

        Assert.AreEqual(colours, view.ItemType);
        Assert.AreEqual(30L, LongAt(view, 3));
    }

    [TestMethod]
    public void AnotherElementType_WhoseElementsAreHeldAnotherWay_IsRefused()
    {
        var strings = new VBResizableArrayValue([(0, 1)], VBStringType.TypeInfo);

        Assert.ThrowsExactly<ArgumentException>(() => Longs() with { ItemType = VBStringType.TypeInfo }, "bytes read as strings");
        Assert.ThrowsExactly<ArgumentException>(() => Longs() with { ItemType = VBSingleType.TypeInfo }, "bytes of the same width, encoded otherwise");
        Assert.ThrowsExactly<ArgumentException>(() => strings with { ItemType = VBVariantType.TypeInfo }, "cells of another type");
    }
}
