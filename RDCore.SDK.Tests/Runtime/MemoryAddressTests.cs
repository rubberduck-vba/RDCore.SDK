using RDCore.SDK.Runtime.Shared;

namespace RDCore.Tests.Runtime;

/// <summary>
/// An address is 64 bits wide: it holds an address of the process's memory beyond 32 bits, and its arithmetic and its text keep every bit.
/// </summary>
[TestClass]
public sealed class MemoryAddressTests
{
    // an address of the process on a 64-bit platform is above the 32-bit range; one the session's arithmetic steps over int.MaxValue is too.
    [TestMethod]
    [DataRow(0x7FFF_FFFFL, 1L, 0x8000_0000L, DisplayName = "steps over int.MaxValue")]
    [DataRow(0x0000_7FF6_1234_0000L, 0x18L, 0x0000_7FF6_1234_0018L, DisplayName = "an address of a 64-bit process")]
    [DataRow(0x1_0000_0000L, -1L, 0xFFFF_FFFFL, DisplayName = "a negative offset steps back under 4 GB")]
    public void AnAddressPlusAnOffset_KeepsEveryBit_AndMinusTheOffsetIsTheAddressAgain(long start, long offset, long expected)
    {
        var address = new MemoryAddress(start);

        Assert.AreEqual(expected, (address + offset).Value);
        Assert.AreEqual(address, address + offset - offset);
    }

    [TestMethod]
    public void AnOffsetFromAnInt_StepsAsALong()
    {
        var address = new MemoryAddress(int.MaxValue);
        var offset = 1;

        Assert.AreEqual(int.MaxValue + 1L, (address + offset).Value);
    }

    [TestMethod]
    [DataRow(0x10000L, "10000")]
    [DataRow(0x0000_7FF6_1234_0018L, "7FF612340018")]
    [DataRow(-1L, "FFFFFFFFFFFFFFFF")]
    public void TheText_IsTheValueInHexadecimal_ANegativeOneAsItsTwosComplement(long value, string expected)
        => Assert.AreEqual(expected, new MemoryAddress(value).ToString());

    [TestMethod]
    public void TwoAddresses_AreEqual_OnlyWhenEveryBitIs()
    {
        Assert.AreEqual(new MemoryAddress(0x1_0000_0010L), new MemoryAddress(0x1_0000_0010L));
        Assert.AreNotEqual(new MemoryAddress(0x1_0000_0010L), new MemoryAddress(0x10L), "an address differs from one that equals its low 32 bits");
        Assert.AreEqual(MemoryAddress.Zero, new MemoryAddress(0L));
    }
}
