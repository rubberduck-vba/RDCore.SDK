using Microsoft.Extensions.Options;
using RDCore.SDK.Extensibility.Annotations;
using RDCore.SDK.Platform;
using RDCore.SDK.Server.Configuration;
using System.IO.Abstractions;
using System.Security.Cryptography;

namespace RDCore.SDK.Extensibility;

/// <summary>
/// The <em>validation flags</em> issued by the <em>extension validation</em> service.
/// </summary>
[Flags]
public enum ExtensionValidationFlags
{
    /// <summary>
    /// The extension is valid.
    /// </summary>
    NoFlags = 0,
    /// <summary>
    /// The <c>Title</c> specified in the extension manifest is currently explicitly blocked.
    /// </summary>
    /// <remarks>
    /// Application configuration explicitly lists <c>Blocked</c> extensions.
    /// </remarks>
    Blocked = 1 << 0,
    /// <summary>
    /// The <c>Title</c> specified in the extension manifest is not currently enabled.
    /// </summary>
    /// <remarks>
    /// Application configuration must explicitly list <c>Allowed</c> extensions.
    /// </remarks>
    NotAllowed = 1 << 1,
    /// <summary>
    /// The <c>Title</c> specified in the extension manifest mismatches its folder location: the extensions folder holds no folder of that name, in any case,
    /// or more than one that differ by case only.
    /// </summary>
    /// <remarks>
    /// Folder location <strong>ensures uniqueness of extension titles</strong> available to a given server host. Without its folder, nothing else of the
    /// extension is checked: this is the only flag set.
    /// </remarks>
    LocationMismatch = 1 << 2,
    /// <summary>
    /// The <c>Name</c> specified in the extension manifest does not point to an existing file in this location: the extension's folder holds no file of that
    /// name, in any case, or more than one that differ by case only.
    /// </summary>
    /// <remarks>
    /// The server executable may have been moved, renamed, or deleted. Without its executable, the extension's file hashes are not checked: this is the only
    /// flag set.
    /// </remarks>
    FileNotFound = 1 << 3,
    /// <summary>
    /// The <c>FileHash</c> specified in the extension manifest does not match the file hash (base64-encoded SHA-512) of the discovered executable.
    /// </summary>
    /// <remarks>
    /// The server executable may have been tampered with.
    /// </remarks>
    FileHashMismatch = 1 << 4,
    /// <summary>
    /// The <c>SdkVersion</c> specified in the extension manifest is missing, or is not compatible with the <c>RDCore.SDK</c> the platform runs
    /// with (<see cref="PlatformVersion.IsCompatibleWith"/>).
    /// </summary>
    /// <remarks>
    /// An extension built against another minor version before 1.0, or another major version from 1.0, is not started.
    /// </remarks>
    IncompatibleSdk = 1 << 5,
    /// <summary>
    /// The <c>Annotations</c> specified in the extension manifest are not valid: two of them share a name or an alias, one is not well formed (its parameters
    /// are not in the order a declaration requires, or it is an entry point that annotates no member: <see cref="AnnotationDeclaration.IsWellFormed"/>), or
    /// <c>AnnotationDescriptions</c> describes an annotation or a parameter none of them declares.
    /// </summary>
    /// <remarks>
    /// A catalogue takes an extension's annotations from its manifest (<see cref="AnnotationCatalogue"/>), so an extension whose manifest's annotations
    /// disagree is not started.
    /// </remarks>
    InvalidAnnotations = 1 << 6,
    /// <summary>
    /// The files of the extension's folder are not the ones the <c>FileHashes</c> of its manifest list (<see cref="ExtensionFileHashes"/>): a file
    /// is missing, changed or not listed, or the manifest lists none.
    /// </summary>
    /// <remarks>
    /// The extension's code, settings and resources are in the files beside its executable, which <c>FileHash</c> does not cover: they may have been
    /// changed since the extension was described.
    /// </remarks>
    ContentMismatch = 1 << 7,
}

