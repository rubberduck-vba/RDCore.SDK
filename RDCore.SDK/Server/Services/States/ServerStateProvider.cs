using Microsoft.Extensions.Options;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using RDCore.SDK.Server.Configuration;

namespace RDCore.SDK.Server.Services.States;

/// <summary>
/// Defines methods for managing and transitioning the operational lifecycle state of a <c>ServerApp</c> instance.
/// </summary>
public interface IServerStateProvider
{
    /// <summary>
    /// Gets the current <c>ServerState</c>.
    /// </summary>
    ServerState State { get; }
    /// <summary>
    /// Gets a <see cref="CancellationTokenSource"/> that expires when a <c>Shutdown</c> request is handled.
    /// </summary>
    CancellationTokenSource ShutdownRequestTokenSource { get; }
    /// <summary>
    /// Gets the <see cref="CancellationTokenSource"/> that expires when an <c>Exit</c> notification is handled.
    /// </summary>
    /// <remarks>
    /// ⚠️ This token <strong>terminates</strong> the server process. The process should exit with the current <c>ExitCode</c>.
    /// </remarks>
    CancellationTokenSource ProcessTokenSource { get; }
    /// <summary>
    /// Sets the server state to <see cref="InitializingServerState"/> if the current state is <see cref="StartingServerState"/>, otherwise throws an <see cref="InvalidServerStateException"/>.
    /// </summary>
    /// <exception cref="InvalidServerStateException"></exception>
    void OnInitialize();
    /// <summary>
    /// Sets the server state to <see cref="RunningServerState"/> at the trace level the client asked for in its <c>initialize</c> request, if the current state
    /// is <see cref="InitializingServerState"/>, otherwise throws an <see cref="InvalidServerStateException"/>.
    /// </summary>
    /// <param name="trace">
    /// The <c>trace</c> of the client's <c>initialize</c> request (<strong>LSP 3.17</strong> §Initialize Request); <see cref="InitializeTrace.Off"/> when
    /// the request omits it.
    /// </param>
    /// <exception cref="InvalidServerStateException">
    /// The server is not initializing: it has not received <c>initialize</c> yet, or it is past it (running, shutting down or exiting).
    /// </exception>
    void OnInitialized(InitializeTrace trace);
    /// <summary>
    /// Sets the server state to <c>ShuttingDown</c> if the current state is a <see cref="RunningServerState"/>, otherwise throws an
    /// <see cref="InvalidServerStateException"/>; cancels the <c>RequestToken</c>, and exits anyway if no <c>Exit</c> follows within the server's
    /// <see cref="SdkServerOptions.ShutdownTimeoutSeconds"/>.
    /// </summary>
    /// <exception cref="InvalidServerStateException"></exception>
    void OnShutdown();
    /// <summary>
    /// Sets the server state to <see cref="ExitingServerState"/>, from any state, and cancels the <c>ProcessToken</c> (causes an immediate process exit).
    /// The exit code is <c>0</c> only after a <c>Shutdown</c> request.
    /// </summary>
    void OnExit();
    /// <summary>
    /// Records an <em>unrecoverable</em> condition (for example, an essential child component was lost) and
    /// stops the server deliberately: it transitions through <c>ShuttingDown</c> to <see cref="ExitingServerState"/>
    /// so the process exits with code <c>0</c> and a supervising client follows it down rather than restarting it.
    /// Idempotent; valid from any non-terminal state.
    /// </summary>
    void OnFatalError();
    /// <summary>
    /// Sets the server state to <see cref="RunningTracelessServerState"/>.
    /// </summary>
    void OnTraceOff();
    /// <summary>
    /// Sets the server state to <see cref="RunningServerState"/> with tracing enabled.
    /// </summary>
    void OnTraceMessages();
    /// <summary>
    /// Sets the server state to <see cref="RunningServerState"/> with <em>verbose</em> tracing enabled.
    /// </summary>
    void OnTraceVerbose();
}

/// <summary>
/// Manages the operational lifecycle state of a <c>ServerApp</c> instance.
/// </summary>
/// <remarks>
/// 👉 It keeps the server's settings object, not the options service, so that it <strong>survives the destruction</strong> of the application host in case of a
/// hard crash; a setting is read off that object when it is used.
/// </remarks>
public sealed class ServerStateProvider : IServerStateProvider, IDisposable
{
    private readonly SdkServerOptions _options;
    private readonly CancellationTokenSource _processTokenSource = new();
    private readonly CancellationTokenSource _requestTokenSource = new();
    private readonly ITimer _shutdownTimeout;

    private ServerState _state = ServerState.Starting;
    public ServerState State => _state;

    /// <param name="options">The server's settings: the shutdown timeout is read off them.</param>
    /// <param name="clock">The clock the shutdown timeout is measured by; the system's when none is given.</param>
    public ServerStateProvider(IOptions<SdkServerOptions> options, TimeProvider? clock = null)
    {
        _options = options.Value;
        // if a Shutdown request is not followed by an Exit within the timeout, exit anyway.
        _shutdownTimeout = (clock ?? TimeProvider.System).CreateTimer(_ =>
        {
            if (_state is ShuttingDownServerState)
            {
                OnExit();
            }
        }, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public CancellationTokenSource ShutdownRequestTokenSource => _requestTokenSource;
    public CancellationTokenSource ProcessTokenSource => _processTokenSource;

    public void OnInitialize() => _state = GetValidStateOrThrow(State, typeof(StartingServerState), ServerState.Initializing);
    public void OnInitialized(InitializeTrace trace) => _state = GetValidStateOrThrow(State, typeof(InitializingServerState), trace switch
    {
        InitializeTrace.Verbose => ServerState.RunningVerbose,
        InitializeTrace.Messages => ServerState.Running,
        _ => ServerState.RunningTraceless,
    });

    public void OnShutdown()
    {
        _state = GetValidStateOrThrow(State, typeof(RunningServerState), ServerState.ShuttingDown);
        _requestTokenSource.Cancel();
        _shutdownTimeout.Change(_options.ShutdownTimeout, Timeout.InfiniteTimeSpan);
    }

    public void OnExit()
    {
        _state = ServerState.Exiting(State.Value);
        _processTokenSource.Cancel();
    }

    public void OnFatalError()
    {
        if (_state is not ShuttingDownServerState and not ExitingServerState)
        {
            _state = ServerState.ShuttingDown;
            _requestTokenSource.Cancel();
        }
        OnExit();
    }

    private static ServerState GetValidStateOrThrow(ServerState currentState, Type condition, ServerState validState) 
        => currentState.GetType().IsAssignableTo(condition) ? validState : throw new InvalidServerStateException(currentState.Value);

    public void OnTraceOff() => _state = GetValidStateOrThrow(State, typeof(RunningServerState), ServerState.RunningTraceless);
    public void OnTraceMessages() => _state = GetValidStateOrThrow(State, typeof(RunningServerState), ServerState.Running);
    public void OnTraceVerbose() => _state = GetValidStateOrThrow(State, typeof(RunningServerState), ServerState.RunningVerbose);

    public void Dispose()
    {
        _requestTokenSource.Dispose();
        _processTokenSource.Dispose();
        _shutdownTimeout.Dispose();
    }
}
