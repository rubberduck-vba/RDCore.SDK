namespace RDCore.SDK.Runtime.Abstract.Execution;

/// <summary>
/// How long a run of a session's program has been running: the time since it started, the time it waited on the person left out. A run's time limit is
/// measured by it.
/// </summary>
/// <remarks>
/// <para>
/// Whatever starts a run starts the clock (<see cref="Start"/>). Whatever makes the program wait on the person opens a wait (<see cref="WaitingOnUser"/>)
/// for as long as it waits: a dialog shown (<c>MsgBox</c>, <c>InputBox</c>), a form shown modally, a stop under a debugger. The clock does not run while a
/// wait is open. Waits may nest and overlap, as a <c>MsgBox</c> shown by the handler of a modal form's event does: the clock runs again once the last one
/// is closed.
/// </para>
/// <para>
/// A clock may be read and waited on from any thread: the program's own, and the threads that run the handlers of its events.
/// </para>
/// </remarks>
/// <param name="time">What the clock measures time by; <see cref="TimeProvider.System"/> when <see langword="null"/>.</param>
public sealed class RunningClock(TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private long? _started;
    private long _waitStarted;
    private int _waits;
    private TimeSpan _waited;

    /// <summary>
    /// How long the run has been running: the time since <see cref="Start"/>, <see cref="WaitedOnUser"/> left out. <see cref="TimeSpan.Zero"/> before
    /// the clock is started.
    /// </summary>
    public TimeSpan Running
    {
        get
        {
            lock (_gate)
            {
                return _started is { } started ? _time.GetElapsedTime(started) - WaitedSoFar() : TimeSpan.Zero;
            }
        }
    }

    /// <summary>
    /// How long the run has waited on the person since <see cref="Start"/>, an open wait included.
    /// </summary>
    public TimeSpan WaitedOnUser
    {
        get
        {
            lock (_gate)
            {
                return WaitedSoFar();
            }
        }
    }

    /// <summary>
    /// Starts the clock for a run: <see cref="Running"/> and <see cref="WaitedOnUser"/> are measured from now. A wait still open goes on, and counts from
    /// now.
    /// </summary>
    public void Start()
    {
        lock (_gate)
        {
            var now = _time.GetTimestamp();
            _started = now;
            _waited = TimeSpan.Zero;
            if (_waits > 0)
            {
                _waitStarted = now;
            }
        }
    }

    /// <summary>
    /// Opens a wait on the person: the clock does not run until it is closed, and every other wait opened meanwhile.
    /// </summary>
    /// <returns>What closes the wait when it is disposed; disposing it again does nothing.</returns>
    public IDisposable WaitingOnUser()
    {
        lock (_gate)
        {
            if (_waits++ == 0)
            {
                _waitStarted = _time.GetTimestamp();
            }
        }

        return new Wait(this);
    }

    private void Close()
    {
        lock (_gate)
        {
            if (--_waits == 0)
            {
                _waited += _time.GetElapsedTime(_waitStarted);
            }
        }
    }

    private TimeSpan WaitedSoFar() => _waits > 0 ? _waited + _time.GetElapsedTime(_waitStarted) : _waited;

    private sealed class Wait(RunningClock clock) : IDisposable
    {
        private int _closed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _closed, 1) == 0)
            {
                clock.Close();
            }
        }
    }
}
