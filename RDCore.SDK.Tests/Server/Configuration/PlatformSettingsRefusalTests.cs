using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RDCore.SDK;
using RDCore.SDK.Client;
using RDCore.SDK.Platform;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Runtime;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;
using NSubstitute;
using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using OmniSharp.Extensions.LanguageServer.Protocol.Server;
using RDCore.SDK.Server.Services;
using RDCore.SDK.Server.Services.States;
using System.Globalization;
using System.IO.Abstractions.TestingHelpers;

namespace RDCore.Tests.Server.Configuration;

/// <summary>
/// A platform's settings file that can't be used is refused by every component: none of it applies, the policy in force says why no code runs, and nothing
/// takes that away.
/// </summary>
[TestClass]
public sealed class PlatformSettingsRefusalTests
{
    private const string NotJson = "{ not json";
    private const string BlocksNetwork = """{ "Configuration": { "Environment": { "ExecutionPolicy": { "Network": { "Mode": "Block" } } } } }""";

    private readonly MockFileSystem _files = new();

    private string SettingsPath => _files.Path.GetFullPath("/platform/platform-settings.json");

    private ConfigurationManager Configured(string content, FileShare share = FileShare.ReadWrite)
    {
        _files.AddFile(SettingsPath, new MockFileData(content) { AllowedFileShare = share });
        var configuration = new ConfigurationManager();
        configuration.AddPlatformSettingsFile(SettingsPath, SettingsSchema.Platform, _files, _ => { });
        return configuration;
    }

    // the policy a component's sessions run under, from the services its host registers.
    private static ExecutionPolicy PolicyOf(IConfiguration configuration)
    {
        using var services = new Registrations().Of(configuration);
        return services.GetRequiredService<RuntimeEnvironmentProfile>().ExecutionPolicy;
    }

    [TestMethod]
    [DataRow("", DisplayName = "an empty file")]
    [DataRow(NotJson, DisplayName = "text that is not JSON")]
    [DataRow("[]", DisplayName = "a list")]
    [DataRow("""{ "Configuration": { "Environment": { "AllowDllImports": true, "AllowDllImports": false } } }""", DisplayName = "a switch written twice")]
    [DataRow("""{ "Configuration": { "Environment": { "ExecutionPolicy": { "Network": { "Mode": "Blok" } } } } }""", DisplayName = "an unknown mode")]
    [DataRow("""{ "Configuration": { "Environment": { "ExecutionPolicy": { "LibraryImports": { "Rules": { "kernel32": { "Mod": "Block" } } } } } } }""",
        DisplayName = "a mistyped setting of a rule")]
    public void AComponent_WhoseSettingsFileCannotBeUsed_RunsNoCode_AndNamesTheFile(string content)
        => Assert.Contains(SettingsPath, PolicyOf(Configured(content)).RefusedSettings!.Message);

    [TestMethod]
    public void AComponent_WhoseSettingsFileCannotBeOpened_RunsNoCode_AndNamesTheFile()
        => Assert.Contains(SettingsPath, PolicyOf(Configured("{}", FileShare.None)).RefusedSettings!.Message);

    // a setting that restricts nothing keeps its default, whatever is wrong with it, and is said for the component's log; the rest of the file applies.
    [TestMethod]
    [DataRow("\"Analysis\": { \"DisabledDiagnostics\": \"RDC01001\" }", "Analysis:DisabledDiagnostics", DisplayName = "a text for a list")]
    [DataRow("\"Environment\": { \"Lcid\": \"0x0409\" }", "Environment:Lcid", DisplayName = "a text for a number")]
    [DataRow("\"Environment\": { \"Lcid\": 1036, \"Lcid\": 1040 }", "Environment:Lcid", DisplayName = "a setting written twice")]
    public void AComponent_WhoseSettingsFileHasAnotherSettingThatIsWrong_RunsCode_AndSaysWhichSetting(string section, string setting)
    {
        var configuration = Configured($$"""{ "Configuration": { "Environment": { "AnsiCodePage": 1251 }, {{section}} } }""");

        using var services = new Registrations().Of(configuration);

        var settings = services.GetRequiredService<IOptions<SdkAppOptions>>().Value;
        Assert.IsNull(settings.Environment.ExecutionPolicy.RefusedSettings);
        Assert.AreEqual(SdkEnvironmentOptions.DefaultLcid, settings.Environment.Lcid);
        Assert.IsEmpty(settings.Analysis.DisabledDiagnostics);
        Assert.AreEqual(1251, settings.Environment.AnsiCodePage);
        var said = PlatformSettingsConfiguration.LeftOutIn(configuration).Single().ToString();
        Assert.Contains(SettingsPath, said);
        Assert.Contains(setting, said);
    }

