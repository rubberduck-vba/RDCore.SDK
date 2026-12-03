using System.IO.Abstractions;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using RDCore.SDK.Extensibility;
using RDCore.SDK.Platform;
using RDCore.SDK.Server.Configuration;

namespace RDCore.Tests.Extensibility;

/// <summary>
/// The platform finds its extensions in their folders, and refuses one that fails validation with a warning that names it, and, when the server is
/// verbose, each validation flag it failed with, by name and number.
/// </summary>
[TestClass]
public sealed class ExtensionsClientDiscoverTests
{
    private const string Title = "Refused";
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateExtensionsFolder()
    {
        _root = Path.Combine(Path.GetTempPath(), "RDCore", $"discover-{Guid.NewGuid():N}");
        var folder = Directory.CreateDirectory(Path.Combine(_root, "Extensions", Title));
        var manifest = new ExtensionInfo
        {
            Name = $"{Title}.exe",
            Title = Title,
            Version = new Version(1, 0),
            Publisher = "",
            PublisherWebUrl = "",
            Description = "",
            FileHash = "",
            Capabilities = [],
        };
        File.WriteAllText(Path.Combine(folder.FullName, new ExtensionsOptions().Manifest), JsonSerializer.Serialize(manifest));
    }

    [TestCleanup]
    public void DeleteExtensionsFolder()
        => Directory.Delete(_root, recursive: true);

    private sealed class WarningLogger : ILogger<ExtensionsClient>
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }

    private string Discover(bool verbose)
    {
        var options = new SdkAppOptions();
        options.Server.Verbose = verbose;
        var environment = Substitute.For<IPlatformEnvironment>();
        environment.Resolve(options.Platform.Extensions.Path).Returns(Path.Combine(_root, "Extensions"));
        var fileSystem = new FileSystem();
        var logger = new WarningLogger();
        var client = new ExtensionsClient(Options.Create(options), new ExtensionManifestValidationService(Options.Create(options), fileSystem, environment),
            fileSystem, environment, logger);

        Assert.AreEqual(0, client.Discover().Count());
        return logger.Warnings.Single();
    }

    // the extension is not in the allowed list: it is refused, and named.
    [TestMethod]
    public void ARefusedExtension_IsNamedInTheWarning()
        => StringAssert.Contains(Discover(verbose: false), $"'{Title}.exe'");

    [TestMethod]
    public void AVerboseServer_WritesEachFlagByNameAndHexadecimalNumber()
        => StringAssert.Contains(Discover(verbose: true), $"[{ExtensionValidationFlags.NotAllowed}:02]");
}
