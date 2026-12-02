using OmniSharp.Extensions.JsonRpc;
using RDCore.SDK.Extensibility.Diagnostics;
using RDCore.SDK.Platform.Protocol;

namespace RDCore.SDK.Extensibility;

/// <summary>
/// The modules of the projects of the workspace, as the language server has them: <see cref="WorkspaceModulesParams"/>. What a test runner finds its tests
/// in when no document is being diagnosed, as when it runs a verb (<see cref="Commands.ICliVerb"/>).
/// </summary>
public sealed class WorkspaceModules : PlatformService
{
    /// <summary>
    /// The method of <see cref="WorkspaceModulesParams"/>.
    /// </summary>
    public const string Method = "rdcore/workspace/modules";

    /// <summary>
    /// The modules of the projects of the workspace (<see cref="WorkspaceModulesParams"/>), read from the language server's answer on a thread with the
    /// stack the platform's parse has (<see cref="Platform.LargeStackThread"/>): a module's syntax tree is as deep as its code nests.
    /// </summary>
    /// <param name="requests">The extension's requests to the language server.</param>
    /// <param name="token">Cancels the request.</param>
    /// <returns>Each project of the workspace, the primary one first, with its modules.</returns>
    public static Task<WorkspaceModulesPayload> ReadAsync(IPlatformRequests requests, CancellationToken token)
        => ReadAsync(requests, workspace => workspace, token);

    /// <summary>
    /// What <paramref name="read"/> makes of the modules of the projects of the workspace (<see cref="WorkspaceModulesParams"/>), which are read from the
    /// language server's answer, and given to it, on a thread with the stack the platform's parse has (<see cref="Platform.LargeStackThread"/>): a walk of a
    /// module's syntax tree goes as deep as its code nests.
    /// </summary>
    /// <typeparam name="T">What is made of the modules.</typeparam>
    /// <param name="requests">The extension's requests to the language server.</param>
    /// <param name="read">Makes it, from each project of the workspace, the primary one first, with its modules.</param>
    /// <param name="token">Cancels the request.</param>
    /// <returns>What <paramref name="read"/> made.</returns>
    public static async Task<T> ReadAsync<T>(IPlatformRequests requests, Func<WorkspaceModulesPayload, T> read, CancellationToken token)
    {
        var answer = await requests.SendAsync<WorkspaceModulesParams, PlatformJsonEnvelope>(new WorkspaceModulesParams(), token);
        return Platform.LargeStackThread.Run(() => read(answer.Unwrap<WorkspaceModulesPayload>()));
    }
}

/// <summary>
/// Request for <c>rdcore/workspace/modules</c>, which an extension sends the language server: the modules of each project of the workspace, parsed, with
/// what the environment host's static pass found out about each.
/// </summary>
/// <remarks>
/// <para>
/// The answer is a <see cref="PlatformJsonEnvelope"/> of a <see cref="WorkspaceModulesPayload"/>: a parse result's tree is polymorphic, and only
/// <see cref="PlatformJson"/> round-trips it. Each project's modules are the ones the extension is sent when the project is diagnosed
/// (<see cref="DiagnoseProjectModulesPayload"/>), for the static phase (<see cref="AnalysisPhase.Static"/>).
/// </para>
/// <para>
/// The language server answers once the workspace is defined in the environment host, and refuses the request of an extension that does not declare the
/// <see cref="WorkspaceModules"/> platform service (<see cref="UsesPlatformServiceAttribute{TService}"/>).
/// </para>
/// </remarks>
[Method(WorkspaceModules.Method, Direction.ServerToClient)]
public record class WorkspaceModulesParams : MediatR.IRequest<PlatformJsonEnvelope>;

/// <summary>
/// The modules of the projects of the workspace (<see cref="WorkspaceModulesParams"/>).
/// </summary>
/// <param name="Projects">Each project of the workspace, the primary one first, with its project file and its modules.</param>
public record class WorkspaceModulesPayload(IReadOnlyList<DiagnoseProjectModulesPayload> Projects);
