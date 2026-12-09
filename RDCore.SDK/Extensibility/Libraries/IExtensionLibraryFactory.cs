using RDCore.SDK.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;

namespace RDCore.SDK.Extensibility.Libraries;

/// <summary>
/// Makes the provider that runs the calls of an extension's library (<see cref="ProvidesLibraryAttribute{TFactory}"/>) in one runtime session.
/// </summary>
/// <remarks>
/// <para>
/// The environment host makes one provider per session, as it composes the session's pipeline: what a provider keeps is that session's. The pipeline asks
/// the platform's own providers first, then the extensions' libraries, in the order of the extensions and of their libraries, and the automation servers
/// last: a core library is never shadowed, and a call of an extension's library never reaches an automation server.
/// </para>
/// <para>
/// A provider's calls are in <see cref="ExecutionCategory.Workspace"/>, which the execution policy never refuses, unless it says otherwise
/// (<see cref="IExternalCallProvider.CategoryOf(ExternalCallRequest)"/>). An exception that <see cref="Create"/> or the provider throws is an internal
/// error of the call it was made for, and the session goes on.
/// </para>
/// </remarks>
public interface IExtensionLibraryFactory
{
    /// <summary>
    /// Makes the provider of the library's calls in <paramref name="session"/>.
    /// </summary>
    /// <param name="session">The session the provider runs calls in.</param>
    /// <param name="runtime">What the provider may reach of RD-VBA in <paramref name="session"/>, for this library.</param>
    /// <returns>The provider, which answers only the calls of the library's members (<see cref="IExternalCallProvider.CanDispatch"/>).</returns>
    IExternalCallProvider Create(IRuntimeSession session, IExtensionRuntime runtime);
}
