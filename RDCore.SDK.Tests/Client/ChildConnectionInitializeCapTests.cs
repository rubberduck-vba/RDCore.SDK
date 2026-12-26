using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Newtonsoft.Json.Linq;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.LanguageServer.Client;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using OmniSharp.Extensions.LanguageServer.Protocol.Server;
using OmniSharp.Extensions.LanguageServer.Protocol.Window;
using OmniSharp.Extensions.LanguageServer.Server;
using RDCore.SDK;
using RDCore.SDK.Client;
using RDCore.SDK.Client.Connection;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;
using RDCore.SDK.Server.Services;
using RDCore.Tests.Server;
using System.IO.Pipelines;
using System.IO.Pipes;
using PipeOptions = System.IO.Pipes.PipeOptions;
using OmniSharpLanguageServer = OmniSharp.Extensions.LanguageServer.Server.LanguageServer;

namespace RDCore.Tests.Client;

/// <summary>
/// A child that keeps silent once it is sent <c>initialize</c> is given up on once its silence reaches the cap, and shut down; the time the client spends
/// answering what the child asks meanwhile is not silence (<see cref="ChildConnectionRequest.InitializeTimeoutSeconds"/>).
/// </summary>
[TestClass]
public sealed class ChildConnectionInitializeCapTests
{
    private static readonly TimeSpan Cap = TimeSpan.FromSeconds(1);

    // the first restart's delay, in milliseconds; each next attempt's is twice the last.
    private const int RestartBackoffBaseMs = 1;

    // the delays of the restarts a test allows (at most two): what the held clock fires at once.
    private static readonly TimeSpan[] RestartDelays = [TimeSpan.FromMilliseconds(RestartBackoffBaseMs), TimeSpan.FromMilliseconds(RestartBackoffBaseMs << 1)];

