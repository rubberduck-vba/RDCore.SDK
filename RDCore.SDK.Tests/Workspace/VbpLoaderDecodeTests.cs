using System.IO.Abstractions.TestingHelpers;
using System.Text;
using RDCore.SDK.Runtime.Libraries;
using RDCore.SDK.Workspace;

namespace RDCore.Tests.Workspace;

/// <summary>
/// A <c>.vbp</c> the loader reads as the modules it lists are read: in the environment's code page, or as UTF-8 when it is, or in the encoding its byte
/// order mark says.
/// </summary>
[TestClass]
public sealed class VbpLoaderDecodeTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "rdcore-vbp-decode-ws");

    private const string Vbp = "Type=Exe\r\nModule=Flotte; Flotte.bas\r\nName=\"Flotte à voile\"\r\n";

    private static byte[] BytesOf(string encoding) => encoding switch
    {
        "utf-8" => new UTF8Encoding(false).GetBytes(Vbp),
        "utf-8 bom" => [0xEF, 0xBB, 0xBF, .. new UTF8Encoding(false).GetBytes(Vbp)],
        "windows-1252" => CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes(Vbp),
        _ => throw new ArgumentOutOfRangeException(nameof(encoding)),
    };

    private static Task<ProjectFile> LoadAsync(byte[] vbp, int ansiCodePage)
    {
        var fs = new MockFileSystem();
        fs.AddFile(Path.Combine(Root, "Flotte.vbp"), new MockFileData(vbp));
        return new ProjectFileLoader(fs, new CompositeLibrarySource(), ansiCodePage).LoadOrSynthesizeAsync(Root, SupportedLanguages.VB6);
    }

    [TestMethod]
    [DataRow("windows-1252", DisplayName = "in the environment's code page")]
    [DataRow("utf-8", DisplayName = "valid UTF-8, with no byte order mark")]
    [DataRow("utf-8 bom", DisplayName = "with a byte order mark")]
    public async Task AVbp_IsReadAsItsModulesAre(string encoding)
    {
        var project = (await LoadAsync(BytesOf(encoding), ModuleFileText.DefaultAnsiCodePage)).ProjectInfo;

        Assert.AreEqual("Flotte à voile", project.Name);
        Assert.AreEqual("Flotte.bas", project.Modules.Single().RelativeUri);
    }

    // the same bytes are other letters in another code page: the environment's says which.
    [TestMethod]
    public async Task AVbpInAnsi_IsReadInTheEnvironmentsCodePage()
    {
        var bytes = CodePagesEncodingProvider.Instance.GetEncoding(1251)!.GetBytes("Name=\"Флот\"\r\n");

        Assert.AreEqual("Флот", (await LoadAsync(bytes, 1251)).ProjectInfo.Name);
    }

    [TestMethod]
    public async Task ACodePageNoEncodingHas_IsRefused()
        => await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => LoadAsync(BytesOf("windows-1252"), 1));
}
