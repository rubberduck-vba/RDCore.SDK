using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RDCore.SDK;
using RDCore.SDK.Client;
using RDCore.SDK.Platform;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;

namespace RDCore.Tests.Server;

/// <summary>
/// Integration tests: the configuration <see cref="AppHost{TApp}"/> builds has its layers in one order, from the platform's settings file to the
/// command line, and <see cref="ApplicationSettingsConfiguration.Read"/> gives the same configuration with no host. A setting only the platform sets is the
/// platform's file's, or its default, whatever another layer says of it.
/// </summary>
/// <remarks>
/// These write real files, set environment variables and run real hosts. The application's own folder and the user's are temporary ones, which the whole test
/// process has while a test runs, as it has the environment variables and the platform's settings file: these run on their own.
/// </remarks>
[TestClass]
[TestCategory("Slow")]
[DoNotParallelize]
public sealed class AppHostConfigurationLayersTests
{
    private const string BaseDirectory = "APP_CONTEXT_BASE_DIRECTORY";
    private const string Setting = "Configuration:Server:HealthCheckIntervalSeconds";
    private const string PlatformSetting = "Configuration:Audit:Capacity";
    private const string Application = "Layers";

    // each layer, from the lowest, and the value it says: a value says which layer it is from.
    private static readonly (string Layer, string Value)[] Layers =
    [
        ("DOTNET_ environment", "1"),
        ("platform file", "2"),
        ("appsettings.json", "3"),
        ("appsettings.Production.json", "4"),
        ("user file", "5"),
        (Application + ".settings.json", "6"),
        (Application + ".settings.Production.json", "7"),
        ("environment", "8"),
        ("command line", "9"),
    ];

    // what puts the process back, the last done first: each step of a test adds its own as it is taken, so that what the test did not do is not undone.
    private readonly Stack<Action> _undo = new();
    private string _folder = null!;

    private static string PlatformFile => PlatformEnvironment.Default.SettingsPath;

    [TestInitialize]
    public void MakeTheProcessesFoldersTemporary()
    {
        Assert.IsFalse(File.Exists(PlatformFile), $"a test leaves the platform's settings file of the test process alone: {PlatformFile}");
        _folder = Path.Combine(Path.GetTempPath(), "RDCore", "configuration-layers", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_folder, "app"));
        _undo.Push(() => Directory.Delete(_folder, recursive: true));
        Directory.CreateDirectory(Path.Combine(_folder, "user"));

