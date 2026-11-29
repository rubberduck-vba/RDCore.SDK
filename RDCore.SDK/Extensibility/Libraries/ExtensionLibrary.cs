using RDCore.SDK.Platform;

namespace RDCore.SDK.Extensibility.Libraries;

/// <summary>
/// A library an extension provides to RD-VBA: a project that references it by <see cref="Name"/> binds to the symbols its description declares, and the
/// environment host runs its calls through the provider its factory makes (<see cref="IExtensionLibraryFactory"/>).
/// </summary>
/// <remarks>
/// <para>
/// <c>rdc describe-ext</c> writes one for each <see cref="ProvidesLibraryAttribute{TFactory}"/> of the extension's assembly, in its manifest's
/// <see cref="ExtensionInfo.Libraries"/>. Every path is relative to the extension's folder, with <c>/</c> between its folders.
/// </para>
/// <para>
/// A library of the platform's own of the same name is the one a project binds to: an extension library never shadows a core library.
/// </para>
/// </remarks>
/// <param name="Name">The library's name, as a project's references and the code name it (<c>RDTest</c>).</param>
/// <param name="Description">The library's description file: the symbols it declares, as a description of the platform's <c>Symbols</c> folder does.</param>
/// <param name="Assembly">The file of the assembly that holds <paramref name="Factory"/>.</param>
/// <param name="Factory">The full name of the type that implements <see cref="IExtensionLibraryFactory"/> in <paramref name="Assembly"/>.</param>
public sealed record class ExtensionLibrary(string Name, string Description, string Assembly, string Factory)
{
    /// <summary>
    /// The version of <c>RDCore.SDK</c> that <see cref="Assembly"/> was built against, as it references it; <see langword="null"/> when the manifest does not
    /// say.
    /// </summary>
    /// <remarks>
    /// The environment host refuses a provider whose version is not compatible with its own (<see cref="PlatformVersion.IsCompatibleWith"/>), and the
    /// library's symbols are not offered either. When the manifest does not say, the extension's own <see cref="ExtensionInfo.SdkVersion"/> decides.
    /// </remarks>
    [System.Text.Json.Serialization.JsonConverter(typeof(PlatformVersionJsonConverter))]
    public PlatformVersion? SdkVersion { get; init; }
}
