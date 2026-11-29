using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RDCore.SDK.Platform;
using RDCore.SDK.Runtime.Libraries;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;

namespace RDCore.SDK.Extensibility.Libraries;

/// <summary>
/// The libraries the platform's extensions provide to RD-VBA (<see cref="ExtensionInfo.Libraries"/>): the source of their descriptions, and the factories of
/// their providers (<see cref="Factories"/>).
/// </summary>
/// <remarks>
/// <para>
/// The extensions are the ones <see cref="IExtensionsProvider.Discover"/> finds, discovered once, on first use. A library is offered only when the
/// <c>RDCore.SDK</c> it was built against (<see cref="ExtensionLibrary.SdkVersion"/>, or the extension's <see cref="ExtensionInfo.SdkVersion"/> when the
/// library does not say) is compatible with the platform's (<see cref="ExtensionManifestValidationService.SdkVersion"/>); a library that is not, or whose
/// description cannot be read, is logged as a warning that says why, and neither its symbols nor its calls are offered. When two extensions provide a
/// library of one name, the first extension's is offered.
/// </para>
/// <para>
/// <see cref="AppHost{TApp}"/> composes the descriptions after those of the platform's <c>Symbols</c> folder, so that a core library is never shadowed.
/// </para>
/// </remarks>
/// <param name="extensions">Discovers the platform's extensions.</param>
/// <param name="options">The platform's settings: where its extensions are (<see cref="ExtensionsOptions.Path"/>).</param>
/// <param name="environment">Resolves the extensions' folder from the platform root.</param>
/// <param name="fileSystem">Reads the libraries' description files.</param>
/// <param name="logger">Logs the libraries that are not offered.</param>
public sealed class ExtensionLibraries(
    IExtensionsProvider extensions,
    IOptions<SdkAppOptions> options,
    IPlatformEnvironment environment,
    IFileSystem fileSystem,
    ILogger<ExtensionLibraries> logger) : ILibrarySource
{
    private readonly record struct Offered(ExtensionInfo Extension, string Folder, ExtensionLibrary Library, LibraryDescription Description);

    private Lazy<IReadOnlyList<Offered>>? _offered;
    private Lazy<IReadOnlyList<LoadedExtensionLibrary>>? _factories;

    // one Lazy is published whichever thread asks first, so the extensions are discovered once.
    private IReadOnlyList<Offered> OfferedLibraries => LazyInitializer.EnsureInitialized(ref _offered, () => new(Discover)).Value;

    /// <summary>
    /// The factories of the offered libraries' providers, in the order of the extensions and of their libraries, loaded on first use.
    /// </summary>
    /// <remarks>
    /// Each extension's assemblies load into a load context of the extension's own, in which an assembly the platform's process can load is the platform's
    /// (<c>RDCore.SDK</c>, <c>RDCore.SDK.Protocols</c>, the .NET libraries), and any other is the one of the extension's folder. A factory that cannot be
    /// loaded or made is logged as a warning and left out; its library's symbols are still offered, and its calls fail as calls of a library with no
    /// provider do.
    /// </remarks>
    public IReadOnlyList<LoadedExtensionLibrary> Factories => LazyInitializer.EnsureInitialized(ref _factories, () => new(LoadFactories)).Value;

    /// <summary>
    /// The names of the offered libraries.
    /// </summary>
    public IEnumerable<string> Names => OfferedLibraries.Select(offered => offered.Library.Name);

    /// <summary>
    /// Gets the description of an offered library.
    /// </summary>
    /// <param name="name">The library's name; the case of it does not matter.</param>
    /// <param name="description">The description.</param>
    /// <returns><see langword="false"/> when no extension offers a library of the name.</returns>
    public bool TryGet(string name, [NotNullWhen(true)] out LibraryDescription? description)
    {
        description = OfferedLibraries
            .FirstOrDefault(offered => string.Equals(offered.Library.Name, name, StringComparison.OrdinalIgnoreCase))
            .Description;
        return description is not null;
    }

    private IReadOnlyList<Offered> Discover()
    {
        var root = environment.Resolve(options.Value.Platform.Extensions.Path);
        var offered = new List<Offered>();
        foreach (var extension in extensions.Discover())
        {
            var folder = Path.Combine(root, extension.Title);
            foreach (var library in extension.Libraries)
            {
                if (Refusal(extension, folder, library, offered) is { } reason)
                {
                    Warn(extension, library, reason);
                    continue;
                }

                try
                {
                    var description = LibraryJson.Read(fileSystem.File.ReadAllText(Path.Combine(folder, library.Description)));
                    if (string.Equals(description.Name, library.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        offered.Add(new(extension, folder, library, description));
                    }
                    else
                    {
                        Warn(extension, library, $"its description '{library.Description}' describes the library '{description.Name}'");
                    }
                }
                catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    Warn(extension, library, $"its description '{library.Description}' cannot be read: {exception.Message}");
                }
            }
        }

        return offered;
    }

    private static string? Refusal(ExtensionInfo extension, string folder, ExtensionLibrary library, IReadOnlyList<Offered> offered)
    {
        var sdk = ExtensionManifestValidationService.SdkVersion;
        if ((library.SdkVersion ?? extension.SdkVersion) is not { } built)
        {
            return $"it does not say which RDCore.SDK it is built against, and the platform runs RDCore.SDK {sdk.Text}";
        }

        if (!built.IsCompatibleWith(sdk))
        {
            return $"it is built against RDCore.SDK {built.Text}, and the platform runs RDCore.SDK {sdk.Text}";
        }

        if (!IsInFolder(folder, library.Description) || !IsInFolder(folder, library.Assembly))
        {
            return "its files are not in the extension's folder";
        }

        return offered.FirstOrDefault(each => string.Equals(each.Library.Name, library.Name, StringComparison.OrdinalIgnoreCase)) is { Extension: { } first }
            ? $"the extension '{first.Title}' provides a library of that name"
            : null;
    }

    // a relative path of the manifest that leads out of the extension's folder is not one of its files.
    private static bool IsInFolder(string folder, string relative)
    {
        try
        {
            return !Path.IsPathRooted(relative) && PlatformRootConfinement.IsUnder(folder, Path.Combine(folder, relative));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private IReadOnlyList<LoadedExtensionLibrary> LoadFactories()
    {
        var contexts = new Dictionary<string, ExtensionLibraryLoadContext>(StringComparer.OrdinalIgnoreCase);
        var factories = new List<LoadedExtensionLibrary>();
        foreach (var (extension, folder, library, _) in OfferedLibraries)
        {
            try
            {
                if (!contexts.TryGetValue(extension.Title, out var context))
                {
                    context = new ExtensionLibraryLoadContext(extension.Title, folder);
                    contexts[extension.Title] = context;
                }

                var assembly = context.LoadFromAssemblyPath(Path.GetFullPath(Path.Combine(folder, library.Assembly)));
                var type = assembly.GetType(library.Factory, throwOnError: true)!;
                var factory = Activator.CreateInstance(type) as IExtensionLibraryFactory
                    ?? throw new InvalidOperationException($"'{library.Factory}' does not implement {nameof(IExtensionLibraryFactory)}.");
                factories.Add(new(extension.Title, library, factory));
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Warn(extension, library, $"its provider cannot be made: {exception.Message}");
            }
        }

        return factories;
    }

    private void Warn(ExtensionInfo extension, ExtensionLibrary library, string reason)
    {
        if (logger.IsEnabled(LogLevel.Warning))
        {
            logger.LogWarning("The library '{library}' of the extension '{extension}' is not offered: {reason}.", library.Name, extension.Title, reason);
        }
    }

    // the context of one extension's assemblies: the platform's own copy of an assembly it can load, so that the contract's types are the platform's.
    private sealed class ExtensionLibraryLoadContext(string title, string folder) : AssemblyLoadContext($"RDCore extension {title}")
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            try
            {
                return Default.LoadFromAssemblyName(assemblyName);
            }
            catch (FileNotFoundException)
            {
                // not the platform's: the extension's own.
            }

            var file = assemblyName.Name + ".dll";
            var path = string.IsNullOrEmpty(assemblyName.CultureName) ? Path.Combine(folder, file) : Path.Combine(folder, assemblyName.CultureName, file);
            return File.Exists(path) ? LoadFromAssemblyPath(Path.GetFullPath(path)) : null;
        }
    }
}

/// <summary>
/// The factory of an extension library's provider, as <see cref="ExtensionLibraries.Factories"/> loaded it.
/// </summary>
/// <param name="Extension">The title of the extension that provides the library.</param>
/// <param name="Library">The library, as the extension's manifest lists it.</param>
/// <param name="Factory">The factory, made in the extension's load context.</param>
public sealed record class LoadedExtensionLibrary(string Extension, ExtensionLibrary Library, IExtensionLibraryFactory Factory);
