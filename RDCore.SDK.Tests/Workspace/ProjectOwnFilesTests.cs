using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using RDCore.SDK.Client;
using RDCore.SDK.Client.Connection;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;
using RDCore.SDK.Workspace;
using System.IO.Abstractions;

namespace RDCore.Tests.Workspace;

/// <summary>
/// The files a project is read from may be links too: one that leads to another machine is neither read, nor written, nor taken for one that is not there
/// (<see cref="ProjectFilePaths.ThrowIfRefused"/>); one that stays on this machine is a file like any other.
/// </summary>
[TestClass]
public sealed class ProjectOwnFilesTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "rdcore-own-files");
    private static readonly string Folder = Path.Combine(Root, "Proj");

    private const string Elsewhere = @"\\host.example\share\";
    private const string Here = "../Shared/";

    // a folder whose one file is a link to a file of the same name.
    private static GuardedFileSystem Linked(string folder, string name, string target, string content)
    {
        var files = new GuardedFileSystem((Path.Combine(folder, name), target + name));
        files.AddDirectory(Folder);
        files.AddFile(Path.Combine(folder, name), new(content));
        return files;
    }

    private static void AssertNames(string name, ProjectFileRefusedException refused, GuardedFileSystem files)
    {
        StringAssert.Contains(refused.Message, name);
        files.AssertNothingLeft();
    }

    private const string Vbp = "Name=\"Linked\"\r\nModule=Main; Main.bas\r\n";
    private const string Rdproj = """{ "ProjectInfo": { "Name": "Linked" } }""";

    [TestMethod]
    [DataRow(".rdproj", Rdproj)]
    [DataRow("Proj.vbp", Vbp)]
    public async Task AProjectFileOnAnotherMachine_FailsTheOpen_AndIsNamed(string name, string content)
    {
        var files = Linked(Folder, name, Elsewhere, content);

        var refused = await Assert.ThrowsExactlyAsync<ProjectFileRefusedException>(
            () => ProjectFileLoaderTests.Loader(files).LoadOrSynthesizeAsync(Folder, SupportedLanguages.VB6));

        AssertNames(name, refused, files);
    }

    [TestMethod]
    [DataRow(".rdproj", Rdproj)]
    [DataRow("Proj.vbp", Vbp)]
    public async Task AProjectFileThatIsALinkOnThisMachine_IsRead(string name, string content)
    {
        var project = await ProjectFileLoaderTests.Loader(Linked(Folder, name, Here, content)).LoadOrSynthesizeAsync(Folder, SupportedLanguages.VB6);

        Assert.AreEqual("Linked", project.ProjectInfo.Name);
    }

    // what replaces a project file asks for the one that is there first, and replaces one that cannot be read whole.
    [TestMethod]
    public async Task AProjectFileOnAnotherMachine_IsNotOneToReplace()
    {
        var files = Linked(Folder, ProjectFile.FileName, Elsewhere, Rdproj);
        IProjectFileLoader loader = ProjectFileLoaderTests.Loader(files);

        AssertNames(ProjectFile.FileName, await Assert.ThrowsExactlyAsync<ProjectFileRefusedException>(() => loader.LoadIfReadableAsync(Folder)), files);
        AssertNames(ProjectFile.FileName, await Assert.ThrowsExactlyAsync<ProjectFileRefusedException>(
            () => new ProjectFileWriter(files).SaveAsync(new ProjectFile(Folder, new RDCoreProject()))), files);
    }

    [TestMethod]
    [DataRow(true, DisplayName = "the folder's own")]
    [DataRow(false, DisplayName = "its parent's")]
    public void AWorkspaceFileOnAnotherMachine_IsRefused_AndOneOnThisMachineIsRead(bool own)
    {
        const string content = """{ "Folders": [ "Proj" ] }""";
        var opened = own ? Root : Folder;
        var files = Linked(Root, WorkspaceFile.FileName, Elsewhere, content);

        AssertNames(WorkspaceFile.FileName, Assert.ThrowsExactly<ProjectFileRefusedException>(() => WorkspaceFolderList.Read(files, opened)), files);
        Assert.AreEqual("Proj", WorkspaceFolderList.Read(Linked(Root, WorkspaceFile.FileName, Here, content), opened)!.Primary!.Name);
    }

    [TestMethod]
    public async Task AWorkspaceFileOnAnotherMachine_IsNeitherLoadedNorWritten()
    {
        var files = Linked(Root, WorkspaceFile.FileName, Elsewhere, "{ }");
        var sut = new WorkspaceFileLoader(files);

        AssertNames(WorkspaceFile.FileName, await Assert.ThrowsExactlyAsync<ProjectFileRefusedException>(() => sut.LoadAsync(Root)), files);
        AssertNames(WorkspaceFile.FileName, await Assert.ThrowsExactlyAsync<ProjectFileRefusedException>(() => sut.SaveAsync(Root, new WorkspaceFile())), files);
    }

    private sealed class App(SdkAppOptions options)
        : RDCoreClientApp(Options.Create(options), Substitute.For<IChildConnectionFactory>(), NullLogger<RDCoreClientApp>.Instance)
    {
        protected override void ConfigureHandlers(IRDCoreLSPHandlerConfigurationBuilder builder)
        {
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
        }
    }

    // a workspace file that cannot be read otherwise leaves the folder opened on its own.
    [TestMethod]
    public async Task AClient_DoesNotStart_OnAFolderWhoseWorkspaceFileIsOnAnotherMachine()
    {
        var files = Linked(Root, WorkspaceFile.FileName, Elsewhere, "{ }");
        var options = new SdkAppOptions();
        options.Workspace.WorkspaceUri = Folder;
        using var app = new App(options);
        await using var services = new ServiceCollection().AddSingleton<IFileSystem>(files).BuildServiceProvider();

        AssertNames(WorkspaceFile.FileName, await Assert.ThrowsExactlyAsync<ProjectFileRefusedException>(() => app.RunAsync(services, [])), files);
    }

    [TestMethod]
    public void ASettingsFileOnAnotherMachine_SetsNothing_AndIsUnreadableToWhoChangesIt()
    {
        const string content = """{ "Configuration": { "Analysis": { "DisabledDiagnostics": [ "XYZ00042" ] } } }""";
        const string key = "Analysis.DisabledDiagnostics";
        var root = SymbolUri.Root(Folder);
        var files = Linked(Folder, WorkspaceSettingsStore.FileName, Elsewhere, content);
        var refused = new WorkspaceSettingsStore(files, SettingsSchema.Platform);

        Assert.IsEmpty(refused.Values(Folder));
        Assert.IsEmpty(refused.Read(root, key));
        Assert.AreEqual(UserSettingProblem.Unreadable, refused.Add(root, key, "XYZ00043").Problem);
        Assert.AreEqual(UserSettingProblem.Unreadable, refused.Remove(root, key, "XYZ00042").Problem);
        files.AssertNothingLeft();

        var linked = new WorkspaceSettingsStore(Linked(Folder, WorkspaceSettingsStore.FileName, Here, content), SettingsSchema.Platform);
        Assert.AreEqual("XYZ00042", linked.Read(root, key).Single());
    }
}
