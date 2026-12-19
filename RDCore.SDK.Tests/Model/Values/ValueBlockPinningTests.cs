using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;
using System.Runtime.InteropServices;

namespace RDCore.Tests.Model.Values;

/// <summary>
/// A block made while <see cref="ValueBlock.PinsNewBlocks"/> is set holds its bytes where the garbage collector never moves them, so that an address of a
/// byte of a record or an array stays the address of that byte; a copy is a new block, pinned as the flow it is made in says; and a block made while it is
/// not set is as it always was.
/// </summary>
[TestClass]
public sealed class ValueBlockPinningTests
{
    private static VBUserDefinedType Udt(string name, params (string Name, VBType Type)[] fields)
    {
        var uri = TestUri.TestModuleUserDefinedTypeUri(name);
        var symbol = new VBUserDefinedTypeMemberSymbol(uri, uri, name, ScopeKind.Module, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public);
        return new VBUserDefinedType(symbol, [.. fields.Select(field =>
        {
            var fieldUri = TestUri.TestUserDefinedTypeMemberUri(field.Name, name);
            return new VBUserDefinedTypeFieldSymbol(fieldUri, fieldUri, field.Name, field.Type, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public);
        })]);
    }

    private static VBFixedSizeArrayValue NewLongs() => new([(0, 15)], VBLongType.TypeInfo);

    // the block of an array of Longs: made by the write of an element, as an array makes its block on first need.
    private static ValueBlock BlockOf(VBArrayValue array)
    {
        Assert.IsTrue(array.TryWriteElementAt(1, RecordFieldEncoding.Int32, 7, 0));
        return ((BlockBytesCell)array.CellAt(1)!).Block;
    }

    private static T Pinning<T>(Func<T> make)
    {
        ValueBlock.PinsNewBlocks = true;
        try
        {
            return make();
        }
        finally
        {
            ValueBlock.PinsNewBlocks = false;
        }
    }

    private static nint AddressOf(ValueBlock block) => Marshal.UnsafeAddrOfPinnedArrayElement(block.Bytes, 0);

    // collections that compact every generation, between allocations that leave room to move into.
    private static void CompactEverything()
    {
        for (var round = 0; round < 3; round++)
        {
            for (var garbage = 0; garbage < 1_000; garbage++)
            {
                _ = new byte[64];
            }

            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }
    }

    [TestMethod]
    public void TheBytesOfABlockMadeWhilePinning_StayAtTheirAddress_ThroughCompactingCollections()
    {
        var record = Pinning(() => new VBUserDefinedTypeValue(InvalidBindingHandle.Default, Udt("T", ("A", VBLongType.TypeInfo), ("B", VBDoubleType.TypeInfo))));
        var array = NewLongs();
        var elements = Pinning(() => BlockOf(array));
        var (recordAt, elementsAt) = (AddressOf(record.Block), AddressOf(elements));

        CompactEverything();

        Assert.IsTrue(record.Block.IsPinned);
        Assert.IsTrue(elements.IsPinned);
        Assert.AreEqual(recordAt, AddressOf(record.Block), "the record's bytes did not move");
        Assert.AreEqual(elementsAt, AddressOf(elements), "the array's bytes did not move");
        Assert.AreEqual(7, Marshal.ReadInt32(elementsAt, 4), "the element written is at its address");
        GC.KeepAlive(array);
    }

    // a runtime that never sets the switch makes the blocks it always made: whether they move is the collector's business, and is not asserted.
    [TestMethod]
    public void ABlockMadeWhileNotPinning_IsNotPinned()
    {
        Assert.IsFalse(ValueBlock.PinsNewBlocks, "the premise: the switch is off until it is set");
        Assert.IsFalse(new ValueBlock(RecordShape.Of(Udt("T", ("A", VBLongType.TypeInfo)))).IsPinned);
        Assert.IsFalse(BlockOf(NewLongs()).IsPinned);
    }

    // a copy is a new block of the flow it is made in: an assignment of an array or a record, and the block a ReDim Preserve makes, are pinned when they
    // are made while pinning, whether what they copy is or not.
    [TestMethod]
    public void ACopy_IsPinned_WhenMadeWhilePinning_WhateverItCopies()
    {
        var pinned = NewLongs();
        _ = Pinning(() => BlockOf(pinned));
        var unpinned = NewLongs();
        _ = BlockOf(unpinned);
        var udt = Udt("T", ("A", VBLongType.TypeInfo));
        var pinnedRecord = Pinning(() => new VBUserDefinedTypeValue(InvalidBindingHandle.Default, udt));
        var unpinnedRecord = new VBUserDefinedTypeValue(InvalidBindingHandle.Default, udt);

        Assert.IsFalse(BlockOf(pinned.DataCopy()).IsPinned, "an array's copy made while not pinning");
        Assert.IsTrue(Pinning(() => BlockOf(unpinned.DataCopy())).IsPinned, "an array's copy made while pinning");
        Assert.IsFalse(pinnedRecord.DataCopy().Block.IsPinned, "a record's copy made while not pinning");
        Assert.IsTrue(Pinning(() => unpinnedRecord.DataCopy()).Block.IsPinned, "a record's copy made while pinning");

        var preserved = Pinning(() =>
        {
            var resized = new VBResizableArrayValue([(0, 31)], VBLongType.TypeInfo);
            Assert.IsTrue(resized.TryPreserveFrom(unpinned));
            return resized;
        });
        Assert.IsTrue(((BlockBytesCell)preserved.CellAt(1)!).Block.IsPinned, "the block a ReDim Preserve makes while pinning");
        Assert.AreEqual(7, preserved.ElementAt(1)!.RuntimeValue.BoxedValue, "the preserved element");
    }

    // the switch is the flow's: code the setter starts sees it, and a flow that never set it does not.
    [TestMethod]
    public async Task TheSwitch_FlowsIntoWhatTheSetterStarts_AndNotIntoAnotherFlow()
    {
        var started = Pinning(() => Task.Run(() => ValueBlock.PinsNewBlocks));
        var other = Task.Run(() => ValueBlock.PinsNewBlocks);

        Assert.IsTrue(await started, "started while pinning");
        Assert.IsFalse(await other, "started after the switch was turned off");
    }
}
