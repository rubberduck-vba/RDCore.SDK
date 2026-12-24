using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using System.Text.Json;
using NSubstitute;
using RDCore.SDK.Runtime.Libraries;
using RDCore.SDK.Workspace;

namespace RDCore.Tests.Workspace;

[TestClass]
public sealed class ProjectFileLoaderTests
{
    /// <summary>A loader over a file system, with no libraries and the code page of an English Windows.</summary>
    internal static ProjectFileLoader Loader(IFileSystem fileSystem) => new(fileSystem, new CompositeLibrarySource(), ModuleFileText.DefaultAnsiCodePage);

    private static readonly string Root = Path.Combine(Path.GetTempPath(), "rdcore-loader-ws");
    private static readonly string ProjectFilePath = Path.Combine(Root, ProjectFile.FileName);

    private static MockFileSystem FileSystemWith(RDCoreProject project) => new(new Dictionary<string, MockFileData>
    {
        [ProjectFilePath] = new MockFileData(JsonSerializer.Serialize(new ProjectFile(Root, project))),
    });

    [TestMethod]
    public void TryLocate_ResolvesTheRdprojPath_AndReportsExistence()
    {
        var sut = Loader(FileSystemWith(new RDCoreProject()));

        Assert.IsTrue(sut.TryLocate(Root, out var path));
        Assert.AreEqual(ProjectFilePath, path);

        Assert.IsFalse(Loader(new MockFileSystem()).TryLocate(Root, out _));
    }

    [TestMethod]
    public async Task LoadAsync_DeserializesAndStampsTheWorkspaceRoot()
    {
        var project = new RDCoreProject
        {
            Modules = [new RDCoreModule { RelativeUri = "src/Mod1.bas" }],
            PrecompilerConstants = { ["RDDEBUG"] = "1" },
        };
        var sut = Loader(FileSystemWith(project));

        var loaded = await sut.LoadAsync(Root);

        Assert.AreEqual(Root, loaded.Uri);
        Assert.AreEqual("src/Mod1.bas", loaded.ProjectInfo.Modules[0].RelativeUri);
        Assert.AreEqual("1", loaded.ProjectInfo.PrecompilerConstants["RDDEBUG"]);
    }

    // the rule by itself: a name of another script is one, what is no identifier is not, and a folder with no name (a drive's root) gives the default name.
    [TestMethod]
    [DataRow("日本", "日本", DisplayName = "letters of another script")]
    [DataRow("_Fleet", RDCoreProject.DefaultName, DisplayName = "an underscore first")]
    [DataRow("Fleet$", RDCoreProject.DefaultName, DisplayName = "a type-declaration character")]
    [DataRow("", RDCoreProject.DefaultName, DisplayName = "no name")]
    [DataRow(null, RDCoreProject.DefaultName, DisplayName = "null")]
    public void ProjectNameOf_IsTheFolderNameWhenItIsAnIdentifier(string? folder, string expected)
        => Assert.AreEqual(expected, ProjectFileLoader.ProjectNameOf(folder));

    [TestMethod]
    [DataRow(255, true, DisplayName = "255 characters")]
    [DataRow(256, false, DisplayName = "256 characters")]
    public void ProjectNameOf_IsNoLongerThan255Characters(int length, bool kept)
    {
        var folder = new string('a', length);

        Assert.AreEqual(kept ? folder : RDCoreProject.DefaultName, ProjectFileLoader.ProjectNameOf(folder));
    }

    // a project file that names no project is the project of its folder's name, as a project the folder makes up is, and of VBAProject when that is no
    // identifier; the file is not changed for it.
    [TestMethod]
    [DataRow("Fleet", "Fleet", DisplayName = "a folder whose name is an identifier")]
    [DataRow("Données", "Données", DisplayName = "a folder whose name has an accented letter")]
    [DataRow("rdcore-loader-ws", RDCoreProject.DefaultName, DisplayName = "a folder whose name is no identifier")]
    public async Task LoadAsync_AProjectFileThatNamesNoProject_IsNamedAsTheFolderWouldNameIt(string folder, string expected)
    {
        var root = Path.Combine(Path.GetTempPath(), folder);
        var sut = Loader(new MockFileSystem(new Dictionary<string, MockFileData>
        {
            [Path.Combine(root, ProjectFile.FileName)] = new MockFileData(JsonSerializer.Serialize(new ProjectFile(root, new RDCoreProject()))),
        }));

        var loaded = await sut.LoadAsync(root);

        Assert.AreEqual(expected, loaded.ProjectInfo.Name);
        Assert.IsFalse(loaded.IsDirty, "the file is not changed for it");
    }