        var baseDirectory = AppContext.GetData(BaseDirectory);
        AppContext.SetData(BaseDirectory, Path.Combine(_folder, "app") + Path.DirectorySeparatorChar);
        _undo.Push(() => AppContext.SetData(BaseDirectory, baseDirectory));
        SetVariable(PlatformEnvironment.UserDataEnvironmentVariable, Path.Combine(_folder, "user"));
        SetVariable("DOTNET_ENVIRONMENT", "Production");
        SetVariable("DOTNET_APPLICATIONNAME", Application);
        LayersApp.Configuration = null;
    }

    [TestCleanup]
    public void PutTheProcessBack()
    {
        while (_undo.TryPop(out var undo))
        {
            undo();
        }
    }

    private void SetVariable(string name, string value)
    {
        var before = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
        _undo.Push(() => Environment.SetEnvironmentVariable(name, before));
    }

    // has a layer say its value, and a capacity of the audit log, which only the platform sets: 16 in the platform's file, and 1 in any other.
    private void Say(string layer, string value, List<string> commandLine)
    {
        switch (layer)
        {
            case "DOTNET_ environment":
                SetVariable("DOTNET_Configuration__Server__HealthCheckIntervalSeconds", value);
                SetVariable("DOTNET_Configuration__Audit__Capacity", "1");
                break;
            case "platform file":
                _undo.Push(() => File.Delete(PlatformFile));
                Write(PlatformFile, value, capacity: 16);
                break;
            case "user file": Write(UserSettingsStore.PathIn(PlatformEnvironment.Default), value, capacity: 1); break;
            case "environment":
                SetVariable("Configuration__Server__HealthCheckIntervalSeconds", value);
                SetVariable("Configuration__Audit__Capacity", "1");
                break;
            case "command line":
                commandLine.AddRange(["--healthcheck-interval", value, $"--{PlatformSetting}=1"]);
                break;
            case var file when file.EndsWith(".json", StringComparison.Ordinal): Write(Path.Combine(_folder, "app", file), value, capacity: 1); break;
            default: throw new ArgumentOutOfRangeException(nameof(layer), layer, null);
        }
    }

    private static void Write(string path, string value, int capacity)
        => File.WriteAllText(path, $$"""{ "Configuration": { "Server": { "HealthCheckIntervalSeconds": {{value}} }, "Audit": { "Capacity": {{capacity}} } } }""");

    private static async Task<IReadOnlyDictionary<string, string?>> ConfigurationOfTheHostAsync(IEnumerable<string> commandLine)
    {
        using var host = new LayersAppHost();
        Assert.AreEqual(0, await host.RunAsync([.. commandLine]));
        return LayersApp.Configuration ?? throw new InvalidOperationException("The application did not run.");
    }

    // the layers up to one, which is then the one that says it: each layer is above every one before it.
    [TestMethod]
    [DataRow("DOTNET_ environment")]
    [DataRow("platform file")]
    [DataRow("appsettings.json")]
    [DataRow("appsettings.Production.json")]
    [DataRow("user file")]
    [DataRow(Application + ".settings.json")]
    [DataRow(Application + ".settings.Production.json")]
    [DataRow("environment")]
    [DataRow("command line")]
    public async Task ASetting_IsTheHighestLayersThatSaysIt(string highest)
    {
        List<string> commandLine = [];
        foreach (var (layer, value) in Layers.Take(Array.FindIndex(Layers, each => each.Layer == highest) + 1))
        {
            Say(layer, value, commandLine);
        }

        var configuration = await ConfigurationOfTheHostAsync(commandLine);

        Assert.AreEqual(Layers.Single(layer => layer.Layer == highest).Value, configuration[Setting]);
    }

    [TestMethod]
    [DataRow(true, "16", DisplayName = "the platform's file's")]
    [DataRow(false, "4096", DisplayName = "its default, where the platform's file does not say it")]
    public async Task ASettingOnlyThePlatformSets_IsNoOtherLayers(bool inThePlatformFile, string expected)
    {
        List<string> commandLine = [];
        foreach (var (layer, value) in Layers.Where(each => inThePlatformFile || each.Layer != "platform file"))
        {
            Say(layer, value, commandLine);
        }

        var configuration = await ConfigurationOfTheHostAsync(commandLine);

        Assert.AreEqual(expected, configuration[PlatformSetting]);
        Assert.AreEqual(Layers[^1].Value, configuration[Setting], "the other layers are read");
    }

    // a process with no host reads the configuration a host started with no command line has, setting for setting: a layer that one of the two moves, adds or
    // drops is told by the row that reaches it.
    [TestMethod]
    [DataRow("DOTNET_ environment")]
    [DataRow("platform file")]
    [DataRow("appsettings.json")]
    [DataRow("appsettings.Production.json")]
    [DataRow("user file")]
    [DataRow(Application + ".settings.json")]
    [DataRow(Application + ".settings.Production.json")]
    [DataRow("environment")]
    public async Task TheConfigurationReadWithNoHost_IsTheHosts(string highest)
    {
        List<string> commandLine = [];
        foreach (var (layer, value) in Layers.Take(Array.FindIndex(Layers, each => each.Layer == highest) + 1))
        {
            Say(layer, value, commandLine);
        }

        var read = SettingsOf(ApplicationSettingsConfiguration.Read(SettingsSchema.Platform));

        CollectionAssert.AreEquivalent((await ConfigurationOfTheHostAsync([])).ToList(), read.ToList());
        Assert.AreEqual(Layers.Single(layer => layer.Layer == highest).Value, read[Setting]);
        Assert.AreEqual(highest == "DOTNET_ environment" ? "4096" : "16", read[PlatformSetting]);
    }

    [TestMethod]
    public void TheConfigurationReadWithNoHost_WatchesNoFile_WhateverTheEnvironmentSays()
    {
        SetVariable("DOTNET_hostBuilder__reloadConfigOnChange", "true");

        var files = ApplicationSettingsConfiguration.Read(SettingsSchema.Platform).Providers.OfType<FileConfigurationProvider>()
            .Select(file => file.Source).ToList();

        CollectionAssert.IsSubsetOf(new[] { "appsettings.json", Application + ".settings.json", UserSettingsStore.FileName }, files.Select(file => file.Path).ToList());
        Assert.IsEmpty(files.Where(file => file.ReloadOnChange).Select(file => file.Path));
    }

    [TestMethod]
    public void AnApplicationsFileThatIsNotJson_IsInvalidData()
    {
        File.WriteAllText(Path.Combine(_folder, "app", Application + ".settings.json"), "{ not JSON");

        Assert.ThrowsExactly<InvalidDataException>(() => ApplicationSettingsConfiguration.Read(SettingsSchema.Platform));
    }

    [TestMethod]
    public async Task AHost_WithASettingsFileThatIsNotJson_ExitsWith2()
    {
        File.WriteAllText(Path.Combine(_folder, "app", "appsettings.json"), "{ not JSON");
        using var host = new LayersAppHost();

        Assert.AreEqual(2, await host.RunAsync([]));
    }

    // a host that puts its command line in its configuration as a server's does. The platform's command line has no option that names a setting by its path,
    // and refuses one; this host lets it through, as one with a command line of its own may, and it is no layer all the same.
    private sealed class LayersAppHost : AppHost<LayersApp>
    {
        public override bool TryAnswerCommandLine(string[] args, out int exitCode)
        {
            exitCode = 0;
            return false;
        }

        protected override void Configure(IConfigurationBuilder configuration, IServiceCollection services, string[] args)
            => configuration.AddInMemoryCollection(
                SdkCommandLine.Parse([.. args.Where(arg => !arg.StartsWith("--Configuration:", StringComparison.Ordinal))]).ToConfigurationOverrides());
    }

    internal sealed class LayersApp(IConfiguration configuration) : IRDCoreApp
    {
        // what the configuration of the last application that ran said of each setting.
        public static IReadOnlyDictionary<string, string?>? Configuration { get; set; }

        public CoreServerComponent PlatformComponent => CoreServerComponent.LanguageServer;

        public Task RunAsync(IServiceProvider provider, string[] args)
        {
            Configuration = SettingsOf(configuration);
            return Task.CompletedTask;
        }

        public void LogIfEnabled(LogLevel logLevel, string message) { }

        public void Dispose() { }
    }

    // a setting only the platform sets answers for its path, and is listed only where a layer says it: it is asked for.
    private static Dictionary<string, string?> SettingsOf(IConfiguration configuration)
        => new(configuration.GetSection(SettingsSchema.Root).AsEnumerable().Where(setting => setting.Value is not null), StringComparer.OrdinalIgnoreCase)
        {
            [PlatformSetting] = configuration[PlatformSetting],
        };
}