/// <summary>
/// A service that provides platform extension capabilities.
/// </summary>
public interface IExtensionCapabilityProvider
{
    /// <summary>
    /// Asynchronously validates the availability of the specified <em>capability</em> type.
    /// </summary>
    /// <typeparam name="TCapability">The <em>capability</em> type requested.</typeparam>
    /// <returns>An asynchronous <c>Task</c> that yields a <c>bool</c> that is <c>true</c> if the requested capability is available from thie provider.</returns>
    Task<bool> IsAvailableAsync<TCapability>();
    /// <summary>
    /// Asynchronously requests metadata associated with the specified <em>capability</em> type.
    /// </summary>
    /// <typeparam name="TCapability">The <em>capability</em> type requested.</typeparam>
    /// <typeparam name="T">The type of capability metadata to get from this provider.</typeparam>
    /// <returns>The metadata associated with the requested <em>capability</em> type.</returns>
    Task<T> GetAsync<TCapability,T>() where T : class, new();
}

/// <summary>
/// A service that validates an <em>extension manifest.</em>.
/// </summary>
public interface IExtensionManifestValidationService
{
    /// <summary>
    /// Validates the specified <see cref="ExtensionInfo"/>.
    /// </summary>
    /// <param name="manifest">The deserialized <em>extension manifest</em> metadata.</param>
    /// <returns>A <see cref="ExtensionValidationFlags"/> value that encodes any <em>validation flags</em> (use <c>HasFlags</c>), or <see cref="ExtensionValidationFlags.NoFlags"/> if there are no issues.</returns>
    ExtensionValidationFlags Validate(ExtensionInfo manifest);
}

/// <summary>
/// A service that validates an <em>extension manifest.</em>.
/// </summary>
/// <param name="options">The <em>extensions</em> configuration settings.</param>
/// <param name="fileSystem">Abstracts the <em>file system</em>.</param>
/// <param name="environment">Resolves the extensions folder from the platform root rather than the process working directory.</param>
public class ExtensionManifestValidationService(IOptions<SdkAppOptions> options, IFileSystem fileSystem, IPlatformEnvironment environment) : IExtensionManifestValidationService
{
    // resolve against the platform root: the language server runs with its own subfolder as the
    // working directory, so the raw relative "Extensions" would never match the real location.
    private IDirectoryInfo ExtensionsFolder => fileSystem.DirectoryInfo.New(environment.Resolve(options.Value.Platform.Extensions.Path));

    /// <summary>
    /// The RDCore.SDK version the platform runs with, which an extension's <see cref="ExtensionInfo.SdkVersion"/> must be compatible with
    /// (<see cref="PlatformVersion.IsCompatibleWith"/>): the version of RDCore.SDK's own assembly, such as <c>0.2.1-alpha</c>.
    /// </summary>
    /// <remarks>
    /// It is RDCore.SDK's version, which an extension's assembly references, and not RDCore.SDK.Protocols' (<see cref="RDCoreSdk.Version"/>):
    /// the two packages are versioned apart. It is read as any RDCore package's assembly is (<see cref="RDCoreSdk.VersionOf"/>).
    /// </remarks>
    public static PlatformVersion SdkVersion { get; } = RDCoreSdk.VersionOf(typeof(ExtensionInfo).Assembly);

    /// <summary>
    /// Validates the specified <see cref="ExtensionInfo"/>.
    /// </summary>
    /// <param name="manifest">The deserialized <em>extension manifest</em> metadata.</param>
    /// <returns>A <see cref="ExtensionValidationFlags"/> value that encodes any <em>validation flags</em> (use <c>HasFlags</c>), or <see cref="ExtensionValidationFlags.NoFlags"/> if there are no issues.</returns>
    public ExtensionValidationFlags Validate(ExtensionInfo manifest)
    {
        var flags = FlagNotAllowed(manifest) | FlagBlocked(manifest) | FlagIncompatibleSdk(manifest) | FlagInvalidAnnotations(manifest);
        if (flags == ExtensionValidationFlags.NoFlags)
        {// configuration allows the extension to run.

            if (ExtensionFolder(manifest) is not { } folder)
            {// no folder, or more than one, is the extension's: nothing else can be checked.
                return ExtensionValidationFlags.LocationMismatch;
            }

            if (ExtensionFile(manifest, folder) is not { } file)
            {// no file, or more than one, is the extension's executable.
                return ExtensionValidationFlags.FileNotFound;
            }

            // the extension exists in the expected location.

            flags |= FlagFileHashMismatch(manifest, file);
            // the extension executable matches the file hash specified in the manifest.

            if (flags == ExtensionValidationFlags.NoFlags)
            {
                flags |= FlagContentMismatch(manifest, folder);
                // every file of the extension's folder matches the file hashes the manifest lists.
            }
        }

        return flags;
    }

