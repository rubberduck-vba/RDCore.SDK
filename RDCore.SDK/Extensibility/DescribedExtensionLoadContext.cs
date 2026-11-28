using System.Reflection;
using System.Runtime.Loader;

namespace RDCore.SDK.Extensibility;

/// <summary>
/// The collectible context <see cref="ExtensionsClient.Describe"/> reads an extension's assembly into. Each assembly of the extension's folder is read
/// into memory, so no file of the folder stays open; an assembly the caller's process can load is the caller's. Disposing it unloads it.
/// </summary>
/// <param name="assemblyPath">The full path of the extension's assembly.</param>
internal sealed class DescribedExtensionLoadContext(string assemblyPath) : AssemblyLoadContext("RDCore.SDK describe", isCollectible: true), IDisposable
{
    private readonly string _folder = Path.GetDirectoryName(assemblyPath)!;

    /// <summary>
    /// Unloads the context: the runtime frees its assemblies once nothing refers to them.
    /// </summary>
    public void Dispose() => Unload();

    /// <summary>
    /// Reads the extension's assembly.
    /// </summary>
    /// <returns>The assembly, in this context.</returns>
    /// <exception cref="IOException">The assembly cannot be read.</exception>
    /// <exception cref="BadImageFormatException">The file is not an assembly.</exception>
    public Assembly LoadExtension() => LoadInMemory(assemblyPath);

    /// <summary>
    /// The caller's assembly of the name, when its process can load one: RDCore.SDK, the .NET libraries, and what the caller ships with. Otherwise the
    /// one of the extension's folder, a satellite in the folder of its culture; null when the folder has none, which fails the load as it does in
    /// any context.
    /// </summary>
    /// <param name="assemblyName">The assembly an assembly of the extension references.</param>
    /// <returns>The assembly; null when neither the caller nor the folder has one.</returns>
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        try
        {
            return Default.LoadFromAssemblyName(assemblyName);
        }
        catch (FileNotFoundException)
        {
            // not the caller's: the extension's own.
        }

        var file = assemblyName.Name + ".dll";
        var path = string.IsNullOrEmpty(assemblyName.CultureName)
            ? Path.Combine(_folder, file)
            : Path.Combine(_folder, assemblyName.CultureName, file);
        return File.Exists(path) ? LoadInMemory(path) : null;
    }

    private Assembly LoadInMemory(string path)
    {
        using var image = new MemoryStream(File.ReadAllBytes(path));
        return LoadFromStream(image);
    }
}