    [TestMethod]
    public void AComponent_WhoseSettingsFileIsReadOrNotThere_RunsCode()
    {
        Assert.IsNull(PolicyOf(Configured(BlocksNetwork)).RefusedSettings);

        var configuration = new ConfigurationManager();
        configuration.AddPlatformSettingsFile(_files.Path.GetFullPath("/elsewhere/platform-settings.json"), SettingsSchema.Platform, _files, _ => { });
        Assert.IsNull(PolicyOf(configuration).RefusedSettings);
    }

    [TestMethod]
    public void NoPartOfARefusedFile_Applies()
    {
        var configuration = Configured("""{ "Configuration": { "Environment": { "Lcid": 1036, "AllowDllImports": "no" } } }""");

        using var services = new Registrations().Of(configuration);

        Assert.AreEqual(SdkEnvironmentOptions.DefaultLcid, services.GetRequiredService<IOptions<SdkAppOptions>>().Value.Environment.Lcid);
    }

    // a layer above the file, as a command line is, that says every category is allowed, and that nothing was refused.
    [TestMethod]
    public void ALayerAboveTheFile_DoesNotTakeTheRefusalAway()
    {
        var configuration = Configured(NotJson);
        configuration.AddInMemoryCollection([
            new("Configuration:Environment:ExecutionPolicy:Network:Mode", "Allow"),
            new("Configuration:Environment:ExecutionPolicy:RefusedSettings", null),
            new("Configuration:Environment:AllowDllImports", "True"),
        ]);

        Assert.IsNotNull(PolicyOf(configuration).RefusedSettings);
    }

    [TestMethod]
    [DataRow(NotJson, FileShare.ReadWrite, DisplayName = "a file that is half saved")]
    [DataRow("", FileShare.ReadWrite, DisplayName = "a file that is empty")]
    [DataRow(BlocksNetwork, FileShare.None, DisplayName = "a file another program holds")]
    [DataRow("{}", FileShare.ReadWrite, DisplayName = "a file that stops blocking")]
    public void AFileThatChangesWhileAComponentRuns_LeavesItWhatItReadWhenItStarted(string changed, FileShare share)
    {
        var configuration = Configured(BlocksNetwork);
        _files.AddFile(SettingsPath, new MockFileData(changed) { AllowedFileShare = share });

        ((IConfigurationRoot)configuration).Reload();

        var policy = PolicyOf(configuration);
        Assert.IsNull(policy.RefusedSettings);
        Assert.AreEqual(ExecutionPolicyMode.Block, policy.Network.Mode);
    }

    [TestMethod]
    public void ARefusedFileThatIsCorrected_StaysRefused_UntilTheComponentStartsAgain()
    {
        var configuration = Configured(NotJson);
        _files.File.WriteAllText(SettingsPath, "{}");

        ((IConfigurationRoot)configuration).Reload();

        Assert.IsNotNull(PolicyOf(configuration).RefusedSettings);
    }

    [TestMethod]
    public void ThePolicyThatRunsNoCode_KeepsSayingSo_WhateverIsMadeOfIt()
    {
        var refused = PolicyOf(Configured(NotJson));

        Assert.IsNotNull(refused.Allowing(allowDllImports: true, allowAutomation: false).RefusedSettings);
        Assert.IsNotNull(refused.Stricter(ExecutionPolicy.Default).RefusedSettings);
        Assert.IsNotNull(ExecutionPolicy.Default.Stricter(refused).RefusedSettings);
        Assert.IsFalse(refused.IsPassThrough);
        Assert.AreEqual(refused.RefusedSettings!.Message,
            PlatformJson.Deserialize<ExecutionPolicy>(PlatformJson.Serialize(refused)).RefusedSettings?.Message);
    }

