using RDCore.SDK.Model;
using RDCore.SDK.Runtime.Libraries;
using RDCore.SDK.Workspace.Forms;
using System.IO.Abstractions;
using System.Text;
using System.Text.Json;

namespace RDCore.SDK.Workspace;

/// <summary>
/// Loads a workspace's <c>.rdproj</c> <see cref="ProjectFile"/> from disk, read-only. Every platform
/// component that needs the project structure (the language server's workspace services and the
/// environment host's session composition) resolves the project through this service so there is a
/// single deserialization path.
/// </summary>
public interface IProjectFileLoader
{
    /// <summary>
    /// Resolves the path a <c>.rdproj</c> would occupy under <paramref name="workspaceRoot"/> and
    /// reports whether a file exists there.
    /// </summary>
    /// <param name="workspaceRoot">The absolute path of the workspace root directory.</param>
    /// <param name="projectFilePath">The resolved <c>.rdproj</c> path, whether or not it exists.</param>
    /// <returns>
    /// <c>true</c> if a file exists at <paramref name="projectFilePath"/>, one that is refused included (<see cref="ProjectFilePaths.ThrowIfRefused"/>):
    /// loading it says why.
    /// </returns>
    bool TryLocate(string workspaceRoot, out string projectFilePath);

    /// <summary>
    /// Loads and deserializes the <c>.rdproj</c> under <paramref name="workspaceRoot"/>, stamping its
    /// <see cref="ProjectFile.Uri"/> with the workspace root everything else is relative to. A reference to the standard library, which a project file written
    /// before lists, is not read: every project has it (<see cref="RDCoreProject.References"/>).
    /// </summary>
    /// <remarks>
    /// A project file that names no project is the project of a name all the same: the one its folder gives
    /// (<see cref="ProjectFileLoader.ProjectNameOf"/>), as <see cref="LoadOrSynthesizeAsync"/> names a project the folder makes up. The file is not
    /// changed for it (<see cref="ProjectFile.IsDirty"/>).
    /// </remarks>
    /// <param name="workspaceRoot">The absolute path of the workspace root directory.</param>
    /// <param name="token">A token that cancels the read.</param>
    /// <exception cref="FileNotFoundException">No <c>.rdproj</c> exists under the workspace root.</exception>
    /// <exception cref="ProjectFileRefusedException">The <c>.rdproj</c> is a link to another machine.</exception>
    /// <exception cref="InvalidDataException">
    /// The <c>.rdproj</c> is not JSON, or not a JSON object; the message says where, in the line and the column an editor shows
    /// (<see cref="JsonErrorPlace.PlaceIn"/>).
    /// </exception>
    Task<ProjectFile> LoadAsync(string workspaceRoot, CancellationToken token = default);

