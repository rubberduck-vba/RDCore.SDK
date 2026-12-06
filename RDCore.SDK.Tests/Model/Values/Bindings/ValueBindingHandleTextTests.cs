using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Runtime;

namespace RDCore.Tests.Model.Values.Bindings;

/// <summary>
/// A <c>String</c> written into a <see cref="ValueBindingHandle"/> as its text (<see cref="ValueBindingHandle.StoreText"/>): its value is made when it is
/// first read, and is the <c>String</c>'s identity until the next write, as <strong>MS-VBA</strong> makes one <c>BSTR</c> per assignment (MS-VBAL
/// §5.4.3.8). What <c>StrPtr</c> gives is told by that identity.
/// </summary>
[TestClass]
[TestCategory("MS-VBAL 5.4.3.8 Let statement")]
public sealed class ValueBindingHandleTextTests
{
    [TestMethod]
    public void ATextWritten_IsTheSameValueAtEachReadUntilTheNextWrite()
    {
        var handle = new ValueBindingHandle(new VBRuntimeValue<string>("a"));
        handle.StoreText("b");

        var first = handle.Value;

        Assert.AreSame(first, handle.Value);
        Assert.AreEqual("b", ((VBRuntimeValue<string>)first).StoredValue);
    }

    // what a text written saves: the value that holds it is made only when it is read, so a write read only as its text allocates nothing. The first write
    // and read run before the count, so that what the runtime allocates once for the methods is not counted.
    [TestMethod]
    public void ATextWritten_AndReadAsItsText_AllocatesNothing()
    {
        var handle = new ValueBindingHandle(new VBRuntimeValue<string>("a"));
        handle.StoreText("b");
        _ = handle.TryGetText(out _);

        var before = GC.GetAllocatedBytesForCurrentThread();
        handle.StoreText("c");
        var read = handle.TryGetText(out var text);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsTrue(read);
        Assert.AreEqual("c", text);
        Assert.AreEqual(0, allocated);
    }

    // every value of every type is held in a handle: the text a handle holds shares the field of its value, so the handle stays four words (a header of
    // two, the value or the text, and whether it is known). The first one is made before the count, so that what the runtime allocates once is not counted.
    [TestMethod]
    public void AHandle_IsFourWordsLong()
    {
        IRuntimeValue value = new VBRuntimeValue<int>(1);
        _ = new ValueBindingHandle(value);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var handle = new ValueBindingHandle(value);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        GC.KeepAlive(handle);
        Assert.AreEqual(4 * IntPtr.Size, allocated);
    }

    // a read and a write on two threads (a statement run at a stop runs beside reads of the variables), interleaved by hand: the read saw the text t1,
    // and publishes the value it made of it only if the handle still holds that very text.
    [TestMethod]
    public void ARead_PublishesTheValueItMade_WhenNothingWroteSince()
    {
        object? state = "t1";

        var read = ValueBindingHandle.ValueOf(ref state, "t1");

        Assert.AreSame(read, state);
        Assert.AreEqual("t1", ((VBRuntimeValue<string>)read).StoredValue);
    }

    [TestMethod]
    public void ARead_NeverStoresOverAWriteMadeSince()
    {
        object? state = "t2";

        var read = ValueBindingHandle.ValueOf(ref state, "t1");

        Assert.AreEqual("t2", state, "the text written after the read saw t1 is still the handle's");
        Assert.AreEqual("t1", ((VBRuntimeValue<string>)read).StoredValue);
    }

    [TestMethod]
    public void ARead_ThatAnotherReadBeat_ReturnsTheValueThatReadMade()
    {
        IRuntimeValue other = new VBRuntimeValue<string>("t1");
        object? state = other;

        var read = ValueBindingHandle.ValueOf(ref state, "t1");

        Assert.AreSame(other, read);
        Assert.AreSame(other, state);
    }

    [TestMethod]
    public void ATextWrittenAgain_IsAnotherValue_EvenOfTheSameText()
    {
        var handle = new ValueBindingHandle(new VBRuntimeValue<string>("a"));
        handle.StoreText("b");
        var first = handle.Value;

        handle.StoreText("b");

        Assert.AreNotSame(first, handle.Value);
        Assert.AreEqual(first, handle.Value);
    }

