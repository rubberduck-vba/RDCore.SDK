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
    public void ATextWritten_IsNotEqualToAnotherText_NorToItsCharactersAndATrailingByte()
    {
        var written = new ValueBindingHandle(new VBRuntimeValue<int>(1));
        written.StoreText("A");

        Assert.AreNotEqual(new ValueBindingHandle(new VBRuntimeValue<string>("a")), written);
        Assert.AreNotEqual(new ValueBindingHandle(VBRuntimeByteStringValue.FromBytes([0x41, 0x00, 0x42])), written);
        Assert.AreNotEqual(written, new ValueBindingHandle(VBRuntimeByteStringValue.FromBytes([0x41, 0x00, 0x42])));
    }
}
