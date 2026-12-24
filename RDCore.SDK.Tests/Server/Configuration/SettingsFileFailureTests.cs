using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using NSubstitute;
using RDCore.SDK.Server.Configuration;

namespace RDCore.Tests.Server.Configuration;

/// <summary>
/// A settings file that cannot be loaded is one line that names it, under the framework's own loading of an in-memory file.
/// </summary>
[TestClass]
public sealed class SettingsFileFailureTests
{
    private const string Name = "appsettings.json";

    private static void Load(Func<Stream> open)
    {
        var file = Substitute.For<IFileInfo>();
        file.Exists.Returns(true);
        file.PhysicalPath.Returns((string?)null);
        file.CreateReadStream().Returns(_ => open());
        var files = Substitute.For<IFileProvider>();
        files.GetFileInfo(Name).Returns(file);

        var configuration = new ConfigurationManager();
        configuration.SetFileLoadExceptionHandler(SettingsFileFailure.Refuse);
        configuration.AddJsonFile(files, Name, optional: false, reloadOnChange: false);
    }

    private static void Load(string content) => Load(() => new MemoryStream(Encoding.UTF8.GetBytes(content)));

    private static string Failure<TException>(Action load) where TException : Exception
    {
        var failure = Assert.ThrowsExactly<TException>(load);
        Assert.IsTrue(SettingsFileFailure.Is(failure));
        Assert.Contains(Name, failure.Message);
        Assert.DoesNotContain("\n", failure.Message);
        return failure.Message;
    }

    [TestMethod]
    [DataRow("{\n  \"a\": 1 \"b\": 2\n}", "2", DisplayName = "a missing comma")]
    [DataRow("{\n\n  \"a\": ", "3", DisplayName = "a file cut off")]
    [DataRow("", "1", DisplayName = "an empty file")]
    public void AFileThatIsNotJson_IsNamed_WithItsLine(string content, string line)
    {
        var message = Failure<InvalidDataException>(() => Load(content));

        Assert.Contains(line, message[(message.IndexOf(Name, StringComparison.Ordinal) + Name.Length)..]);
    }

    [TestMethod]
    [DataRow("""{ "a": 1, "a": 2 }""", DisplayName = "a setting written twice")]
    [DataRow("[]", DisplayName = "a list at the root")]
    public void AFileThatCannotBeSettings_IsNamed(string content)
    {
        var message = Failure<InvalidDataException>(() => Load(content));

        Assert.AreEqual(SettingsFileFailure.Of(Name, new InvalidDataException("", new FormatException()))!.Message, message);
    }

    [TestMethod]
    public void AFileAnotherProcessHolds_IsNamed() => Failure<IOException>(() => Load(() => throw new IOException("held")));

    [TestMethod]
    public void AFileThatMayNotBeRead_IsNamed() => Failure<UnauthorizedAccessException>(() => Load(() => throw new UnauthorizedAccessException("denied")));

    [TestMethod]
    public void AFileWithCommentsAndATrailingComma_Loads() => Load("""
        // read as the platform reads it
        { "a": 1, }
        """);

    [TestMethod]
    public void AnotherFailure_IsLeftAsItIs() => Assert.IsNull(SettingsFileFailure.Of(Name, new InvalidOperationException()));
}