    // the file is read before the client says its language: the text is in the language the component has when it is shown.
    [TestMethod]
    public void TheMessage_IsInTheLanguageOfTheUserInterface_WhenItIsAskedFor()
    {
        var culture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            var refusal = PolicyOf(Configured(NotJson)).RefusedSettings!;
            var english = refusal.Message;

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-CA");

            Assert.AreNotEqual(english, refusal.Message);
            Assert.Contains(SettingsPath, refusal.Message);
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture;
        }
    }

    [TestMethod]
    [DataRow(CoreServerComponent.LanguageServer, true)]
    [DataRow(CoreServerComponent.EnvironmentHost, false)]
    [DataRow(CoreServerComponent.ParsingServer, false)]
    [DataRow(CoreServerComponent.Extension, false)]
    public void TheLanguageServer_TellsTheUser_AndNoOtherServerDoes(CoreServerComponent component, bool isTold)
    {
        using var services = new Registrations().Of(Configured(NotJson));
        var settings = services.GetRequiredService<IOptions<SdkAppOptions>>().Value;

        var refusal = settings.Environment.ExecutionPolicy.RefusedSettings!;
        Assert.AreEqual(isTold ? refusal.Message : null, RDCoreServerApp.RefusedSettingsMessage(component, settings));
    }

    [TestMethod]
    public void TheLanguageServer_TellsNothing_WhenTheFileWasRead()
        => Assert.IsNull(RDCoreServerApp.RefusedSettingsMessage(CoreServerComponent.LanguageServer, new SdkAppOptions()));

    [TestMethod]
    [DataRow(NotJson, 1, DisplayName = "a file that was refused")]
    [DataRow(BlocksNetwork, 0, DisplayName = "a file that was read")]
    public async Task TheEditor_IsShownTheRefusal_WhenItInitializesTheServer(string content, int shown)
    {
        using var services = new Registrations().Of(Configured(content));
        var settings = services.GetRequiredService<IOptions<SdkAppOptions>>();
        var client = Substitute.For<ILanguageServer>();

        await new ServerApp(settings).HandleLanguageServerInitializeAsync(client, new InitializeParams(), CancellationToken.None);

        var messages = client.Window.ReceivedCalls().SelectMany(call => call.GetArguments()).OfType<ShowMessageParams>().ToList();
        Assert.HasCount(shown, messages);
        Assert.IsTrue(messages.All(message => message.Type == MessageType.Error
            && message.Message == settings.Value.Environment.ExecutionPolicy.RefusedSettings!.Message));
    }

    private sealed class ServerApp(IOptions<SdkAppOptions> options) : RDCoreServerApp(
        options,
        Substitute.For<IServerStateProvider>(),
        Substitute.For<IHealthCheckService<RDCoreServerApp>>(),
        Substitute.For<ILanguageServerProtocolTransportLayer>(),
        Substitute.For<ILogger<RDCoreServerApp>>())
    {
        public override CoreServerComponent PlatformComponent => CoreServerComponent.LanguageServer;

        protected override void ConfigureHandlers(IRDCoreLSPHandlerConfigurationBuilder builder) { }

        protected override void RegisterServerCapabilities(ILanguageServer server, ClientCapabilities clientCapabilities) { }
    }

    // the services a component's host registers, with no host built and nothing started.
    private sealed class Registrations : AppHost<NoApp>
    {
        public ServiceProvider Of(IConfiguration configuration)
        {
            var services = new ServiceCollection();
            ConfigureExternalServices(services, configuration);
            return services.BuildServiceProvider();
        }

        protected override void Configure(IConfigurationBuilder configuration, IServiceCollection services, string[] args) { }
    }

    internal sealed class NoApp : IRDCoreApp
    {
        public CoreServerComponent PlatformComponent => CoreServerComponent.LanguageServer;

        public Task RunAsync(IServiceProvider provider, string[] args) => Task.CompletedTask;

        public void LogIfEnabled(LogLevel logLevel, string message) { }

        public void Dispose() { }
    }
}
