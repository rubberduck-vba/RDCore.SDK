using RDCore.SDK.Platform.Components;
using System.Reflection;

namespace RDCore.SDK.Extensibility;

/// <summary>
/// A service of the platform that an extension asks the language server for (<see cref="RDCorePlatformRequests"/>), which it declares it uses
/// (<see cref="UsesPlatformServiceAttribute{TService}"/>).
/// </summary>
/// <remarks>
/// The language server refuses a request of a service from an extension whose manifest does not list it (<see cref="ExtensionInfo.PlatformServices"/>).
/// </remarks>
public abstract class PlatformService
{
    /// <summary>
    /// The name a manifest lists the service by: the name of its type.
    /// </summary>
    /// <typeparam name="TService">The service.</typeparam>
    public static string NameOf<TService>() where TService : PlatformService => typeof(TService).Name;
}

/// <summary>
/// Running the procedures of a project in run sessions: <see cref="RDCorePlatformRequests.RunOpen"/>, <see cref="RDCorePlatformRequests.RunExecute"/> and
/// <see cref="RDCorePlatformRequests.RunClose"/>. What a test runner uses.
/// </summary>
/// <remarks>
/// The extension declares the service (<see cref="UsesPlatformServiceAttribute{TService}"/>), or the language server refuses each request.
/// </remarks>
public sealed class RunProcedures : PlatformService
{
    /// <summary>
    /// Opens a run session of a project of the workspace (<see cref="RunOpenParams"/>), which the language server relays to the environment host.
    /// </summary>
    /// <param name="requests">The extension's requests to the language server.</param>
    /// <param name="project">The project file (<c>.rdproj</c>) of the project to run.</param>
    /// <param name="token">Cancels the request.</param>
    /// <returns>The session, which closes when it is disposed.</returns>
    public static async Task<RunProcedureSession> OpenAsync(IPlatformRequests requests, Uri project, CancellationToken token)
    {
        var opened = await requests.SendRequestAsync<RunOpenParams, HostRunSessionOpenResult>(new RunOpenParams { ProjectUri = project }, token);
        return new RunProcedureSession(requests, opened.SessionId);
    }
}

/// <summary>
/// The static semantics of the code of the workspace: <see cref="RDCorePlatformRequests.StaticLetCoercion"/>.
/// </summary>
public sealed class StaticSemantics : PlatformService;

/// <summary>
/// Says that an extension sends the language server the requests of a platform service.
/// </summary>
/// <remarks>
/// Applied to the extension's assembly; <c>rdc describe-ext</c> lists the services in the manifest's <see cref="ExtensionInfo.PlatformServices"/>.
/// </remarks>
/// <typeparam name="TService">The service.</typeparam>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class UsesPlatformServiceAttribute<TService> : Attribute
    where TService : PlatformService
{ }

/// <summary>
/// Reads the <see cref="UsesPlatformServiceAttribute{TService}"/> attributes of an extension's assembly.
/// </summary>
public static class UsedPlatformServices
{
    /// <summary>
    /// The names of the services <paramref name="assembly"/> says it uses (<see cref="PlatformService.NameOf{TService}"/>), each once.
    /// </summary>
    /// <param name="assembly">The extension's assembly.</param>
    public static IReadOnlyList<string> Reflect(Assembly assembly)
        => [.. assembly.GetCustomAttributes()
            .Select(attribute => attribute.GetType())
            .Where(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(UsesPlatformServiceAttribute<>))
            .Select(type => type.GetGenericArguments()[0].Name)
            .Distinct(StringComparer.Ordinal)];
}