    /// <summary>
    /// Loads the <c>.rdproj</c> under <paramref name="workspaceRoot"/> as <see cref="LoadAsync"/> does, or, when the folder has none, makes up the project
    /// the folder holds (<see cref="ProjectFile.IsSynthesized"/>): every module file of <paramref name="language"/> under it
    /// (<see cref="SupportedLanguage.ModuleFileTypes"/>) is a module, and nothing is written.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A client that opens a folder - rather than a project - is given the project the folder is. The folder is searched to every depth, except the folders
    /// whose name starts with a dot (<c>.git</c>, <c>.github</c>) and links to other folders. Each folder that holds a module, at any depth, is a folder of the
    /// project. Paths are relative to the workspace root, separated by <c>/</c>, and in ordinal order, so the language server and the environment host, which
    /// each synthesize the project, make up the same one.
    /// </para>
    /// <para>
    /// A module name is unique in a project (<strong>RD-VBAL §2.2.3.3</strong>): of two files that declare the same <c>VB_Name</c>, the first in that order
    /// is the module, and the other is not in the project. The project is named after the folder when its name can name a project
    /// (<see cref="ProjectFileLoader.ProjectNameOf"/>), and <c>VBAProject</c> otherwise, as the VBE names a new one.
    /// </para>
    /// <para>
    /// A project with a UserForm among its modules references <c>MSForms</c>, the library of the form's controls, as the VBE adds the reference when a
    /// UserForm is inserted. It references no other library.
    /// </para>
    /// <para>
    /// A folder that holds exactly one Visual Basic 6 project (a <c>.vbp</c>) directly under it, and no project group (a <c>.vbg</c>), is that project, as
    /// VB6 opens it and as an import of it makes it (<see cref="VbpProjectImporter.Import"/>): the files the <c>.vbp</c> lists are the project's modules,
    /// wherever they are (<c>..\Shared\Util.bas</c>), a file in the folder that it does not list is not, and its references and conditional compilation
    /// constants are the project's. Its <see cref="RDCoreProject.SourceProject"/> is the <c>.vbp</c>'s file name, so the project's file says it is written in
    /// <see cref="SupportedLanguages.VB6"/> (<see cref="SupportedLanguages.OfProject"/>) and keeps saying so once it is first written. A folder with several
    /// <c>.vbp</c> files, or with a <c>.vbg</c>, names no source project, and no language, and is the project of its files, as any folder is.
    /// </para>
    /// <para>
    /// A file that leads to another machine is listed, and not read: whoever loads the project's files refuses it
    /// (<see cref="ProjectFilePaths.LeavesTheMachine"/>).
    /// </para>
    /// </remarks>
    /// <param name="workspaceRoot">The absolute path of the workspace root directory.</param>
    /// <param name="language">The language the workspace is written in, whose <see cref="SupportedLanguage.ModuleFileTypes"/> are its modules.</param>
    /// <param name="token">A token that cancels the read.</param>
    /// <exception cref="InvalidDataException">
    /// The <c>.rdproj</c> is not JSON, or not a JSON object; the message says where, as <see cref="LoadAsync"/> says it.
    /// </exception>
    /// <exception cref="ProjectFileRefusedException">The <c>.rdproj</c>, or the <c>.vbp</c>, is a link to another machine.</exception>
    Task<ProjectFile> LoadOrSynthesizeAsync(string workspaceRoot, SupportedLanguage language, CancellationToken token = default);

    /// <summary>
    /// Loads the <c>.rdproj</c> under <paramref name="workspaceRoot"/> as <see cref="LoadAsync"/> does, when the folder has one that can be read: what is
    /// about to replace a project file keeps what it says (<see cref="VbpImport.Into"/>).
    /// </summary>
    /// <param name="workspaceRoot">The absolute path of the folder.</param>
    /// <param name="token">A token that cancels the read.</param>
    /// <returns>The project file; <see langword="null"/> when the folder has none, or one that is not JSON or not a project file.</returns>
    /// <exception cref="ProjectFileRefusedException">The <c>.rdproj</c> is a link to another machine: it is not to be replaced either.</exception>
    async Task<ProjectFile?> LoadIfReadableAsync(string workspaceRoot, CancellationToken token = default)
    {
        if (!TryLocate(workspaceRoot, out _))
        {
            return null;
        }

        try
        {
            return await LoadAsync(workspaceRoot, token);
        }
        catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException)
        {
            return null;
        }
    }
}

/// <inheritdoc cref="IProjectFileLoader"/>
/// <param name="fileSystem">The file system the project is read from.</param>
/// <param name="libraries">
/// The descriptions of the libraries a <c>.vbp</c> references, which its import resolves them against.
/// </param>
/// <param name="ansiCodePage">
/// The ANSI code page a <c>.vbp</c> or a module file that has no byte order mark and is not UTF-8 is written in: the environment's
/// (<c>Environment.AnsiCodePage</c>), asked for each time one is read.
/// </param>
public sealed class ProjectFileLoader(IFileSystem fileSystem, ILibrarySource libraries, Func<int> ansiCodePage) : IProjectFileLoader
{
    /// <summary>
    /// A loader whose project files are written in one ANSI code page.
    /// </summary>
    /// <param name="fileSystem">The file system the project is read from.</param>
    /// <param name="libraries">The descriptions of the libraries a <c>.vbp</c> references, which its import resolves them against.</param>
    /// <param name="ansiCodePage">The ANSI code page a <c>.vbp</c> or a module file that has no byte order mark and is not UTF-8 is written in.</param>
    public ProjectFileLoader(IFileSystem fileSystem, ILibrarySource libraries, int ansiCodePage)
        : this(fileSystem, libraries, () => ansiCodePage)
    {
    }

    /// <inheritdoc/>
    public bool TryLocate(string workspaceRoot, out string projectFilePath)
    {
        projectFilePath = fileSystem.Path.Combine(workspaceRoot, ProjectFile.FileName);
        return ProjectFilePaths.LeavesTheMachine(fileSystem, workspaceRoot, ProjectFile.FileName) || fileSystem.File.Exists(projectFilePath);
    }

