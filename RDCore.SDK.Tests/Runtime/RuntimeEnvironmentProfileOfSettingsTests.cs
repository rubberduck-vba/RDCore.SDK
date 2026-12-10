using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RDCore.SDK;
using RDCore.SDK.Client;
using RDCore.SDK.Platform;
using RDCore.SDK.Runtime;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;
using RDCore.SDK.Workspace;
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
        var folder = Directory.CreateTempSubdirectory("rdcore-vbp-code-page-").FullName;
        try
        {
            var inCyrillic = CodePagesEncodingProvider.Instance.GetEncoding(1251)!.GetBytes("Name=\"Флот\"\r\n");
            await File.WriteAllBytesAsync(Path.Combine(folder, "Flotte.vbp"), inCyrillic);
            LoadingApp.Folder = folder;

            Assert.AreEqual(0, await new LoadingAppHost().RunAsync([]));

            Assert.AreNotEqual(1251, LoadingApp.CodePageWhenMade, "the component is to start in another code page");
            Assert.AreEqual("Флот", LoadingApp.Name);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private sealed class LoadingAppHost : AppHost<LoadingApp>
    {
        protected override void Configure(IConfigurationBuilder configuration, IServiceCollection services, string[] args) { }
    }

    internal sealed class LoadingApp(IOptions<SdkAppOptions> options, IProjectFileLoader loader) : IRDCoreApp
    {
        public static string Folder { get; set; } = string.Empty;
        public static int CodePageWhenMade { get; private set; }
        public static string? Name { get; private set; }

        public CoreServerComponent PlatformComponent => CoreServerComponent.LanguageServer;

        public async Task RunAsync(IServiceProvider provider, string[] args)
        {
            CodePageWhenMade = options.Value.Environment.AnsiCodePage;
            options.Value.Environment.AnsiCodePage = 1251;
            Name = (await loader.LoadOrSynthesizeAsync(Folder, SupportedLanguages.VB6)).ProjectInfo.Name;
        }

        public void LogIfEnabled(LogLevel logLevel, string message) { }

        public void Dispose() { }
    }
}
