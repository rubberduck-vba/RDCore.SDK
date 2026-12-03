using RDCore.SDK.Runtime;
using RDCore.SDK.Workspace;
using System.Text;

namespace RDCore.Tests.Runtime;

/// <summary>
/// The one place a configured code page becomes an encoding: the environment's (<see cref="RuntimeEnvironmentProfile.AnsiEncoding"/>) and the module files'
/// (<see cref="ModuleFileText"/>) are the same, and a code page no encoding has is refused by both.
/// </summary>
[TestClass]
public sealed class CodePageEncodingTests
{
    private static RuntimeEnvironmentProfile ProfileOf(int codePage)
        => new(Is64Bit: true, Lcid: 1033, AnsiCodePage: codePage, SupportsOptionCompareDatabase: false);

    [TestMethod]
    [DataRow(1252, DisplayName = "Western, a Windows code page")]
    [DataRow(1251, DisplayName = "Cyrillic, a Windows code page")]
    [DataRow(65001, DisplayName = "UTF-8, built in")]
    [DataRow(20127, DisplayName = "US-ASCII, built in")]
    [DataRow(28591, DisplayName = "Latin-1, built in")]
    public void TheEnvironmentsEncoding_IsTheConfiguredCodePages(int codePage)
        => Assert.AreEqual(codePage, ProfileOf(codePage).AnsiEncoding.CodePage);

    [TestMethod]
    public void UTF8_ReadsAndWritesUTF8_WithNoByteOrderMark()
    {
        var encoding = ProfileOf(65001).AnsiEncoding;

        Assert.AreEqual("é", encoding.GetString([0xC3, 0xA9]));
        Assert.AreEqual(0, encoding.GetPreamble().Length);
    }

    // the byte 0xE9 is not an ASCII character: the environment's US-ASCII replaces it, and a module file in it is not read back as it was.
    [TestMethod]
    public void AModuleFile_IsReadInTheSameEncoding_AsTheEnvironmentsText()
    {
        Assert.AreEqual("?", ProfileOf(20127).AnsiEncoding.GetString([0xE9]));

        var read = ModuleFileText.Decode([0x41, 0xE9, 0x22], 20127);

        Assert.AreEqual(20127, read.Encoding.CodePage);
        Assert.IsFalse(read.IsLossless);
    }

    [TestMethod]
    public void AnEnvironmentConfiguredWithACodePageNoEncodingHas_IsRefused_NamingIt()
    {
        var refused = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ProfileOf(1));
        var copied = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ProfileOf(1252) with { AnsiCodePage = 2 });

        Assert.AreEqual((1, 2), (refused.ActualValue, copied.ActualValue));
    }

    // 0 would follow the machine; UTF-16 and UTF-32 are encodings, but no ANSI code page is one.
    [TestMethod]
    [DataRow(0, DisplayName = "the machine's own")]
    [DataRow(1200, DisplayName = "UTF-16")]
    [DataRow(12000, DisplayName = "UTF-32")]
    public void AnEnvironmentConfiguredWithACodePageThatIsNotAnAnsiOne_IsRefused_NamingIt(int codePage)
        => Assert.AreEqual(codePage, Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ProfileOf(codePage)).ActualValue);
}