    /// <inheritdoc/>
    public async Task<ProjectFile> LoadAsync(string workspaceRoot, CancellationToken token = default)
    {
        if (!TryLocate(workspaceRoot, out var path))
        {
            throw new FileNotFoundException($"No {ProjectFile.FileName} was found under the workspace root.", path);
        }

        ProjectFilePaths.ThrowIfRefused(fileSystem, workspaceRoot, ProjectFile.FileName);
        var bytes = await fileSystem.File.ReadAllBytesAsync(path, token);
        await using var stream = new MemoryStream(bytes, writable: false);
        try
        {
            // read as any client of the platform reads it: what the file leaves out is empty, and the standard library is no reference of it. A project it
            // names none of is named after its folder.
            var file = await ProjectFile.ReadAsync(stream, workspaceRoot, token);
            return file.ProjectInfo.Name.Length > 0 ? file : file with { ProjectInfo = file.ProjectInfo with { Name = FolderNameOf(workspaceRoot) } };
        }
        catch (JsonException exception)
        {
            // where the file stops being a project file (not JSON, or JSON of another shape), in the lines and columns an editor shows.
            var (line, column) = exception.PlaceIn(TextOf(bytes)) ?? (1, 1);
            throw new InvalidDataException(string.Format(Exceptions.ProjectFile_InvalidJson, path, line, column, WhatIsWrong(exception)), exception);
        }
    }

    // the text the reader read, which starts after the byte order mark.
    private static string TextOf(byte[] bytes)
    {
        var preamble = Encoding.UTF8.Preamble;
        return Encoding.UTF8.GetString(bytes.AsSpan(bytes.AsSpan().StartsWith(preamble) ? preamble.Length : 0));
    }

    // the reader's description of what is wrong, without the place it appends to it ("Path: $.Name | LineNumber: 2 | BytePositionInLine: 4."): the
    // message says where once, counted from 1.
    private static string WhatIsWrong(JsonException exception)
    {
        var message = exception.Message;
        var place = message.LastIndexOf(" Path: ", StringComparison.Ordinal);
        if (place < 0)
        {
            place = message.LastIndexOf(" LineNumber: ", StringComparison.Ordinal);
        }

        return place < 0 ? message : message[..place];
    }

    /// <inheritdoc/>
    public async Task<ProjectFile> LoadOrSynthesizeAsync(string workspaceRoot, SupportedLanguage language, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(language);
        if (TryLocate(workspaceRoot, out _))
        {
            return await LoadAsync(workspaceRoot, token);
        }

        if (VbpOf(workspaceRoot) is { } vbp)
        {
            ProjectFilePaths.ThrowIfRefused(fileSystem, workspaceRoot, fileSystem.Path.GetFileName(vbp));

            // what the folder's one .vbp lists, as VB6 and `rdc import` read it; the .vbp lists a file outside its folder as the project's, wherever it is.
            var text = ModuleFileText.Decode(await fileSystem.File.ReadAllBytesAsync(vbp, token), ansiCodePage()).Text;
            var import = VbpProjectImporter.Import(text, fileSystem.Path.GetFileName(vbp), libraries, workspaceRoot);
            return Listing(import, workspaceRoot) with { IsSynthesized = true };
        }

        var modules = new List<RDCoreModule>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var folders = new List<string>();
        var references = new List<RDCoreReference>();
        await ScanAsync(workspaceRoot, workspaceRoot, language, modules, names, folders, references, token);

        var project = new RDCoreProject
        {
            Name = FolderNameOf(workspaceRoot),
            References = [.. references],
            Modules = [.. modules],
            Folders = [.. folders.Order(StringComparer.Ordinal)],
        };

        return new ProjectFile(workspaceRoot, project) { IsSynthesized = true };
    }

    // the project of the import, with the files it refused as the .vbp writes them: whoever loads the project's files refuses each, and tells the user, who
    // is not shown the notes of a project that is only opened.
    private static ProjectFile Listing(VbpImport import, string workspaceRoot)
    {
        var project = import.Into(null, workspaceRoot);
        var refused = import.Notes.Where(note => note.Kind == VbpImportNoteKind.AnotherMachine).Select(note => note.Subject)
            .ToLookup(SupportedLanguages.VB6.IsModuleFile);
        return project with
        {
            ProjectInfo = project.ProjectInfo with
            {
                Modules = [.. project.ProjectInfo.Modules, .. refused[true].Select(path => new RDCoreModule { RelativeUri = path })],
                OtherFiles = [.. project.ProjectInfo.OtherFiles, .. refused[false].Select(path => new RDCoreFile { RelativeUri = path })],
            },
        };
    }

