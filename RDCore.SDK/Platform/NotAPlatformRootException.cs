using System.Globalization;
using RDCore.SDK.Client;

namespace RDCore.SDK.Platform;

/// <summary>
/// This exception is thrown when the folder of a process that sits at the platform root, <c>rdc</c>, holds no platform manifest
/// (<c>rdcore.json</c>), its command line names no root with <c>--platform-root</c>, and no process that started it as a server gave it one
/// (<see cref="PlatformEnvironment.ApplyOwnFolderAsRoot(string[])"/>).
/// </summary>
/// <remarks>
/// The folder is the one that holds the process's own files (<see cref="AppContext.BaseDirectory"/>), whatever its working directory is. No other
/// folder is tried: <c>rdc</c> is at the root of its platform, beside <c>rdcore.json</c>.
/// </remarks>
/// <param name="folder">The folder of the process's own files, as a full path.</param>
public sealed class NotAPlatformRootException(string folder)
    : BadConfigurationException(
        string.Format(CultureInfo.CurrentCulture, Exceptions.NotAPlatformRootException_Message, folder),
        Exceptions.NotAPlatformRootException_Verbose)
{
    /// <summary>
    /// The folder of the process's own files, as a full path: the folder that holds no <c>rdcore.json</c>.
    /// </summary>
    public string Folder { get; } = folder;
}