    [TestMethod]
    public async Task LoadAsync_AProjectFileThatNamesItsProject_KeepsTheName()
    {
        var sut = Loader(FileSystemWith(new RDCoreProject { Name = "Fleet" }));

        var loaded = await sut.LoadAsync(Root);

        Assert.AreEqual("Fleet", loaded.ProjectInfo.Name);
    }

    // a project file as the platform wrote them before the standard library was implicit: VBA first, with the path of Office's VBE7.DLL.
    private const string WrittenBefore = """
        {
          "Version": "0.1.0",
          "Configuration": [],
          "ProjectInfo": {
            "Name": "Battleship",
            "References": [
              {
                "Name": "VBA",
                "AbsolutePath": "C:\\Program Files\\Microsoft Office\\root\\vfs\\ProgramFilesCommonX64\\Microsoft Shared\\VBA\\VBA7.1\\VBE7.DLL",
                "Guid": "000204ef-0000-0000-c000-000000000046",
                "Major": 4,
                "Minor": 2,
                "TypeLibInfoPath": null,
                "IsUnremovable": true
              },
              { "Name": "Scripting", "Guid": "420b2830-e718-11cf-893d-00a0c9054228", "Major": 1, "Minor": 0 }
            ],
            "Modules": [ { "RelativeUri": "modMain.bas" } ]
          }
        }
        """;

    [TestMethod]
    public async Task LoadAsync_AProjectFileWrittenBefore_IsReadWithoutTheStandardLibrary_AndWrittenWithoutIt()
    {
        var fs = new MockFileSystem(new Dictionary<string, MockFileData> { [ProjectFilePath] = new MockFileData(WrittenBefore) });

        var loaded = await Loader(fs).LoadAsync(Root);

        CollectionAssert.AreEqual(new[] { "Scripting" }, loaded.ProjectInfo.References.Select(reference => reference.Name).ToArray(), "every project has the standard library");
        Assert.AreEqual("modMain.bas", loaded.ProjectInfo.Modules.Single().RelativeUri);

        await new ProjectFileWriter(fs).SaveAsync(loaded);
        var written = fs.File.ReadAllText(ProjectFilePath);
        StringAssert.DoesNotMatch(written, new System.Text.RegularExpressions.Regex("VBE7|\"VBA\"|000204ef"), "dropped the next time it is written");
        StringAssert.Contains(written, "Scripting");
    }

    [TestMethod]
    public async Task ANewProject_AndOneTheFolderMakesUp_ListNoStandardLibrary()
    {
        Assert.IsEmpty(new RDCoreProject().References);
        StringAssert.DoesNotMatch(JsonSerializer.Serialize(new ProjectFile(Root)), new System.Text.RegularExpressions.Regex("VBE7|\"VBA\""));

        var synthesized = await Loader(FolderWith(("Program.bas", Named("Program")))).LoadOrSynthesizeAsync(Root, SupportedLanguages.RDVBA);
        Assert.IsEmpty(synthesized.ProjectInfo.References);
    }

    [TestMethod]
    public void AReference_IsToTheStandardLibrary_ByItsNameOrItsTypeLibrary()
    {
        Assert.IsTrue(new RDCoreReference { Name = "vba" }.IsStandardLibrary);
        Assert.IsTrue(new RDCoreReference { Name = "Visual Basic For Applications", Guid = RDCoreReference.StandardLibraryGuid }.IsStandardLibrary);
        Assert.IsFalse(new RDCoreReference { Name = "Scripting" }.IsStandardLibrary);
    }

    [TestMethod]
    public async Task LoadAsync_NoProjectFile_ThrowsFileNotFound()
        => await Assert.ThrowsExactlyAsync<FileNotFoundException>(
            () => Loader(new MockFileSystem()).LoadAsync(Root));

