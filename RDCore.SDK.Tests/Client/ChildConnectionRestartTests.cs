using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Newtonsoft.Json.Linq;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.LanguageServer.Client;
using OmniSharp.Extensions.LanguageServer.Server;
using RDCore.SDK;
using RDCore.SDK.Client;
using RDCore.SDK.Client.Connection;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;
using RDCore.SDK.Server.Serialization;
using System.IO.Pipelines;
using System.IO.Pipes;
using PipeOptions = System.IO.Pipes.PipeOptions;
using OmniSharpLanguageServer = OmniSharp.Extensions.LanguageServer.Server.LanguageServer;

namespace RDCore.Tests.Client;

/// <summary>
/// A child process that exits while a request to it is in flight: the request fails, the connection restarts, and the next request is answered by the next
/// process. A request is not sent again, and none waits for an answer that cannot come.
/// </summary>
// the tests that start an in-process client and server per child are Slow (about a second each, left out of pull-request CI); the others are not.
[TestClass]
public sealed class ChildConnectionRestartTests
{
    private const string Held = "test/held";

    // the first restart's delay, in milliseconds: what the held clock tells a restart's timer by.
    private const int RestartBackoffBaseMs = 1;

    // not a timing: a request that is never answered fails the test here instead of hanging the run.
    private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(30);

    [Method(Held)]
    public sealed record class HeldParams : IRequest<HeldResult>;

    public sealed record class HeldResult
    {
        public int Incarnation { get; init; }
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task ARequestInFlight_WhenTheChildExits_Fails_AndTheRestartedChildAnswersTheNext()
    {
        var log = new MonitorLog();
        using var child = new InProcessChild();
        using var connection = await child.ConnectAsync(log: log);
        using var hang = new CancellationTokenSource(HangGuard);

        var inFlight = connection.SendRequestAsync<HeldParams, HeldResult>(new HeldParams(), CancellationToken.None);
        await child.FirstRequestReceived;
        child.Crash();

        var lost = await Assert.ThrowsExactlyAsync<ServerProtocolSdkException>(() => inFlight.WaitAsync(hang.Token));
        StringAssert.Contains(lost.Message, Held);

        await RestartedAsync(connection, log);
        var next = await connection.SendRequestAsync<HeldParams, HeldResult>(new HeldParams(), CancellationToken.None);
        Assert.AreEqual(2, next.Incarnation);
        Assert.AreEqual(1, child.RequestsReceivedBy(1), "the request in flight is not sent again to the next process");
    }

    // a request sent as the child exits, once it was told to: a pull of diagnostics that a client sends as it shuts the platform down, which the server does
    // not read. The request fails as one the shutdown abandoned, and nothing is logged as a fault of the child.
    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DataRow(false, DisplayName = "a request of the connection, sent as the child exits")]
    [DataRow(true, DisplayName = "a request on the channel, sent as the child exits")]
    public async Task ARequestSentAsTheChildExits_WhenTheConnectionShutsItDown_IsAbandoned_AndNoFault(bool onTheChannel)
    {
        var log = new MonitorLog();
        using var child = new InProcessChild { ExitsWhenTold = true };
        using var connection = await child.ConnectAsync(log: log);
        using var hang = new CancellationTokenSource(HangGuard);
        Task? inFlight = null;
        child.Exiting = () => inFlight = onTheChannel
            ? connection.Channel.SendRequestAsync(Held, null, CancellationToken.None)
            : connection.SendRequestAsync<HeldParams, HeldResult>(new HeldParams(), CancellationToken.None);

        await connection.ShutdownAsync().WaitAsync(hang.Token);

        Assert.IsNotNull(inFlight, "the child exits as it is told to");
        var lost = await Assert.ThrowsExactlyAsync<ServerProtocolSdkException>(() => inFlight.WaitAsync(hang.Token));
        StringAssert.Contains(lost.Message, Held);
        StringAssert.Contains(lost.Message, "shut the child process down");
        CollectionAssert.AreEqual(Array.Empty<string>(), log.Warnings, string.Join(Environment.NewLine, log.Warnings));
        Assert.AreEqual(0, child.ShutdownsOf(1), "the child exits as it is told to, and is not killed");
        Assert.AreEqual(ConnectionStateValue.Exited, connection.State.Value);
    }

