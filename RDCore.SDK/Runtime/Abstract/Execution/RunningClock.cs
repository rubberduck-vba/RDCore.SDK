namespace RDCore.SDK.Runtime.Abstract.Execution;

/// <summary>
/// How long a run has been running: the time since it started, the time it waited on the person left out. A run's time limit is measured by it.
/// </summary>
/// <remarks>
/// <para>
/// A run has its own clock, started when it is made: whatever starts a run makes one and sets it on the session (<see cref="IRuntimeSession.RunningClock"/>).
/// A step or a continue under a debugger goes on with the run's clock. Code run beside a stop (an expression evaluated, a statement typed there) runs on a
/// clock of its own, and puts the program's back when it is done, so the program's times are kept.
/// </para>
/// <para>
/// Whatever makes the program wait on the person opens a wait (<see cref="WaitingOnUser"/>) for as long as it waits: a dialog shown (<c>MsgBox</c>,
/// <c>InputBox</c>), a form shown modally, a stop under a debugger. The clock does not run while a wait is open. Waits may nest and overlap, as a
/// <c>MsgBox</c> shown by the handler of a modal form's event does: the clock runs again once the last one is closed.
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
    private readonly long _started = (time ?? TimeProvider.System).GetTimestamp();
    private long _waitStarted;
    private int _waits;
    private TimeSpan _waited;

    /// <summary>
    /// How long the run has been running: the time since the clock was made, <see cref="WaitedOnUser"/> left out.
    /// </summary>
    public TimeSpan Running
    {
        get
        {
            lock (_gate)
            {
                var now = _time.GetTimestamp();
                return _time.GetElapsedTime(_started, now) - WaitedAt(now);
            }
        }
    }

    /// <summary>
    /// How long the run has waited on the person since the clock was made, an open wait included.
    /// </summary>
    public TimeSpan WaitedOnUser
    {
        get
        {
            lock (_gate)
            {
                return WaitedAt(_time.GetTimestamp());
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

    // the time waited up to the given moment: one reading of the time serves the whole answer.
    private TimeSpan WaitedAt(long now) => _waits > 0 ? _waited + _time.GetElapsedTime(_waitStarted, now) : _waited;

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