    // the message says where the file stops being a project file once, in the lines and columns an editor counts from 1: the JSON reader's own count of them,
    // from 0, and its path in the document, are not repeated after its description of what is wrong.
    [TestMethod]
    [DataRow("{\n  \"Name\": \"A\"\n  \"Modules\": []\n}", "at line 3, position 3: ", DisplayName = "a comma left out")]
    [DataRow("{\n  \"Version\": \"1.3\",\n  \"ProjectInfo\": { \"Name\": \"A\", \"Modules\": 5 }\n}", "at line 3, position ",
        DisplayName = "a number where a list is")]
    public async Task LoadAsync_AFileThatIsNoProjectFile_SaysWhereOnce(string text, string where)
    {
        var fileSystem = new MockFileSystem(new Dictionary<string, MockFileData> { [ProjectFilePath] = new MockFileData(text) });

        var thrown = await Assert.ThrowsExactlyAsync<InvalidDataException>(() => Loader(fileSystem).LoadAsync(Root));

        StringAssert.Contains(thrown.Message, where);
        Assert.AreEqual(1, thrown.Message.Split("line ").Length - 1, thrown.Message);
        Assert.DoesNotContain("LineNumber", thrown.Message);
        Assert.DoesNotContain("BytePositionInLine", thrown.Message);
        Assert.DoesNotContain("Path: $", thrown.Message);
        Assert.IsInstanceOfType<JsonException>(thrown.InnerException);
    }

    // the position is in characters, as an editor shows the column: an accented name before the place is as long as the same name without its accents,
    // where the JSON reader counts the two bytes of each accented letter.
    [TestMethod]
    [DataRow("Événement", DisplayName = "accented letters")]
    [DataRow("日本", DisplayName = "letters of three bytes each")]
    public async Task LoadAsync_AFileThatIsNoProjectFile_SaysThePositionInCharacters(string name)
    {
        static async Task<string> PositionOf(string name)
        {
            var text = $"{{\n  \"Name\": \"{name}\" \"Modules\": []\n}}";
            var fileSystem = new MockFileSystem(new Dictionary<string, MockFileData> { [ProjectFilePath] = new MockFileData(text) });
            var thrown = await Assert.ThrowsExactlyAsync<InvalidDataException>(() => Loader(fileSystem).LoadAsync(Root));
            return System.Text.RegularExpressions.Regex.Match(thrown.Message, @"line \d+, position \d+").Value;
        }

        var plain = await PositionOf(new string('x', name.Length));

        Assert.AreEqual(plain, await PositionOf(name));
        // `  "Name": "` and the name's quote and space come before `"Modules"`, the token that is wrong: its first character's column, from 1.
        Assert.AreEqual($"line 2, position {name.Length + 14}", plain);
    }

    // a byte order mark takes no column of the first line: the reader starts after it.
    [TestMethod]
    public async Task LoadAsync_AFileWithAByteOrderMark_SaysThePositionOnItsFirstLineInCharacters()
    {
        byte[] bytes = [.. System.Text.Encoding.UTF8.Preamble, .. System.Text.Encoding.UTF8.GetBytes("{\"Name\": \"Événement\" \"Modules\": []}")];
        var fileSystem = new MockFileSystem(new Dictionary<string, MockFileData> { [ProjectFilePath] = new MockFileData(bytes) });

        var thrown = await Assert.ThrowsExactlyAsync<InvalidDataException>(() => Loader(fileSystem).LoadAsync(Root));

        // `{"Name": "`, the name, and its quote and space: 21 characters before `"Modules"`.
        StringAssert.Contains(thrown.Message, "line 1, position 22");
    }

    private static MockFileSystem FolderWith(params (string RelativePath, string Source)[] files)
    {
        var fs = new MockFileSystem();
        fs.AddDirectory(Root);
        foreach (var (relativePath, source) in files)
        {
            fs.AddFile(Path.Combine(Root, relativePath), new MockFileData(source));
        }

        return fs;
    }

    private static string Named(string name) => $"Attribute VB_Name = \"{name}\"\r\nOption Explicit\r\n";

    [TestMethod]
    public async Task LoadOrSynthesizeAsync_AProjectFile_IsLoaded()
    {
        var sut = Loader(FileSystemWith(new RDCoreProject { Name = "Listed", Modules = [new RDCoreModule { RelativeUri = "Mod1.bas" }] }));

        var loaded = await sut.LoadOrSynthesizeAsync(Root, SupportedLanguages.RDVBA);

        Assert.IsFalse(loaded.IsSynthesized);
        Assert.AreEqual("Listed", loaded.ProjectInfo.Name);
    }

