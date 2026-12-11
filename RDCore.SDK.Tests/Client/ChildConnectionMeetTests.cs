using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RDCore.SDK;
using RDCore.SDK.Client;
using RDCore.SDK.Client.Connection;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Configuration;
using System.IO.Pipes;
using System.Threading.Channels;
using PipeOptions = System.IO.Pipes.PipeOptions;

namespace RDCore.Tests.Client;

/// <summary>
/// How a connection meets its child's pipe while the child starts: it waits on its clock between two attempts, holding no thread, meets the pipe once the
/// child opens it, gives up once the connect timeout has gone by, and fails as soon as the child exits.
/// </summary>
[TestClass]
public sealed class ChildConnectionMeetTests
{
    // a bound on a wait that only a broken connection would reach: the waits that pass end well before it.
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task AChildThatIsNotListeningYet_IsWaitedForOnTheClock_AndMetOnceItListens()
    {
        var clock = new HeldClock();
        using var child = new LateChild();
        using var owner = new CancellationTokenSource();
        var met = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var connection = Connection(child, clock);
        var connecting = connection.ConnectAsync(Request() with
        {
            BeforeInitialize = token =>
            {
                met.TrySetResult();
                return Task.Delay(Timeout.Infinite, token);
            },
        }, owner.Token);

        var wait = await clock.NextTimer.WaitAsync(Bound);
        Assert.IsFalse(met.Task.IsCompleted, "the connection met a pipe the child had not opened");

        var accepted = child.ListenAsync();
        wait.Fire();
        await met.Task.WaitAsync(Bound);
        await accepted.WaitAsync(Bound);

        await owner.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => connecting.WaitAsync(Bound));
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task AChildThatNeverListens_IsGivenUp_OnceTheConnectTimeoutHasGoneByOnTheClock_AndIsShutDown()
    {
        var clock = new HeldClock();
        using var child = new LateChild();
        using var connection = Connection(child, clock);
        using var bound = new CancellationTokenSource(Bound);
        var connecting = connection.ConnectAsync(Request() with { ConnectTimeoutSeconds = 1 }, CancellationToken.None);

        var wait = await clock.NextTimer.WaitAsync(bound.Token);
        clock.Advance(TimeSpan.FromSeconds(1));
        wait.Fire();

        await Assert.ThrowsExactlyAsync<TimeoutException>(() => connecting.WaitAsync(bound.Token));
        Assert.AreEqual(1, child.Shutdowns);
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task AChildThatExits_BeforeItListens_FailsTheConnect_WithoutTheClockMoving()
    {
        var clock = new HeldClock();
        using var child = new LateChild();
        using var connection = Connection(child, clock);
        using var bound = new CancellationTokenSource(Bound);
        var meeting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.StateChanged += state =>
        {
            if (state.Value == ConnectionStateValue.Connecting)
            {
                meeting.TrySetResult();
            }
        };
        var connecting = connection.ConnectAsync(Request(), CancellationToken.None);

        // the child exits while the connection is trying to meet its pipe; no timer the connection waits on is fired.
        await meeting.Task.WaitAsync(bound.Token);
        child.Exit();

        var failure = await Assert.ThrowsExactlyAsync<ServerProtocolSdkException>(() => connecting.WaitAsync(bound.Token));
        StringAssert.Contains(failure.Message, "exited before the transport connection was established");
    }

    private static ChildConnection Connection(LateChild child, HeldClock clock) =>
        new(child, new RDCorePlatformDefaultTransportLayer(Options.Create(new SdkAppOptions())), NullLogger<ChildConnection>.Instance, clock);

    private static ChildConnectionRequest Request() => new()
    {
        ServerExecutablePath = "child.exe",
        // macOS: a pipe is a socket under $TMPDIR, and a socket path is at most 104 characters.
        PipeName = "rdc-meet-" + Guid.NewGuid().ToString("N")[..12],
        ExpectedComponent = CoreServerComponent.ParsingServer,
        ConfigureClient = _ => { },
        OnPeerExited = () => { },
        MaxRestartAttempts = 0,
    };

    // a child that is started without opening its pipe: the test opens it, or has the child exit first.
    private sealed class LateChild : IRDCoreServerProcess
    {
        private readonly TaskCompletionSource _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private string? _pipeName;
        private NamedPipeServerStream? _pipe;
        private int _shutdowns;

        public int Shutdowns => Volatile.Read(ref _shutdowns);

        public int ProcessId => 1;

        public bool HasExited { get; private set; } = true;

        public int ExitCode => 0;

        public Task StartAsync(string relativePath, string pipeName, CancellationTokenSource tokenSource, string? mode = null)
        {
            _pipeName = pipeName;
            HasExited = false;
            return Task.CompletedTask;
        }

        // the child opens its pipe: completes once the connection is on it.
        public Task ListenAsync()
        {
            _pipe = new NamedPipeServerStream(
                _pipeName!, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            return _pipe.WaitForConnectionAsync();
        }

        public void Exit()
        {
            HasExited = true;
            _exit.TrySetResult();
        }

        public Task WaitForExitAsync() => _exit.Task;

        public void Shutdown()
        {
            Interlocked.Increment(ref _shutdowns);
            Exit();
        }

        public void Dispose()
        {
            _pipe?.Dispose();
            Exit();
        }
    }

    // a clock that moves when the test moves it, and whose timers fire when the test fires them.
    private sealed class HeldClock : TimeProvider
    {
        private readonly Channel<HeldTimer> _timers = Channel.CreateUnbounded<HeldTimer>();
        private long _now;

        // the next timer made on the clock.
        public Task<HeldTimer> NextTimer => _timers.Reader.ReadAsync().AsTask();

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _now);

        public void Advance(TimeSpan by) => Interlocked.Add(ref _now, by.Ticks);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new HeldTimer(callback, state);
            _timers.Writer.TryWrite(timer);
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
}
