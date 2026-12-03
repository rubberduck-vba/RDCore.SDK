using MediatR;
using OmniSharp.Extensions.LanguageServer.Protocol.Server;
using RDCore.SDK.Platform.Components;
using RDCore.SDK.Platform.Protocol;

namespace RDCore.SDK.Extensibility;

/// <summary>
/// What an extension sends the language server: the requests of the platform services it uses (<see cref="PlatformService"/>,
/// <see cref="RDCorePlatformRequests"/>).
/// </summary>
/// <remarks>
/// The server app of an extension (<see cref="Server.RDCoreServerApp"/> as <see cref="Client.CoreServerComponent.Extension"/>) registers
/// <see cref="LanguageServerPlatformRequests"/> as this service, for its handlers and verbs to be made with.
/// </remarks>
public interface IPlatformRequests
{
    /// <summary>
    /// Sends the language server a request, and gives its answer.
    /// </summary>
    /// <typeparam name="TParams">The type of the request (<see cref="RDCorePlatformRequests"/>).</typeparam>
    /// <typeparam name="TResult">The type of its answer.</typeparam>
    /// <param name="request">The request.</param>
    /// <param name="token">Cancels the request.</param>
    /// <returns>The language server's answer.</returns>
    Task<TResult> SendAsync<TParams, TResult>(TParams request, CancellationToken token) where TParams : IRequest<TResult>;
}

/// <summary>
/// The requests an extension sends the language server over the connection of the server app it runs in (<see cref="IPlatformRequests"/>).
/// </summary>
/// <param name="server">The extension's connection to the language server.</param>
public sealed class LanguageServerPlatformRequests(ILanguageServerFacade server) : IPlatformRequests
{
    /// <inheritdoc/>
    public async Task<TResult> SendAsync<TParams, TResult>(TParams request, CancellationToken token) where TParams : IRequest<TResult>
        => await server.SendRequest(request, token);
}

/// <summary>
/// Run sessions of the <see cref="RunProcedures"/> platform service: <see cref="RunOpenParams"/>, <see cref="RunExecuteParams"/> and
/// <see cref="RunCloseParams"/>, which the language server relays to the environment host. What a test runner runs its tests in.
/// </summary>
/// <remarks>
/// The extension declares the service (<see cref="UsesPlatformServiceAttribute{TService}"/>), or the language server refuses each request.
/// </remarks>
/// <param name="requests">The extension's requests to the language server.</param>
public sealed class RunProcedureSessions(IPlatformRequests requests)
{
    /// <summary>
    /// Opens a run session of a project of the workspace (<see cref="RunOpenParams"/>).
    /// </summary>
    /// <param name="project">The project file (<c>.rdproj</c>) of the project to run.</param>
    /// <param name="token">Cancels the request.</param>
    /// <returns>The session, which closes when it is disposed.</returns>
    public async Task<RunProcedureSession> OpenAsync(Uri project, CancellationToken token)
    {
        var opened = await requests.SendAsync<RunOpenParams, HostRunSessionOpenResult>(new RunOpenParams { ProjectUri = project }, token);
        return new RunProcedureSession(requests, opened.SessionId);
    }
}

/// <summary>
/// A run session of a project (<see cref="RunProcedureSessions.OpenAsync"/>): its procedures run in it one at a time, and its module-level state lasts from
/// one run to the next until a run resets it (<see cref="HostRunSessionExecuteResult.SessionReset"/>). Disposing it closes it.
/// </summary>
public sealed class RunProcedureSession : IAsyncDisposable
{
    private readonly IPlatformRequests _requests;
    private int _closed;

    internal RunProcedureSession(IPlatformRequests requests, string id)
    {
        _requests = requests;
        Id = id;
    }

    /// <summary>
    /// The session's id, as the language server named it for the extension.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Runs one procedure of the session's project (<see cref="RunExecuteParams"/>), unattended.
    /// </summary>
    /// <param name="module">The programmatic name of the module that declares the procedure.</param>
    /// <param name="procedure">The name of the procedure.</param>
    /// <param name="arguments">The arguments, in the procedure's declared parameter order.</param>
    /// <param name="token">Cancels the run, which resets the session.</param>
    /// <param name="fakes">The fakes the run starts with, which replace the session's; <see langword="null"/> keeps the session's table.</param>
    /// <returns>
    /// How the run ended, with what the providers of extensions' libraries reported during it (<see cref="HostRunSessionExecuteResult.ReportsOf"/>).
    /// </returns>
    public Task<HostRunSessionExecuteResult> ExecuteAsync(string module, string procedure, IReadOnlyList<RunValue> arguments, CancellationToken token,
        FakesTable? fakes = null)
        => _requests.SendAsync<RunExecuteParams, HostRunSessionExecuteResult>(
            new RunExecuteParams { SessionId = Id, ModuleName = module, EntryPoint = procedure, Arguments = arguments, Fakes = fakes }, token);

    /// <summary>
    /// Closes the session (<see cref="RunCloseParams"/>), once, whatever its last run's outcome: the close is not cancelled with a cancelled run.
    /// </summary>
    /// <returns>Completes when the language server has answered the close.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _closed, 1) == 0)
        {
            await _requests.SendAsync<RunCloseParams, HostRunSessionCloseResult>(new RunCloseParams { SessionId = Id }, CancellationToken.None);
        }
    }
}
