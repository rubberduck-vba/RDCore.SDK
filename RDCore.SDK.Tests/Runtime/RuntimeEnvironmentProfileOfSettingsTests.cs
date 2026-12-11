using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RDCore.SDK;
using RDCore.SDK.Client;
using RDCore.SDK.Platform;
using RDCore.SDK.Runtime;
using RDCore.SDK.Runtime.Libraries;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;
using RDCore.SDK.Workspace;
using System.IO.Abstractions.TestingHelpers;
using System.Text;

namespace RDCore.Tests.Runtime;

/// <summary>
/// A component's runtime environment is built from its settings as they stand. A workspace's settings file can set the environment and the language, and a
/// component takes the settings of the folder its client opens: what it builds or reads once the client has named the workspace is that workspace's.
/// </summary>
[TestClass]
public sealed class RuntimeEnvironmentProfileOfSettingsTests
{
    [TestMethod]
    [DataRow(null, "vb6", DisplayName = "no language given: the workspace's")]
    [DataRow("basic", "basic", DisplayName = "a language given wins over the workspace's")]
    public void TheProfileOfTheSettings_IsInTheirEnvironment_AndTheirWorkspacesLanguage(string? given, string expected)
    {
        var options = new SdkAppOptions();
        options.Workspace.Language = "vb6";
        options.Environment.Lcid = 1036;
        options.Environment.AnsiCodePage = 1251;

        var profile = RuntimeEnvironmentProfile.Of(options, given is null ? null : SupportedLanguages.Get(given));

        Assert.AreEqual(expected, profile.Language.Id);
        Assert.AreEqual(1036, profile.Lcid);
        Assert.AreEqual(1251, profile.AnsiCodePage);
    }

    // the folder's settings change the code page after the loader is made: the project file is read in the code page the settings say when it is read.
    [TestMethod]
    public async Task TheComponentsProjectFileLoader_ReadsAVbpInTheCodePageTheSettingsSayWhenItIsRead()
    {
        var root = Path.Combine(Path.GetTempPath(), "rdcore-vbp-code-page");
        var fileSystem = new MockFileSystem();
        var inCyrillic = CodePagesEncodingProvider.Instance.GetEncoding(1251)!.GetBytes("Name=\"Флот\"\r\n");
        fileSystem.AddFile(Path.Combine(root, "Flotte.vbp"), new MockFileData(inCyrillic));
        using var services = new Registrations().Of(fileSystem);
        var loader = services.GetRequiredService<IProjectFileLoader>();
        var options = services.GetRequiredService<IOptions<SdkAppOptions>>().Value;
        Assert.AreNotEqual(1251, options.Environment.AnsiCodePage, "the component is to start in another code page");

        options.Environment.AnsiCodePage = 1251;

        Assert.AreEqual("Флот", (await loader.LoadOrSynthesizeAsync(root, SupportedLanguages.VB6)).ProjectInfo.Name);
    }

    // the services a component's host registers, as it registers them when it runs, with no host built and nothing started; its files in memory, and no
    // library to describe.
    private sealed class Registrations : AppHost<NoApp>
    {
        public ServiceProvider Of(MockFileSystem fileSystem)
        {
            var services = new ServiceCollection();
            ConfigureExternalServices(services, new ConfigurationManager());
            return services.AddSingleton<System.IO.Abstractions.IFileSystem>(fileSystem).BuildServiceProvider();
        }

        protected override void Configure(IConfigurationBuilder configuration, IServiceCollection services, string[] args) { }

        protected override ILibrarySource LibrarySource(IServiceProvider provider, ILibrarySource symbols) => new CompositeLibrarySource();
    }

    internal sealed class NoApp : IRDCoreApp
    {
        public CoreServerComponent PlatformComponent => CoreServerComponent.LanguageServer;

        public Task RunAsync(IServiceProvider provider, string[] args) => Task.CompletedTask;

        public void LogIfEnabled(LogLevel logLevel, string message) { }

        public void Dispose() { }
    }
}