    // s = s: the value read, stored again where it is, is a copy, as for a value that was never a text written.
    [TestMethod]
    public void ATextWritten_ThenStoredWhereItIs_IsACopy()
    {
        var handle = new ValueBindingHandle(new VBRuntimeValue<string>("a"));
        handle.StoreText("b");
        var read = handle.Value;

        handle.Store(read, isKnown: true);

        Assert.AreNotSame(read, handle.Value);
        CollectionAssert.AreEqual(VBRuntimeByteStringValue.BytesOf(read), VBRuntimeByteStringValue.BytesOf(handle.Value));
    }

    [TestMethod]
    [DataRow("b", DisplayName = "a text")]
    [DataRow(null, DisplayName = "vbNullString")]
    public void ATextWritten_IsReadAsItsText_AndIsKnown(string? text)
    {
        var handle = new ValueBindingHandle(new VBRuntimeValue<int>(1));
        handle.Forget();
        handle.StoreText(text);

        Assert.IsTrue(handle.TryGetText(out var held));
        Assert.AreEqual(text, held);
        Assert.IsTrue(handle.IsKnown);
        Assert.AreEqual(new VBRuntimeValue<string>(text!), handle.Value);
    }

    [TestMethod]
    public void AValueStoredAfterAText_IsTheValue()
    {
        var handle = new ValueBindingHandle(new VBRuntimeValue<string>("a"));
        handle.StoreText("b");
        var stored = VBRuntimeByteStringValue.FromBytes([0x41]);

        handle.Store(stored, isKnown: true);

        Assert.AreSame(stored, handle.Value);
        Assert.IsFalse(handle.TryGetText(out _), "a String held as bytes is not a text TryGetText gives");
    }

    // a text whose value is not made yet is equal to, and hashes as, a handle holding the value made of it: equality never depends on whether it was read.
    [TestMethod]
    public void ATextWritten_IsEqualToAValueOfTheSameText_WhetherOrNotItWasRead()
    {
        var written = new ValueBindingHandle(new VBRuntimeValue<int>(1));
        written.StoreText("b");
        var held = new ValueBindingHandle(new VBRuntimeValue<string>("b"));

        Assert.AreEqual(held, written);
        Assert.AreEqual(written, held);
        Assert.AreEqual(held.GetHashCode(), written.GetHashCode());
        _ = written.Value;
        Assert.AreEqual(held, written);
        Assert.AreEqual(held.GetHashCode(), written.GetHashCode());
    }

    [TestMethod]
    [DataRow("b", "b", true, DisplayName = "the same text")]
    [DataRow("b", "B", false, DisplayName = "another text")]
    [DataRow(null, null, true, DisplayName = "vbNullString")]
    [DataRow(null, "", false, DisplayName = "vbNullString and the zero-length string")]
    public void TwoTextsWritten_AreEqualWhenTheirTextsAre(string? left, string? right, bool equal)
    {
        var written = new ValueBindingHandle(new VBRuntimeValue<int>(1));
        written.StoreText(left);
        var other = new ValueBindingHandle(new VBRuntimeValue<int>(2));
        other.StoreText(right);

        Assert.AreEqual(equal, written.Equals(other));
        Assert.AreEqual(equal, other.Equals(written));
        if (equal)
        {
            Assert.AreEqual(written.GetHashCode(), other.GetHashCode());
        }
    }

    [TestMethod]
    public void ATextWritten_IsNotEqualToAnotherText_NorToItsCharactersAndATrailingByte()
    {
        var written = new ValueBindingHandle(new VBRuntimeValue<int>(1));
        written.StoreText("A");

        Assert.AreNotEqual(new ValueBindingHandle(new VBRuntimeValue<string>("a")), written);
        Assert.AreNotEqual(new ValueBindingHandle(VBRuntimeByteStringValue.FromBytes([0x41, 0x00, 0x42])), written);
        Assert.AreNotEqual(written, new ValueBindingHandle(VBRuntimeByteStringValue.FromBytes([0x41, 0x00, 0x42])));
    }
}