    // the control: a child that exits on its own with a request in flight is at fault, and the request's failure says so.
    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DataRow(false, DisplayName = "a request of the connection, the child crashing")]
    [DataRow(true, DisplayName = "a request on the channel, the child crashing")]
    public async Task ARequestInFlight_WhenTheChildExitsOnItsOwn_IsAFault(bool onTheChannel)
    {
        var log = new MonitorLog();
        using var child = new InProcessChild();
        using var connection = await child.ConnectAsync(log: log);
        using var hang = new CancellationTokenSource(HangGuard);

        Task inFlight = onTheChannel
            ? connection.Channel.SendRequestAsync(Held, null, CancellationToken.None)
            : connection.SendRequestAsync<HeldParams, HeldResult>(new HeldParams(), CancellationToken.None);
        await child.FirstRequestReceived.WaitAsync(hang.Token);
        child.Crash();

        var lost = await Assert.ThrowsExactlyAsync<ServerProtocolSdkException>(() => inFlight.WaitAsync(hang.Token));
        StringAssert.Contains(lost.Message, "exited before it answered");
        Assert.IsTrue(log.Warnings.Any(warning => warning.Contains($"← {Held} faulted", StringComparison.Ordinal)),
            string.Join(Environment.NewLine, log.Warnings));
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task ARequestInFlightOnTheChannel_WhenTheChildExits_Fails_AndTheRestartedChildAnswersTheNext()
    {
        var log = new MonitorLog();
        using var child = new InProcessChild();
        using var connection = await child.ConnectAsync(log: log);
        using var hang = new CancellationTokenSource(HangGuard);

        var inFlight = connection.Channel.SendRequestAsync(Held, null, CancellationToken.None);
        await child.FirstRequestReceived;
        child.Crash();

        var lost = await Assert.ThrowsExactlyAsync<ServerProtocolSdkException>(() => inFlight.WaitAsync(hang.Token));
        StringAssert.Contains(lost.Message, Held);

        await RestartedAsync(connection, log);
        var next = await connection.Channel.SendRequestAsync(Held, null, CancellationToken.None);
        Assert.AreEqual(2, next!.Value.GetProperty("incarnation").GetInt32());
        Assert.AreEqual(1, child.RequestsReceivedBy(1), "the request in flight is not sent again to the next process");
    }

    // the connection is looked at whenever it calls out, on its own thread, between the exit and the next process being ready: when it reads the exit code,
    // starts the next process, and changes state. Each look is where the connection is at that moment, whatever the other threads do.
    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task AfterTheChildExits_TheConnectionIsNotReady_UntilTheNextProcessIs()
    {
        using var child = new InProcessChild();
        using var connection = await child.ConnectAsync();
        using var hang = new CancellationTokenSource(HangGuard);
        var readyAt = new List<string>();
        var looks = 0;
        var restarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Look(string where)
        {
            looks++;
            if (connection.WaitForReadyAsync(CancellationToken.None).IsCompletedSuccessfully)
            {
                readyAt.Add(where);
            }
        }

        child.Looking = Look;
        connection.StateChanged += state =>
        {
            if (state.Value is ConnectionStateValue.Ready)
            {
                restarted.TrySetResult();
            }
            else
            {
                Look($"state {state.Value}");
            }
        };
        child.Crash();

        await restarted.Task.WaitAsync(hang.Token);
        CollectionAssert.AreEqual(Array.Empty<string>(), readyAt, $"ready while the child that exited was the one a request would go to: at {string.Join(", ", readyAt)}");
        Assert.IsGreaterThanOrEqualTo(6, looks, "the exit code read, the start of the next process, and Faulted, Spawning, Connecting, Initializing");
        Assert.IsTrue(connection.WaitForReadyAsync(CancellationToken.None).IsCompletedSuccessfully);
    }

    // disposed while it waits for the next process, after the monitor has seen the exit: the monitor is held where it reads the exit code, which it does
    // once it has settled the loss, so the wait is taken on the gate of the restart, and the dispose comes after it.
    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task AConnectionDisposed_WhileAWaitWaitsForTheNextProcess_FaultsTheWait()
    {
        using var child = new InProcessChild();
        using var connection = await child.ConnectAsync();
        using var hang = new CancellationTokenSource(HangGuard);
        var settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var proceed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        child.Looking = where =>
        {
            if (where == "exit code" && settled.TrySetResult())
            {
                proceed.Task.Wait();
            }
        };

        try
        {
            child.Crash();
            await settled.Task.WaitAsync(hang.Token);
            var waiting = connection.WaitForReadyAsync(CancellationToken.None);
            Assert.IsFalse(waiting.IsCompleted, "the process that exited is not ready, and the next one is not started");

            connection.Dispose();

            await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => waiting.WaitAsync(hang.Token));
            await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => connection.WaitForReadyAsync(CancellationToken.None).WaitAsync(hang.Token));
        }
        finally
        {
            proceed.TrySetResult();
        }
    }

    // disposed while it is ready, before the monitor sees the exit the dispose makes: the request in flight fails once the monitor has settled the loss,
    // and a wait after it is not given the gate of a restart that never comes.
    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task AConnectionDisposed_WhileItIsReady_FaultsAWaitAfterTheExitIsSeen()
    {
        using var child = new InProcessChild();
        using var connection = await child.ConnectAsync();
        using var hang = new CancellationTokenSource(HangGuard);
        var inFlight = connection.SendRequestAsync<HeldParams, HeldResult>(new HeldParams(), CancellationToken.None);
        await child.FirstRequestReceived;

        connection.Dispose();

        await Assert.ThrowsExactlyAsync<ServerProtocolSdkException>(() => inFlight.WaitAsync(hang.Token));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => connection.WaitForReadyAsync(CancellationToken.None).WaitAsync(hang.Token));
    }

    // the next process exits while it is initialized: the platform handshake is held, a request is sent to it meanwhile, and it crashes. Nothing it was
    // asked is answered, so the attempt fails, the request fails with it, and with no restart left the wait is told the connection has exited.
    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task TheNextProcess_ExitingBeforeItIsInitialized_FailsTheRestart_AndWhatWasSentToIt()
    {
        using var child = new InProcessChild { HoldInitializeOf = 2 };
        using var connection = await child.ConnectAsync();
        using var hang = new CancellationTokenSource(HangGuard);

        child.Crash();
        await child.InitializeHeld.WaitAsync(hang.Token);
        var sentMeanwhile = connection.SendRequestAsync<HeldParams, HeldResult>(new HeldParams(), CancellationToken.None);
        child.Crash();

        var lost = await Assert.ThrowsExactlyAsync<ServerProtocolSdkException>(() => sentMeanwhile.WaitAsync(hang.Token));
        StringAssert.Contains(lost.Message, Held);
        await Assert.ThrowsExactlyAsync<ServerProtocolSdkException>(() => connection.WaitForReadyAsync(CancellationToken.None).WaitAsync(hang.Token));
        Assert.AreEqual(ConnectionStateValue.Exited, connection.State.Value);
    }

    // the next process exits while its client is initialized: the LSP initialize is held, and it crashes. Its initialization is never answered, so the
    // attempt fails as the process has gone, and with no restart left the wait is told the connection has exited.
    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task TheNextProcess_ExitingBeforeItsClientIsInitialized_FailsTheRestart()
    {
        using var child = new InProcessChild { HoldLspInitializeOf = 2 };
        using var connection = await child.ConnectAsync();
        using var hang = new CancellationTokenSource(HangGuard);

        child.Crash();
        await child.LspInitializeHeld.WaitAsync(hang.Token);
        child.Crash();

        await Assert.ThrowsExactlyAsync<ServerProtocolSdkException>(() => connection.WaitForReadyAsync(CancellationToken.None).WaitAsync(hang.Token));
        Assert.AreEqual(ConnectionStateValue.Exited, connection.State.Value);
    }

    // shut down while it waits to restart: the delay before the restart is held, the connection is shut down, and the delay is let go after. No process is
    // started, nothing fails, the owner is not told the child went down (it asked for the end), and the connection has exited.
    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task AConnectionShutDown_WhileItWaitsToRestart_DoesNotRestart()
    {
        var clock = new HeldClock();
        var log = new MonitorLog();
        using var child = new InProcessChild();
        using var connection = await child.ConnectAsync(clock, log);
        using var hang = new CancellationTokenSource(HangGuard);

        child.Crash();
        var delay = await clock.TimerMade.WaitAsync(hang.Token);
        await connection.ShutdownAsync().WaitAsync(hang.Token);
        delay.Fire();

        Assert.AreEqual(MonitorLog.NotRestarted, await log.MonitorEnded.WaitAsync(hang.Token));
        CollectionAssert.AreEqual(Array.Empty<string>(), log.Failures, string.Join(Environment.NewLine, log.Failures));
        Assert.AreEqual(1, child.ProcessId, "no process is started after the shutdown");
        Assert.AreEqual(0, child.PeerExitsTold);
        Assert.AreEqual(ConnectionStateValue.Exited, connection.State.Value);
    }

    // shut down while the next process starts: its start is held, the connection is shut down, and the start is let go after. The process that started
    // is shut down, nothing fails, the owner is not told the child went down, and the connection has exited.
    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task AConnectionShutDown_WhileTheNextProcessStarts_ShutsItDown()
    {
        var log = new MonitorLog();
        using var child = new InProcessChild { HoldStartOf = 2 };
        using var connection = await child.ConnectAsync(log: log);
        using var hang = new CancellationTokenSource(HangGuard);

        child.Crash();
        await child.StartHeld.WaitAsync(hang.Token);
        await connection.ShutdownAsync().WaitAsync(hang.Token);
        child.ReleaseStart();

        Assert.AreEqual(MonitorLog.NotRestarted, await log.MonitorEnded.WaitAsync(hang.Token));
        CollectionAssert.AreEqual(Array.Empty<string>(), log.Failures, string.Join(Environment.NewLine, log.Failures));
        Assert.AreEqual(2, child.ProcessId);
        Assert.AreEqual(1, child.ShutdownsOf(2), "the process that started after the shutdown is shut down");
        Assert.IsTrue(child.HasExited);
        Assert.AreEqual(0, child.PeerExitsTold);
        Assert.AreEqual(ConnectionStateValue.Exited, connection.State.Value);
    }

    // once the connection is ready with the next process; a restart that failed fails the test with what the connection logged of it, which says why.
    private static async Task RestartedAsync(ChildConnection connection, MonitorLog log)
    {
        try
        {
            await connection.WaitForReadyAsync(CancellationToken.None);
        }
        catch (ServerProtocolSdkException exception)
        {
            Assert.Fail($"{exception.Message} The connection logged: {string.Join(" | ", log.Warnings)}");
        }
    }

    // a clock whose timers fire only when the test fires them.
    private sealed class HeldClock : TimeProvider
    {
        private readonly TaskCompletionSource<HeldTimer> _timerMade = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // the first timer made for the first restart's delay, which the request sets (RestartBackoffBaseMs); not the one that keeps a child's silence after
        // initialize.
        public Task<HeldTimer> TimerMade => _timerMade.Task;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new HeldTimer(callback, state);
            if (dueTime == TimeSpan.FromMilliseconds(RestartBackoffBaseMs))
            {
                _timerMade.TrySetResult(timer);
            }
            return timer;
        }
    }

    private sealed class HeldTimer(TimerCallback callback, object? state) : ITimer
    {
        public void Fire() => callback(state);

        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    // what the connection logs: how its peer monitor ended, and what failed. The monitor ends by giving up the restart, by restoring the connection, or by
    // failing.
    private sealed class MonitorLog : ILogger<ChildConnection>
    {
        public const string NotRestarted = "The connection is shutting down: the child is not restarted.";
        private const string Restored = "Child connection restored";
        private const string MonitorFailed = "Peer monitor failed unexpectedly";
        private const string RestartFailed = "Restart attempt";

        private readonly TaskCompletionSource<string> _monitorEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<string> _failures = [];
        private readonly List<string> _warnings = [];

        public Task<string> MonitorEnded => _monitorEnded.Task;

        public string[] Warnings
        {
            get
            {
                lock (_warnings)
                {
                    return [.. _warnings];
                }
            }
        }

        public string[] Failures
        {
            get
            {
                lock (_failures)
                {
                    return [.. _failures];
                }
            }
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            if (logLevel == LogLevel.Warning)
            {
                lock (_warnings)
                {
                    _warnings.Add($"{message} {exception?.Message}");
                }
            }

            if (logLevel >= LogLevel.Error || message.StartsWith(RestartFailed, StringComparison.Ordinal))
            {
                lock (_failures)
                {
                    _failures.Add($"{logLevel}: {message} {exception}");
                }
            }

            if (message == NotRestarted || message.StartsWith(Restored, StringComparison.Ordinal) || message.StartsWith(MonitorFailed, StringComparison.Ordinal))
            {
                _monitorEnded.TrySetResult(message);
            }
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    }

    // ---- the first connect, while it waits for what the child's initialize depends on (ChildConnectionRequest.BeforeInitialize) ----

    // what the connection waits for: it says it waits, then waits for what the request depends on.
    private static Func<CancellationToken, Task> WaitingFor(Task settled, TaskCompletionSource waiting)
        => async token =>
        {
            waiting.TrySetResult();
            await settled.WaitAsync(token);
        };

    // the request is made from what was waited for, so the client that makes it is made once the wait ends: none is made, nor configured, while it waits.
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task AChildThatExits_WhileTheClientWaitsToInitializeIt_FailsTheConnection_WithoutTheWaitEnding()
    {
        using var child = new InProcessChild();
        using var hang = new CancellationTokenSource(HangGuard);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var configured = 0;
        var (connection, connected) = child.StartConnecting(
            WaitingFor(new TaskCompletionSource().Task, waiting), CancellationToken.None, _ => Interlocked.Increment(ref configured));
        using var _ = connection;
        await waiting.Task.WaitAsync(hang.Token);

        child.Crash();

        var lost = await Assert.ThrowsExactlyAsync<ServerProtocolSdkException>(() => connected.WaitAsync(hang.Token));
        StringAssert.Contains(lost.Message, "exited before it was initialized");
        Assert.AreEqual(ConnectionStateValue.Exited, connection.State.Value);
        Assert.AreEqual(0, Volatile.Read(ref configured), "no client is made while the connection waits");
    }

    // the owner stops while the client waits: the language server stopped during its own initialize. The child it started is shut down, and the connection
    // ends with the attempt's exception, not one of its own.
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DataRow(false, DisplayName = "the owner cancels the connect")]
    [DataRow(true, DisplayName = "the connection is shut down")]
    public async Task AConnectGivenUp_WhileTheClientWaitsToInitializeTheChild_ShutsTheChildDown_AndEnds(bool shutDown)
    {
        using var child = new InProcessChild();
        using var hang = new CancellationTokenSource(HangGuard);
        using var owner = new CancellationTokenSource();
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (connection, connected) = child.StartConnecting(WaitingFor(new TaskCompletionSource().Task, waiting), owner.Token);
        using var _ = connection;
        await waiting.Task.WaitAsync(hang.Token);

        if (shutDown)
        {
            await connection.ShutdownAsync().WaitAsync(hang.Token);
        }
        else
        {
            await owner.CancelAsync();
        }

        var given = await Assert.ThrowsAsync<Exception>(() => connected.WaitAsync(hang.Token));
        Assert.IsFalse(hang.IsCancellationRequested, "the connect ends, and not the wait for it");
        Assert.IsNotInstanceOfType<InvalidConnectionStateException>(given, given.ToString());
        Assert.AreEqual(ConnectionStateValue.Exited, connection.State.Value);
        Assert.IsTrue(child.HasExited);
        Assert.AreEqual(1, child.ShutdownsOf(1), "the child the connect started is shut down, once");
    }

    // what the request depends on failed: the language server's own initialize threw. The child is never initialized with what it was started with; it is
    // shut down, and the connection ends.
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task WhatTheClientWaitsFor_WhenItFails_FailsTheConnection_AndTheChildIsNeverReady()
    {
        using var child = new InProcessChild();
        using var hang = new CancellationTokenSource(HangGuard);
        var settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (connection, connected) = child.StartConnecting(WaitingFor(settled.Task, waiting), CancellationToken.None);
        using var _ = connection;
        var states = new List<ConnectionStateValue>();
        connection.StateChanged += state =>
        {
            lock (states)
            {
                states.Add(state.Value);
            }
        };
        await waiting.Task.WaitAsync(hang.Token);

        settled.TrySetException(new InvalidOperationException("the language server's initialize failed"));

        await Assert.ThrowsAsync<Exception>(() => connected.WaitAsync(hang.Token));
        Assert.IsFalse(hang.IsCancellationRequested, "the connect ends, and not the wait for it");
        lock (states)
        {
            CollectionAssert.DoesNotContain(states, ConnectionStateValue.Ready);
        }
        Assert.AreEqual(ConnectionStateValue.Exited, connection.State.Value);
        Assert.AreEqual(1, child.ShutdownsOf(1), "the child the connect started is shut down");
    }

    // what ChildConnection starts: each start is a process of its own, an OmniSharp server on the pipe, which answers the platform handshake and holds the
    // first request it is sent until it exits; the processes after it answer at once, with their number. The process HoldInitializeOf names holds the
    // platform handshake, and every request, instead; the process HoldLspInitializeOf names holds the LSP initialize; the process HoldStartOf names is held as it starts, until ReleaseStart. Shutdown kills the process
    // that is up.
    private sealed class InProcessChild : IRDCoreServerProcess
    {
        private readonly object _gate = new();
        private readonly TaskCompletionSource _firstRequestReceived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _initializeHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _lspInitializeHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _startHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _startReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Dictionary<int, int> _requests = [];
        private readonly Dictionary<int, int> _shutdowns = [];
        private int _peerExitsTold;
        private TaskCompletionSource _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private NamedPipeServerStream? _pipe;
        private OmniSharpLanguageServer? _server;
        private int _incarnation;
        // the last process that is down: its server, made after it went down, is disposed as it is made.
        private int _downTo;

        private int _exitCode;
        private bool _crashed;

        public Task FirstRequestReceived => _firstRequestReceived.Task;

        public int HoldInitializeOf { get; init; }

        public Task InitializeHeld => _initializeHeld.Task;

        public int HoldStartOf { get; init; }

        public int HoldLspInitializeOf { get; init; }

        // the process exits once the server is told to exit (LSP exit), as a language server does; otherwise it is up until it crashes or is killed.
        public bool ExitsWhenTold { get; init; }

        // called once the process is told to exit, before it goes down: what is sent to it then is not read.
        public Action? Exiting { get; set; }

        public Task LspInitializeHeld => _lspInitializeHeld.Task;

        public Task StartHeld => _startHeld.Task;

        public void ReleaseStart() => _startReleased.TrySetResult();

        // how often the connection told its owner the child went down for good.
        public int PeerExitsTold => Volatile.Read(ref _peerExitsTold);

        // called, once the first process has crashed, where the connection asks something of the process: on the connection's own thread.
        public Action<string>? Looking { get; set; }

        public int ProcessId => _incarnation;

        public bool HasExited { get; private set; } = true;

        public int ExitCode
        {
            get
            {
                if (_crashed)
                {
                    Looking?.Invoke("exit code");
                }

                return _exitCode;
            }
            private set => _exitCode = value;
        }

        public int RequestsReceivedBy(int incarnation)
        {
            lock (_gate)
            {
                return _requests.GetValueOrDefault(incarnation);
            }
        }

        public int ShutdownsOf(int incarnation)
        {
            lock (_gate)
            {
                return _shutdowns.GetValueOrDefault(incarnation);
            }
        }

        public async Task<ChildConnection> ConnectAsync(TimeProvider? clock = null, ILogger<ChildConnection>? log = null)
        {
            var connection = new ChildConnection(
                this, new RDCorePlatformDefaultTransportLayer(Options.Create(new SdkAppOptions())), log ?? NullLogger<ChildConnection>.Instance, clock);
            await connection.ConnectAsync(Request(_ => { }), CancellationToken.None);
            return connection;
        }

        // the connection, and its first connect under way: it waits for beforeInitialize before it initializes the child, and token is the owner's.
        public (ChildConnection Connection, Task Connected) StartConnecting(
            Func<CancellationToken, Task> beforeInitialize, CancellationToken token, Action<LanguageClientOptions>? configureClient = null)
        {
            var connection = new ChildConnection(
                this, new RDCorePlatformDefaultTransportLayer(Options.Create(new SdkAppOptions())), NullLogger<ChildConnection>.Instance, null);
            return (connection, connection.ConnectAsync(Request(configureClient ?? (_ => { })) with { BeforeInitialize = beforeInitialize }, token));
        }

        private ChildConnectionRequest Request(Action<LanguageClientOptions> configureClient) => new()
        {
            ServerExecutablePath = "child.exe",
            // macOS: a pipe is a socket under $TMPDIR, and a socket path is at most 104 characters.
            PipeName = "rdc-restart-" + Guid.NewGuid().ToString("N")[..12],
            ExpectedComponent = CoreServerComponent.ParsingServer,
            ConfigureClient = configureClient,
            OnPeerExited = () => Interlocked.Increment(ref _peerExitsTold),
            MaxRestartAttempts = 1,
            RestartBackoffBaseMs = RestartBackoffBaseMs,
        };

        public async Task StartAsync(string relativePath, string pipeName, CancellationTokenSource tokenSource, string? mode = null)
        {
            if (_crashed)
            {
                Looking?.Invoke("start");
            }

            if (_incarnation + 1 == HoldStartOf)
            {
                _startHeld.TrySetResult();
                await _startReleased.Task;
            }

            int incarnation;
            NamedPipeServerStream pipe;
            lock (_gate)
            {
                incarnation = ++_incarnation;
                _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
                HasExited = false;
                ExitCode = 0;
                _pipe = pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            }

            _ = ServeAsync(pipe, incarnation);
        }

        private async Task ServeAsync(NamedPipeServerStream pipe, int incarnation)
        {
            await pipe.WaitForConnectionAsync();
            var made = await OmniSharpLanguageServer.From(server => server
                .WithInput(PipeReader.Create(pipe))
                .WithOutput(new ConnectionOutput(PipeWriter.Create(pipe)))
                .WithSerializer(new PullDiagnosticsLspSerializer())
                .OnInitialize((_, _, _) =>
                {
                    if (incarnation == HoldLspInitializeOf)
                    {
                        _lspInitializeHeld.TrySetResult();
                        return new TaskCompletionSource().Task;
                    }

                    return Task.CompletedTask;
                })
                .OnJsonRequest(RDCorePlatformProtocol.PlatformInitialize, (JToken _, CancellationToken _) =>
                {
                    if (incarnation == HoldInitializeOf)
                    {
                        _initializeHeld.TrySetResult();
                        return new TaskCompletionSource<JToken>().Task;
                    }

                    return Task.FromResult<JToken>(JObject.FromObject(new { component = (int)CoreServerComponent.ParsingServer, provided = Array.Empty<string>() }));
                })
                .OnRequest<HeldParams, HeldResult>(Held, (_, _) =>
                {
                    lock (_gate)
                    {
                        _requests[incarnation] = _requests.GetValueOrDefault(incarnation) + 1;
                    }

                    if (incarnation == 1)
                    {
                        _firstRequestReceived.TrySetResult();
                        return new TaskCompletionSource<HeldResult>().Task;
                    }

                    if (incarnation == HoldInitializeOf)
                    {
                        return new TaskCompletionSource<HeldResult>().Task;
                    }

                    return Task.FromResult(new HeldResult { Incarnation = incarnation });
                }));

            bool down;
            lock (_gate)
            {
                down = incarnation <= _downTo;
                if (!down)
                {
                    _server = made;
                }
            }

            if (down)
            {
                LetGo(made);
            }
            else if (ExitsWhenTold)
            {
                // the server's exit notification: the process ends as a language server's does when it is told to, with code 0.
                _ = made.WaitForExit.ContinueWith(_ => ExitAsTold(incarnation), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            }
        }

        private void ExitAsTold(int incarnation)
        {
            lock (_gate)
            {
                if (incarnation != _incarnation || incarnation <= _downTo)
                {
                    return;
                }
            }

            Exiting?.Invoke();
            GoDown();
            ExitCode = 0;
            HasExited = true;
            _exit.TrySetResult();
        }

        // the process dies as a process does: its end of the pipe closes, and it exits with a code that is not 0.
        public void Crash()
        {
            GoDown();
            ExitCode = 1;
            HasExited = true;
            _crashed = true;
            _exit.TrySetResult();
        }

        public Task WaitForExitAsync() => _exit.Task;

        public void Shutdown()
        {
            lock (_gate)
            {
                _shutdowns[_incarnation] = _shutdowns.GetValueOrDefault(_incarnation) + 1;
            }

            GoDown();
            ExitCode = -1;
            HasExited = true;
            _exit.TrySetResult();
        }

        public void Dispose()
        {
            GoDown();
            HasExited = true;
            _exit.TrySetResult();
        }

        // the pipe of the process that is up, and its server if it is made yet: a server made later is let go by ServeAsync. The pipe is closed first, as a
        // process's end of it is when it dies, whatever becomes of its server.
        private void GoDown()
        {
            OmniSharpLanguageServer? server;
            NamedPipeServerStream? pipe;
            lock (_gate)
            {
                _downTo = _incarnation;
                (server, _server) = (_server, null);
                (pipe, _pipe) = (_pipe, null);
            }

            pipe?.Dispose();
            if (server is not null)
            {
                LetGo(server);
            }
        }

        // a server's dispose cancels its output loop, which can run on the disposing thread and dispose what the dispose goes on to cancel: OmniSharp then
        // throws, on some orderings of its own threads. The process is dead either way; nothing of it is asserted.
        private static void LetGo(OmniSharpLanguageServer server)
        {
            try
            {
                server.Dispose();
            }
            catch (AggregateException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }
}