    [TestMethod]
    public async Task LoadOrSynthesizeAsync_AFolderWithNoProjectFile_IsTheProjectOfItsSourceFiles_AndNothingIsWritten()
    {
        var fs = FolderWith(
            ("Program.bas", Named("Program")),
            ("src/Shapes/Disc.cls", Named("Disc")),
            ("src/Sheet1.doccls", Named("Sheet1")),
            ("docs/README.md", "not a module"),
            (".git/hooks/Hook.bas", Named("Hook")),
            ("notes/.hidden/Hidden.bas", Named("Hidden")));

        var project = await Loader(fs).LoadOrSynthesizeAsync(Root, SupportedLanguages.RDVBA);

        Assert.IsTrue(project.IsSynthesized);
        Assert.AreEqual(Root, project.Uri);
        CollectionAssert.AreEqual(new[] { "Program.bas", "src/Sheet1.doccls", "src/Shapes/Disc.cls" }, project.ProjectInfo.Modules.Select(module => module.RelativeUri).ToArray());
        CollectionAssert.AreEqual(new[] { "src", "src/Shapes" }, project.ProjectInfo.Folders);
        Assert.IsFalse(fs.FileExists(ProjectFilePath));
    }

    [TestMethod]
    public async Task LoadOrSynthesizeAsync_TheModulesAreTheLanguages_AndABasicsAreRDVBAs()
    {
        var fs = FolderWith(("Program.bas", Named("Program")), ("Sheet1.doccls", Named("Sheet1")), ("Shell.rdc", "PRINT 1"));

        var vb6 = await Loader(fs).LoadOrSynthesizeAsync(Root, SupportedLanguages.VB6);
        var basic = await Loader(fs).LoadOrSynthesizeAsync(Root, SupportedLanguages.BASIC);

        CollectionAssert.AreEqual(new[] { "Program.bas" }, vb6.ProjectInfo.Modules.Select(module => module.RelativeUri).ToArray());
        CollectionAssert.AreEqual(new[] { "Program.bas", "Sheet1.doccls" }, basic.ProjectInfo.Modules.Select(module => module.RelativeUri).ToArray(),
            "a .rdc is a program of the shell, and no module");
    }

    [TestMethod]
    public async Task LoadOrSynthesizeAsync_OfTwoFilesThatDeclareOneModuleName_TheFirstIsTheModule()
    {
        var fs = FolderWith(("a/Utils.bas", Named("Utils")), ("b/Utils.bas", Named("Utils")), ("b/Other.bas", Named("utils")));

        var project = await Loader(fs).LoadOrSynthesizeAsync(Root, SupportedLanguages.RDVBA);

        CollectionAssert.AreEqual(new[] { "a/Utils.bas" }, project.ProjectInfo.Modules.Select(module => module.RelativeUri).ToArray());
        CollectionAssert.AreEqual(new[] { "a" }, project.ProjectInfo.Folders);
    }

    private static string Designed(string rootClass, string name) => $"VERSION 5.00\r\nBegin {rootClass} {name} \r\nEnd\r\n{Named(name)}";

    // as the VBE adds the reference when a UserForm is inserted; a Visual Basic 6 form has no use of it.
    [TestMethod]
    [DataRow("{C62A69F0-16DC-11CE-9E98-00AA00574A4F}", "MSForms", DisplayName = "UserForms")]
    [DataRow("VB.Form", "", DisplayName = "Visual Basic 6 forms")]
    public async Task LoadOrSynthesizeAsync_AFolderWithUserForms_ReferencesMSFormsOnce(string rootClass, string expected)
    {
        var fs = FolderWith(("Main.bas", Named("Main")), ("Fleet.frm", Designed(rootClass, "Fleet")), ("Views/Grid.frm", Designed(rootClass, "Grid")));

        var project = await Loader(fs).LoadOrSynthesizeAsync(Root, SupportedLanguages.RDVBA);

        Assert.HasCount(3, project.ProjectInfo.Modules);
        Assert.AreEqual(expected, string.Join(", ", project.ProjectInfo.References.Select(reference => reference.Name)));
    }

