using RDCore.SDK.Platform;
using System.Reflection;

namespace RDCore.SDK.Extensibility.Libraries;

/// <summary>
/// Says that an extension provides a library to RD-VBA, whose calls run through the provider that <typeparamref name="TFactory"/> makes
/// (<see cref="ExtensionLibrary"/>).
/// </summary>
/// <remarks>
/// <para>
/// Applied to the extension's assembly, the one beside its executable that <c>rdc describe-ext</c> reads. <typeparamref name="TFactory"/> may be a type of
/// another assembly of the extension's folder: the environment host loads that assembly and the ones it depends on, not the extension's server, into a
/// load context of the extension's own, so the provider needs nothing of the extension's server.
/// </para>
/// <para>
/// <c>[assembly: ProvidesLibrary&lt;RDTestLibraryFactory&gt;("RDTest")]</c> provides the library <c>RDTest</c>, described in <c>Symbols/RDTest.json</c>.
/// </para>
/// </remarks>
/// <typeparam name="TFactory">
/// The type that makes the library's provider: a public class with a public constructor, whose parameters the host's services give
/// (<see cref="ExtensionLibraries.Factories"/>). Only a parameterless one can be made where the host has no services, as in a built program.
/// </typeparam>
/// <param name="name">The library's name, as a project's references and the code name it.</param>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class ProvidesLibraryAttribute<TFactory>(string name) : Attribute, IProvidedLibrary
    where TFactory : IExtensionLibraryFactory
{
    /// <summary>
    /// The library's name, as a project's references and the code name it.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// The library's description file, relative to the extension's folder, with <c>/</c> between its folders: <c>Symbols/&lt;Name&gt;.json</c> unless it says
    /// otherwise.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// The type that makes the library's provider.
    /// </summary>
    public Type FactoryType => typeof(TFactory);
}

/// <summary>
/// A library an assembly says it provides (<see cref="ProvidesLibraryAttribute{TFactory}"/>), whatever its factory's type.
/// </summary>
public interface IProvidedLibrary
{
    /// <summary>
    /// The library's name.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// The library's description file, relative to the extension's folder; <see langword="null"/> for <c>Symbols/&lt;Name&gt;.json</c>.
    /// </summary>
    string? Description { get; }

    /// <summary>
    /// The type that makes the library's provider.
    /// </summary>
    Type FactoryType { get; }
}

/// <summary>
/// Reads the libraries an extension's assembly says it provides (<see cref="ProvidesLibraryAttribute{TFactory}"/>).
/// </summary>
public static class ProvidedLibraries
{
    /// <summary>
    /// The folder of an extension that holds the description of a library that names no other: <c>Symbols</c>.
    /// </summary>
    public const string DescriptionsFolder = "Symbols";

    /// <summary>
    /// The libraries <paramref name="assembly"/> says it provides, as an extension's manifest lists them (<see cref="ExtensionInfo.Libraries"/>), in the
    /// order of its attributes.
    /// </summary>
    /// <param name="assembly">The extension's assembly.</param>
    /// <returns>None for an assembly that provides no library.</returns>
    /// <exception cref="InvalidOperationException">Two of its attributes name one library.</exception>
    public static IReadOnlyList<ExtensionLibrary> Reflect(Assembly assembly)
    {
        var sdkName = typeof(ExtensionInfo).Assembly.GetName().Name;
        var libraries = new List<ExtensionLibrary>();
        foreach (var provided in assembly.GetCustomAttributes().OfType<IProvidedLibrary>())
        {
            if (libraries.Any(library => string.Equals(library.Name, provided.Name, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException($"The library '{provided.Name}' is provided twice.");
            }

            var factoryAssembly = provided.FactoryType.Assembly;
            var referencedSdk = factoryAssembly.GetReferencedAssemblies()
                .FirstOrDefault(reference => string.Equals(reference.Name, sdkName, StringComparison.Ordinal))?.Version;
            libraries.Add(new ExtensionLibrary(
                provided.Name,
                provided.Description ?? $"{DescriptionsFolder}/{provided.Name}.json",
                factoryAssembly.GetName().Name + ".dll",
                provided.FactoryType.FullName!)
            {
                SdkVersion = referencedSdk is null ? null : PlatformVersionJsonConverter.Of(referencedSdk),
            });
        }

        return libraries;
    }
}