    private ExtensionValidationFlags FlagNotAllowed(ExtensionInfo manifest)
        => options.Value.Platform.Extensions.Allowed.Contains(manifest.Title)
            ? ExtensionValidationFlags.NoFlags
            : ExtensionValidationFlags.NotAllowed;

    private ExtensionValidationFlags FlagBlocked(ExtensionInfo manifest)
        => !options.Value.Platform.Extensions.Blocked.Any(e => e.Title == manifest.Title)
            ? ExtensionValidationFlags.NoFlags
            : ExtensionValidationFlags.Blocked;

    // a manifest that does not say which SDK the extension was built against is not one this platform can vouch for.
    private static ExtensionValidationFlags FlagIncompatibleSdk(ExtensionInfo manifest)
        => manifest.SdkVersion is { } built && built.IsCompatibleWith(SdkVersion)
            ? ExtensionValidationFlags.NoFlags
            : ExtensionValidationFlags.IncompatibleSdk;

    private static ExtensionValidationFlags FlagInvalidAnnotations(ExtensionInfo manifest)
    {
        // names and aliases compare as VBA names do, without case (AnnotationDeclaration.IsCalled).
        var names = manifest.Annotations.SelectMany(annotation => annotation.Aliases.Prepend(annotation.Name)).ToArray();
        var keys = manifest.Annotations
            .SelectMany(annotation => annotation.Parameters
                .Select(parameter => AnnotationSet.KeyOf(annotation, parameter))
                .Prepend(AnnotationSet.KeyOf(annotation)))
            .ToHashSet(StringComparer.Ordinal);

        return names.Distinct(StringComparer.OrdinalIgnoreCase).Count() == names.Length
            && manifest.Annotations.All(annotation => annotation.IsWellFormed)
            && manifest.AnnotationDescriptions.Values.All(described => described.Keys.All(keys.Contains))
                ? ExtensionValidationFlags.NoFlags
                : ExtensionValidationFlags.InvalidAnnotations;
    }

    // the one folder of the extensions folder named for the extension's title (without case), or none when there is no such folder or more than one.
    private IDirectoryInfo? ExtensionFolder(ExtensionInfo manifest)
    {
        var extensions = ExtensionsFolder;
        if (!extensions.Exists)
        {
            return null;
        }

        var folders = extensions.EnumerateDirectories()
            .Where(folder => string.Equals(folder.Name, manifest.Title, StringComparison.OrdinalIgnoreCase))
            .Take(2)
            .ToArray();
        return folders.Length == 1 ? folders[0] : null;
    }

    // the one file of the extension's folder named for the manifest's Name (without case), or none when there is no such file or more than one:
    // two files that differ by case only leave the executable undetermined, which is a Name that points to no file.
    private static IFileInfo? ExtensionFile(ExtensionInfo manifest, IDirectoryInfo folder)
    {
        var files = folder.EnumerateFiles()
            .Where(file => string.Equals(file.Name, manifest.Name, StringComparison.OrdinalIgnoreCase))
            .Take(2)
            .ToArray();
        return files.Length == 1 ? files[0] : null;
    }

    private ExtensionValidationFlags FlagFileHashMismatch(ExtensionInfo manifest, IFileInfo file)
        => options.Value.Server.UnsafeDevMode || GetFileHash(file) == manifest.FileHash
                ? ExtensionValidationFlags.NoFlags
                : ExtensionValidationFlags.FileHashMismatch;

    private ExtensionValidationFlags FlagContentMismatch(ExtensionInfo manifest, IDirectoryInfo folder)
        => options.Value.Server.UnsafeDevMode || ExtensionFileHashes.Match(manifest.FileHashes, ExtensionFileHashes.Of(folder.FullName))
                ? ExtensionValidationFlags.NoFlags
                : ExtensionValidationFlags.ContentMismatch;

    // base64(SHA512): must match how ExtensionsClient.Describe writes the manifest's file hash.
    private static string GetFileHash(IFileInfo file)
    {
        using var stream = file.OpenRead();
        return Convert.ToBase64String(SHA512.HashData(stream));
    }
}