    // two names that differ by an accented letter are two modules, in the environment's code page as in UTF-8: read as UTF-8, the bytes of both letters in
    // the code page would be one replacement character.
    [TestMethod]
    [DataRow(1252, 1252, DisplayName = "in the environment's code page")]
    [DataRow(65001, 1252, DisplayName = "UTF-8, with no byte order mark")]
    public async Task LoadOrSynthesizeAsync_AModulesName_IsReadInTheEncodingOfItsFile(int written, int ansiCodePage)
    {
        var encoding = written == 65001 ? new System.Text.UTF8Encoding(false) : System.Text.CodePagesEncodingProvider.Instance.GetEncoding(written)!;
        var fs = new MockFileSystem();
        fs.AddFile(Path.Combine(Root, "A.bas"), new MockFileData(encoding.GetBytes(Named("Modèle"))));
        fs.AddFile(Path.Combine(Root, "B.bas"), new MockFileData(encoding.GetBytes(Named("Modéle"))));
        fs.AddFile(Path.Combine(Root, "C.bas"), new MockFileData(encoding.GetBytes(Named("MODÈLE"))));

        var project = await new ProjectFileLoader(fs, new CompositeLibrarySource(), ansiCodePage).LoadOrSynthesizeAsync(Root, SupportedLanguages.RDVBA);

        CollectionAssert.AreEqual(new[] { "A.bas", "B.bas" }, project.ProjectInfo.Modules.Select(module => module.RelativeUri).ToArray(),
            "C.bas declares the name of A.bas");
    }

    [TestMethod]
    [DataRow("Battleship", "Battleship", DisplayName = "an identifier")]
    [DataRow("Données", "Données", DisplayName = "an accented letter")]
    [DataRow("Input", "Input", DisplayName = "a keyword")]
    [DataRow("my project", "VBAProject", DisplayName = "a space")]
    [DataRow("2048", "VBAProject", DisplayName = "a digit first")]
    [DataRow("vba", "VBAProject", DisplayName = "the standard library's name")]
    public async Task LoadOrSynthesizeAsync_TheProjectIsNamedAfterTheFolder_WhenItsNameIsAnIdentifier(string folder, string expected)
    {
        var root = Path.Combine(Path.GetTempPath(), folder);
        var fs = new MockFileSystem();
        fs.AddFile(Path.Combine(root, "Module1.bas"), new MockFileData(Named("Module1")));

        var project = await Loader(fs).LoadOrSynthesizeAsync(root, SupportedLanguages.RDVBA);

        Assert.AreEqual(expected, project.ProjectInfo.Name);
    }

    // a folder of one Visual Basic 6 project is that project's, which says the project is written in VB6, as an import of it says.
    [TestMethod]
    public async Task LoadOrSynthesizeAsync_AFolderOfOneVbp_IsThatProjects_WrittenInVB6()
    {
        var fs = FolderWith(("Probe.vbp", "Type=Exe"), ("Module1.bas", Named("Module1")));

        var project = await Loader(fs).LoadOrSynthesizeAsync(Root, SupportedLanguages.RDVBA);

        Assert.AreEqual("Probe.vbp", project.ProjectInfo.SourceProject);
        Assert.AreSame(SupportedLanguages.VB6, SupportedLanguages.OfProject(project.ProjectInfo));
    }

    // as vb6.exe opens it: the .vbp is the member list, wherever its files are, and what it says of the project is the project's.
    [TestMethod]
    public async Task LoadOrSynthesizeAsync_AFolderOfOneVbp_IsWhatTheVbpLists()
    {
        var absolute = Path.Combine(Path.GetTempPath(), "rdcore-elsewhere", "Abs.bas");
        var fs = FolderWith(
            ("Probe.vbp",
                $"Type=Exe\r\nName=\"Probe\"\r\nModule=Main; Main.bas\r\nModule=Util; ..\\shared\\Util.bas\r\nModule=Abs; {absolute}\r\nCondComp=\"DEBUG = 1 : MODE = 2\"\r\n"),
            ("Main.bas", Named("Main")),
            ("Unlisted.bas", Named("Unlisted")));

        var project = await Loader(fs).LoadOrSynthesizeAsync(Root, SupportedLanguages.RDVBA);

        Assert.AreEqual("Probe", project.ProjectInfo.Name);
        CollectionAssert.AreEqual(new[] { "Main.bas", "../shared/Util.bas", "../rdcore-elsewhere/Abs.bas" },
            project.ProjectInfo.Modules.Select(module => module.RelativeUri).ToArray());
        Assert.AreEqual("1", project.ProjectInfo.PrecompilerConstants["DEBUG"]);
        Assert.AreEqual("2", project.ProjectInfo.PrecompilerConstants["MODE"]);
        Assert.AreEqual("Probe.vbp", project.ProjectInfo.SourceProject);
        Assert.IsTrue(project.IsSynthesized);
        Assert.IsFalse(fs.FileExists(ProjectFilePath));
    }

