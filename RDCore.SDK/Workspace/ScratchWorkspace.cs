using System.IO.Abstractions;

namespace RDCore.SDK.Workspace;

/// <summary>
/// The workspace a platform process makes for itself when it is given none: a private, empty folder named for the process, deleted when the process is done
/// with it.
/// </summary>
/// <remarks>
/// <para>
/// Every component of the platform reads its workspace from a folder: the language server, the servers it starts and the environment host are separate
/// processes, each told the same root. A process given none - the interactive shell, a language server whose client opens no folder
/// (<see cref="Server.RDCorePlatformServerHost{TApp}"/>) - makes a real folder of its own and is started on it, so there is one path, whatever the client
/// opened. An empty folder is a project the platform makes up, with no modules and no references, named <see cref="RDCoreProject.DefaultName"/> as
/// MS-VBA names a new project; a document the client opens is in no project of it, and so a project of its own.
/// </para>
/// <para>
/// It is <c>RDCore/scratch/&lt;process id&gt;</c> under the temporary folder: one per process, so two processes never share one. A process that is killed
/// leaves its folder behind, which the next process of that id empties and takes. The environment host keeps the current directory where it is in a scratch
/// workspace (<see cref="Is"/>): it is no folder of the user's.
/// </para>
/// </remarks>
public sealed class ScratchWorkspace : IDisposable
{
    private readonly IFileSystem _fileSystem;
    private bool _disposed;

    private ScratchWorkspace(IFileSystem fileSystem, string root)
    {
        _fileSystem = fileSystem;
        Root = root;
    }

    /// <summary>The full path of the workspace's folder: the workspace root the platform is started on.</summary>
    public string Root { get; }

    /// <summary>
    /// The folder the scratch workspaces are made in, one for each process: <c>RDCore/scratch</c> under the temporary folder.
    /// </summary>
    /// <param name="fileSystem">The file system whose temporary folder it is under.</param>
    /// <returns>Its full path, with no separator at its end.</returns>
    public static string Folder(IFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        return fileSystem.Path.TrimEndingDirectorySeparator(
            fileSystem.Path.GetFullPath(fileSystem.Path.Combine(fileSystem.Path.GetTempPath(), "RDCore", "scratch")));
    }

    /// <summary>
    /// Whether a folder is the scratch workspace of a process, this one or another.
    /// </summary>
    /// <param name="fileSystem">The file system the folder is on.</param>
    /// <param name="root">The folder's path.</param>
    /// <returns><see langword="true"/> when the folder is directly under <see cref="Folder"/>.</returns>
    public static bool Is(IFileSystem fileSystem, string root)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(root);
        return fileSystem.Path.GetDirectoryName(fileSystem.Path.TrimEndingDirectorySeparator(fileSystem.Path.GetFullPath(root))) is { } parent
            && string.Equals(parent, Folder(fileSystem), WorkspacePaths.Comparison);
    }

    /// <summary>
    /// Makes this process's scratch workspace, empty: what a process of the same id left in it is deleted first.
    /// </summary>
    /// <param name="fileSystem">The file system to make it on.</param>
    /// <returns>The workspace, which deletes its folder when it is disposed of.</returns>
    /// <exception cref="IOException">The folder cannot be made, or what is in it cannot be deleted.</exception>
    public static ScratchWorkspace Create(IFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        var root = fileSystem.Path.Combine(Folder(fileSystem), Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (fileSystem.Directory.Exists(root))
        {
            fileSystem.Directory.Delete(root, recursive: true);
        }

        fileSystem.Directory.CreateDirectory(root);
        return new ScratchWorkspace(fileSystem, root);
    }

    /// <summary>
    /// Deletes the workspace's folder and what is in it. A folder that cannot be deleted is left behind, as a killed process's is.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        try
        {
            if (_fileSystem.Directory.Exists(Root))
            {
                _fileSystem.Directory.Delete(Root, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // litter, not a failure worth reporting on the way out: the next process of the same id empties it.
        }
    }
}