    // the one Visual Basic 6 project directly under the folder; none when there are several, or a project group says which go together.
    private string? VbpOf(string workspaceRoot)
    {
        string[] files;
        try
        {
            files = [.. fileSystem.Directory.EnumerateFiles(workspaceRoot)];
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            return null;
        }

        var projects = files.Where(file => HasExtension(file, ".vbp")).ToArray();
        return projects is [var project] && !files.Any(file => HasExtension(file, ".vbg")) ? project : null;
    }

    private bool HasExtension(string path, string extension) => string.Equals(fileSystem.Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase);

    private async Task ScanAsync(string root, string directory, SupportedLanguage language,
        List<RDCoreModule> modules, HashSet<string> names, List<string> folders, List<RDCoreReference> references, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string[] files, directories;
        try
        {
            files = [.. fileSystem.Directory.EnumerateFiles(directory).Order(StringComparer.Ordinal)];
            directories = [.. fileSystem.Directory.EnumerateDirectories(directory).Order(StringComparer.Ordinal)];
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            // a folder that cannot be read holds nothing of the project.
            return;
        }

        foreach (var file in files.Where(language.IsModuleFile))
        {
            var relativeUri = RelativeUriOf(root, file);

            // a file that is a link to another machine is listed unread, by its file name: whoever loads the project's files refuses it, and tells the user.
            var source = ProjectFilePaths.LeavesTheMachine(fileSystem, root, relativeUri) ? null : await ReadSourceAsync(file, token);
            if (names.Add(ModuleName.Resolve(source, relativeUri)))
            {
                modules.Add(new RDCoreModule { RelativeUri = relativeUri });
                if (references.Count == 0 && FormDesigner.KindOf(source) == FormDesignerKind.MSForms)
                {
                    references.Add(new RDCoreReference { Name = "MSForms" });
                }
            }
        }

        foreach (var subdirectory in directories)
        {
            if (fileSystem.Path.GetFileName(subdirectory).StartsWith('.')
                || fileSystem.File.GetAttributes(subdirectory).HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            var count = modules.Count;
            await ScanAsync(root, subdirectory, language, modules, names, folders, references, token);
            if (modules.Count > count)
            {
                folders.Add(RelativeUriOf(root, subdirectory));
            }
        }
    }

    private async Task<string?> ReadSourceAsync(string path, CancellationToken token)
    {
        try
        {
            // decoded as the module's text is (ModuleFileText): the name is the one the module declares.
            return ModuleFileText.Decode(await fileSystem.File.ReadAllBytesAsync(path, token), ansiCodePage()).Text;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            // the file name names a module whose source cannot be read.
            return null;
        }
    }

    private string RelativeUriOf(string root, string path) => fileSystem.Path.GetRelativePath(root, path).Replace('\\', '/');

    // the name of the project of a folder that names none: the folder's.
    private string FolderNameOf(string workspaceRoot)
        => ProjectNameOf(fileSystem.Path.GetFileName(fileSystem.Path.TrimEndingDirectorySeparator(workspaceRoot)));

    /// <summary>
    /// The name of the project a folder gives when nothing else names it (<strong>RD-VBAL §2.2.3</strong>): the folder's name when it is an identifier
    /// (<see cref="VBIdentifier.IsIdentifier"/>: the letters of any script among them), is at most 255 characters long and is not <c>VBA</c> in any case, which
    /// names the standard library; <see cref="RDCoreProject.DefaultName"/> otherwise.
    /// </summary>
    /// <remarks>
    /// A keyword, reserved or not (<c>Public</c>, <c>Input</c>), is kept as the folder writes it. The name is checked as it is given, without Unicode
    /// normalization: a name that writes an accented letter as a letter and a combining mark is not an identifier.
    /// </remarks>
    /// <param name="folderName">The folder's own name, without its path; <see langword="null"/> or empty for a folder that has none, as a drive's root.</param>
    /// <returns>The project's name.</returns>
    public static string ProjectNameOf(string? folderName)
        => folderName is { Length: <= 255 } name
            && VBIdentifier.IsIdentifier(name)
            && !string.Equals(name, "VBA", StringComparison.OrdinalIgnoreCase)
            ? name
            : RDCoreProject.DefaultName;
}