    // what the file system throws of a .vbp that cannot be read reaches the caller as it does of an .rdproj: InvalidDataException says the .rdproj is no project file.
    [TestMethod]
    public async Task LoadOrSynthesizeAsync_AVbpThatCannotBeRead_ThrowsWhatTheFileSystemThrows()
    {
        var vbp = Path.Combine(Root, "Probe.vbp");
        var locked = new IOException("locked");
        var fs = Substitute.For<IFileSystem>();
        fs.Directory.EnumerateFiles(Root).Returns([vbp]);
        fs.Path.GetExtension(vbp).Returns(".vbp");
        fs.File.ReadAllBytesAsync(vbp, Arg.Any<CancellationToken>()).Returns(Task.FromException<byte[]>(locked));

        var thrown = await Assert.ThrowsExactlyAsync<IOException>(() => Loader(fs).LoadOrSynthesizeAsync(Root, SupportedLanguages.RDVBA));

        Assert.AreSame(locked, thrown);
    }

    // the code page 65001 is one .NET has itself, and the .vbp is read in it as the project's modules are.
    [TestMethod]
    public async Task LoadOrSynthesizeAsync_AVbpInCodePage65001_IsReadAsItsModulesAre()
    {
        var fs = new MockFileSystem();
        fs.AddFile(Path.Combine(Root, "Probe.vbp"), new MockFileData("Name=\"Café\""u8.ToArray()));

        var project = await new ProjectFileLoader(fs, new CompositeLibrarySource(), 65001).LoadOrSynthesizeAsync(Root, SupportedLanguages.RDVBA);

        Assert.AreEqual("Café", project.ProjectInfo.Name);
    }

    // a .vbp that is not lines of Key=Value lists no file; it is read as VB6 reads it, and throws nothing.
    [TestMethod]
    public async Task LoadOrSynthesizeAsync_AVbpOfNoKeyValueLines_ListsNothing()
    {
        var fs = FolderWith(("Probe.vbp", "\u0001\u0002 not a project\r\n{\"Name\": 5}\r\n"), ("Module1.bas", Named("Module1")));

        var project = await Loader(fs).LoadOrSynthesizeAsync(Root, SupportedLanguages.RDVBA);

        Assert.AreEqual(0, project.ProjectInfo.Modules.Length);
        Assert.AreEqual("Probe.vbp", project.ProjectInfo.SourceProject);
    }

    [TestMethod]
    public async Task LoadOrSynthesizeAsync_AVbpWithoutAByteOrderMark_IsReadInTheCodePageItIsGiven()
    {
        // 0xE9 is a Cyrillic letter in 1251 and an accented one in 1252.
        var fs = new MockFileSystem();
        fs.AddFile(Path.Combine(Root, "Probe.vbp"), new MockFileData([.. "Name=\""u8, 0xE9, (byte)'"']));

        var project = await new ProjectFileLoader(fs, new CompositeLibrarySource(), 1251).LoadOrSynthesizeAsync(Root, SupportedLanguages.RDVBA);

        Assert.AreEqual("й", project.ProjectInfo.Name);
    }

    [TestMethod]
    [DataRow(new[] { "One.vbp", "Two.vbp" }, DisplayName = "two projects")]
    [DataRow(new[] { "One.vbp", "Group.vbg" }, DisplayName = "a project and a project group")]
    [DataRow(new[] { "Group.vbg" }, DisplayName = "a project group alone")]
    [DataRow(new[] { "src/One.vbp" }, DisplayName = "a project in a subfolder only")]
    [DataRow(new string[0], DisplayName = "no project")]
    public async Task LoadOrSynthesizeAsync_AFolderOfNoOneVbp_NamesNoSourceProject(string[] projects)
    {
        var fs = FolderWith([("Module1.bas", Named("Module1")), .. projects.Select(project => (project, "Type=Exe"))]);

        var project = await Loader(fs).LoadOrSynthesizeAsync(Root, SupportedLanguages.RDVBA);

        Assert.IsNull(project.ProjectInfo.SourceProject);
        Assert.IsNull(SupportedLanguages.OfProject(project.ProjectInfo));
    }
}