    // not a timing: a wait that never ends fails the test here instead of hanging the run.
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);

    [TestMethod]
    // an in-process OmniSharp server and client per child it starts: about a second, not a wait.
    [TestCategory("Slow")]
    public async Task AChildThatNeverAnswersInitialize_IsFaulted_OnceItHasKeptSilentForTheCap_AndIsShutDownOnce()
    {
        var clock = new HeldClock();
        var child = new SpeakingChild { InitializeAs = (_, _, _) => new TaskCompletionSource().Task };
        using var connection = child.Connection(clock);
        var states = Record(connection);
        var connecting = connection.ConnectAsync(child.Request(), CancellationToken.None);

        var silence = await clock.TimerMadeForAsync(Cap, 1).WaitAsync(Bound);
        clock.Advance(Cap);
        silence.Fire();

        await Assert.ThrowsExactlyAsync<TimeoutException>(() => connecting.WaitAsync(Bound));
        lock (states)
        {
            CollectionAssert.Contains(states, ConnectionStateValue.Faulted);
        }
        Assert.AreEqual(ConnectionStateValue.Exited, connection.State.Value);
        Assert.AreEqual(1, child.ShutdownsOf(1));
    }

    // the client of a connection lets go of what it handled, as a server does. The timeout is a cap on a hang.
    [TestMethod]
    [Timeout(300_000)]
    // an in-process OmniSharp server and client per child it starts: about a second, not a wait.
    [TestCategory("Slow")]
    public async Task TheClientOfAConnection_OnARealPipe_LetsGoOfWhatIsHandled()
    {
        var started = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        var child = new SpeakingChild { InitializeAs = (_, _, _) => Task.CompletedTask };
        using var connection = child.Connection(new HeldClock());

        await connection.ConnectAsync(child.Request(options => options.OnStarted((client, _) =>
        {
            started.TrySetResult(client);
            return Task.CompletedTask;
        })), CancellationToken.None);

        Assert.IsInstanceOfType<RDCoreRequestInvoker>((await started.Task).GetInvoker());
    }

    [TestMethod]
    // an in-process OmniSharp server and client per child it starts: about a second, not a wait.
    [TestCategory("Slow")]
    public async Task AChildThatAsksDuringInitialize_AndIsAnsweredAfterTheCapHasGoneBy_IsNotFaulted()
    {
        var clock = new HeldClock();
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var userAnswers = new TaskCompletionSource<MessageActionItem>(TaskCreationOptions.RunContinuationsAsynchronously);
        var child = new SpeakingChild
        {
            // it asks once its silence is timed: a silence that starts while the client answers makes its timer for no time at all.
            InitializeAs = async (server, _, token) =>
            {
                await clock.TimerMadeForAsync(Cap, 1);
                await server.Window.ShowMessageRequest(new ShowMessageRequestParams { Type = MessageType.Info, Message = "?" }, token);
            },
        };
        using var connection = child.Connection(clock);
        var states = Record(connection);
        var connecting = connection.ConnectAsync(child.Request(client => client.OnShowMessageRequest((ShowMessageRequestParams _, CancellationToken _) =>
        {
            asked.TrySetResult();
            return userAnswers.Task;
        })), CancellationToken.None);

        await asked.Task.WaitAsync(Bound);
        var silence = await clock.TimerMadeForAsync(Cap, 1).WaitAsync(Bound);
        clock.Advance(Cap + Cap);
        silence.Fire();
        userAnswers.SetResult(new MessageActionItem { Title = "OK" });

        await connecting.WaitAsync(Bound);
        lock (states)
        {
            CollectionAssert.DoesNotContain(states, ConnectionStateValue.Faulted);
        }
        Assert.AreEqual(ConnectionStateValue.Ready, connection.State.Value);
    }

    [TestMethod]
    // an in-process OmniSharp server and client per child it starts: about a second, not a wait.
    [TestCategory("Slow")]
    public async Task ARestartedChildThatNeverAnswersInitialize_IsShutDown_AndTheNextAttemptStartsAChildOfItsOwn()
    {
        var clock = new HeldClock();
        var child = new SpeakingChild { InitializeAs = (_, incarnation, _) => incarnation == 2 ? new TaskCompletionSource().Task : Task.CompletedTask };
        using var connection = child.Connection(clock);
        await connection.ConnectAsync(child.Request() with { MaxRestartAttempts = 2 }, CancellationToken.None).WaitAsync(Bound);

        child.Crash();
        await child.InitializeReceivedBy(2).WaitAsync(Bound);
        var silence = await clock.TimerMadeForAsync(Cap, 2).WaitAsync(Bound);
        clock.Advance(Cap);
        silence.Fire();

        await child.InitializeReceivedBy(3).WaitAsync(Bound);
        await connection.WaitForReadyAsync(CancellationToken.None).WaitAsync(Bound);
        Assert.AreEqual(1, child.ShutdownsOf(2), "the child that kept silent is shut down");
        Assert.AreEqual(0, child.PeerExitsTold);
    }

    private static List<ConnectionStateValue> Record(ChildConnection connection)
    {
        var states = new List<ConnectionStateValue>();
        connection.StateChanged += state =>
        {
            lock (states)
            {
                states.Add(state.Value);
            }
        };
        return states;
    }

    // a clock that stands still until the test moves it. A timer for a restart's delay (RestartDelays) fires at once, on the pool; any other, the silence's
    // among them, fires when the test fires it.
    private sealed class HeldClock : TimeProvider
    {
        private readonly object _gate = new();
        private readonly List<(TimeSpan Due, HeldTimer Timer)> _made = [];
        private readonly List<(TimeSpan Due, int Nth, TaskCompletionSource<HeldTimer> Made)> _waiting = [];
        private long _now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _now);

        public void Advance(TimeSpan by) => Interlocked.Add(ref _now, by.Ticks);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new HeldTimer(callback, state);
            lock (_gate)
            {
                _made.Add((dueTime, timer));
                var nth = _made.Count(made => made.Due == dueTime);
                foreach (var waiter in _waiting.Where(waiter => waiter.Due == dueTime && waiter.Nth == nth).ToList())
                {
                    _waiting.Remove(waiter);
                    waiter.Made.TrySetResult(timer);
                }
            }
            timer.Change(dueTime, period);
            return timer;
        }

        // the nth timer made for due, whatever it is set to since: the silence's waits for nothing while the client answers the child.
        public Task<HeldTimer> TimerMadeForAsync(TimeSpan due, int nth)
        {
            lock (_gate)
            {
                if (_made.Where(made => made.Due == due).Skip(nth - 1).Select(made => made.Timer).FirstOrDefault() is { } timer)
                {
                    return Task.FromResult(timer);
                }
                var made = new TaskCompletionSource<HeldTimer>(TaskCreationOptions.RunContinuationsAsynchronously);
                _waiting.Add((due, nth, made));
                return made.Task;
            }
        }
    }

    private sealed class HeldTimer(TimerCallback callback, object? state) : ITimer
    {
        private bool _disposed;

        public void Fire()
        {
            if (!_disposed)
            {
                callback(state);
            }
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            if (RestartDelays.Contains(dueTime))
            {
                ThreadPool.QueueUserWorkItem(_ => Fire());
            }
            return true;
        }

        public void Dispose() => _disposed = true;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }

    // what ChildConnection starts: each start is a process of its own, an OmniSharp server on the pipe that answers initialize as InitializeAs says and
    // the platform handshake at once. A start while a process is up fails, as RDCoreServerProcess's does. Shutdown kills the process that is up.
    private sealed class SpeakingChild : IRDCoreServerProcess
    {
        private readonly object _gate = new();
        private readonly Dictionary<int, int> _shutdowns = [];
        private readonly Dictionary<int, TaskCompletionSource> _initializeReceived = [];
        private TaskCompletionSource _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private NamedPipeServerStream? _pipe;
        private OmniSharpLanguageServer? _server;
        private int _incarnation;
        private int _downTo;
        private int _peerExitsTold;

        // how a process answers initialize: the server, the process's number, and the request's token.
        public required Func<ILanguageServer, int, CancellationToken, Task> InitializeAs { get; init; }

        public int PeerExitsTold => Volatile.Read(ref _peerExitsTold);

        public int ProcessId => _incarnation;

        public bool HasExited { get; private set; } = true;

        public int ExitCode { get; private set; }

        public ChildConnection Connection(TimeProvider clock)
            => new(this, new RDCorePlatformDefaultTransportLayer(Options.Create(new SdkAppOptions())), NullLogger<ChildConnection>.Instance, clock);

        public ChildConnectionRequest Request(Action<LanguageClientOptions>? configureClient = null) => new()
        {
            ServerExecutablePath = "child.exe",
            // macOS: a pipe is a socket under $TMPDIR, and a socket path is at most 104 characters.
            PipeName = "rdc-cap-" + Guid.NewGuid().ToString("N")[..12],
            ExpectedComponent = CoreServerComponent.ParsingServer,
            ConfigureClient = configureClient ?? (_ => { }),
            OnPeerExited = () => Interlocked.Increment(ref _peerExitsTold),
            InitializeTimeoutSeconds = (int)Cap.TotalSeconds,
            MaxRestartAttempts = 0,
            RestartBackoffBaseMs = RestartBackoffBaseMs,
        };

        public Task InitializeReceivedBy(int incarnation) => Received(incarnation).Task;

        private TaskCompletionSource Received(int incarnation)
        {
            lock (_gate)
            {
                if (!_initializeReceived.TryGetValue(incarnation, out var received))
                {
                    _initializeReceived[incarnation] = received = new(TaskCreationOptions.RunContinuationsAsynchronously);
                }
                return received;
            }
        }

        public int ShutdownsOf(int incarnation)
        {
            lock (_gate)
            {
                return _shutdowns.GetValueOrDefault(incarnation);
            }
        }

        public Task StartAsync(string relativePath, string pipeName, CancellationTokenSource tokenSource, string? mode = null)
        {
            int incarnation;
            NamedPipeServerStream pipe;
            lock (_gate)
            {
                if (!HasExited)
                {
                    throw new InvalidOperationException($"process {_incarnation} is still up");
                }
                incarnation = ++_incarnation;
                _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
                HasExited = false;
                ExitCode = 0;
                _pipe = pipe = new NamedPipeServerStream(
                    pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            }

            _ = ServeAsync(pipe, incarnation);
            return Task.CompletedTask;
        }

        private async Task ServeAsync(NamedPipeServerStream pipe, int incarnation)
        {
            await pipe.WaitForConnectionAsync();
            // as RDCoreServerApp starts its server: the answer to what it asks as it handles initialize is read once it listens for answers.
            var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var serving = OmniSharpLanguageServer.From(server => server
                .WithInput(new ServerInput(PipeReader.Create(pipe), opened.Task))
                .WithOutput(new ConnectionOutput(PipeWriter.Create(pipe)))
                .OnInitialize((languageServer, _, token) =>
                {
                    Received(incarnation).TrySetResult();
                    return InitializeAs(languageServer, incarnation, token);
                })
                .OnJsonRequest(RDCorePlatformProtocol.PlatformInitialize, (JToken _, CancellationToken _) =>
                    Task.FromResult<JToken>(JObject.FromObject(new { component = (int)CoreServerComponent.ParsingServer, provided = Array.Empty<string>() }))));
            opened.SetResult();
            var made = await serving;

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
        }

        // the process dies as a process does: its end of the pipe closes, and it exits with a code that is not 0.
        public void Crash() => GoDown(1);

        public Task WaitForExitAsync() => _exit.Task;

        public void Shutdown()
        {
            lock (_gate)
            {
                _shutdowns[_incarnation] = _shutdowns.GetValueOrDefault(_incarnation) + 1;
            }
            GoDown(-1);
        }

        public void Dispose() => GoDown(-1);

        // the pipe of the process that is up, and its server if it is made yet: a server made later is let go by ServeAsync.
        private void GoDown(int exitCode)
        {
            OmniSharpLanguageServer? server;
            NamedPipeServerStream? pipe;
            TaskCompletionSource exit;
            lock (_gate)
            {
                _downTo = _incarnation;
                (server, _server) = (_server, null);
                (pipe, _pipe) = (_pipe, null);
                ExitCode = exitCode;
                HasExited = true;
                exit = _exit;
            }

            pipe?.Dispose();
            if (server is not null)
            {
                LetGo(server);
            }
            exit.TrySetResult();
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
