using MediatR;

namespace RDCore.SDK.Client.Connection;

/// <summary>
/// How long a child has kept silent since it was sent a request it must answer: the time the client spends handling what the child sent it meanwhile
/// does not count, since a child that asks (a <c>window/showMessageRequest</c> waiting for its user) waits for the client, and is not silent.
/// </summary>
/// <param name="clock">The clock the silence is kept by.</param>
/// <param name="cap">How long the child may keep silent before <see cref="Expired"/> completes.</param>
internal sealed class ChildSilence(TimeProvider clock, TimeSpan cap) : IDisposable
{
    // the longest a timer waits at once: one that waits longer is set again when it fires, and the silence is checked then.
    private static readonly TimeSpan LongestWait = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    private readonly object _gate = new();
    private readonly TaskCompletionSource _expired = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ITimer? _timer;
    private bool _listening;
    private int _answering;
    // the silence before the stretch under way, and when that stretch began: it is under way while the client handles nothing the child sent.
    private TimeSpan _silent;
    private long _since;

    /// <summary>
    /// Completes once the child has kept silent for the cap.
    /// </summary>
    public Task Expired => _expired.Task;

    /// <summary>
    /// The child's silence counts from now: it was sent what it must answer.
    /// </summary>
    public void Start()
    {
        lock (_gate)
        {
            _listening = true;
            _since = clock.GetTimestamp();
            _timer = clock.CreateTimer(static silence => ((ChildSilence)silence!).Check(), this, Due(), Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>
    /// The client handles something the child sent, until the result is disposed: the child's silence does not count meanwhile.
    /// </summary>
    public IDisposable Answering()
    {
        lock (_gate)
        {
            if (_answering++ == 0 && _listening)
            {
                _silent += clock.GetElapsedTime(_since);
                _timer!.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            }
        }
        return new Answered(this);
    }

    private void Done()
    {
        lock (_gate)
        {
            if (--_answering == 0 && _listening)
            {
                _since = clock.GetTimestamp();
                _timer!.Change(Due(), Timeout.InfiniteTimeSpan);
            }
        }
    }

    // a timer that fires early, or late while the client handles what the child sent, does not end the wait: the silence is what decides.
    private void Check()
    {
        lock (_gate)
        {
            if (!_listening || _answering > 0)
            {
                return;
            }
            if (_silent + clock.GetElapsedTime(_since) >= cap)
            {
                _expired.TrySetResult();
                return;
            }
            _timer!.Change(Due(), Timeout.InfiniteTimeSpan);
        }
    }

    // what is left of the cap from now, when the silence counts; nothing is, while the client handles what the child sent.
    private TimeSpan Due()
    {
        if (_answering > 0)
        {
            return Timeout.InfiniteTimeSpan;
        }
        var left = cap - _silent - clock.GetElapsedTime(_since);
        return left <= TimeSpan.Zero ? TimeSpan.Zero : left < LongestWait ? left : LongestWait;
    }

    /// <summary>
    /// The silence no longer counts: the child answered, or the wait is given up.
    /// </summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _listening = false;
            _timer?.Dispose();
        }
    }

    private sealed class Answered(ChildSilence silence) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0)
            {
                silence.Done();
            }
        }
    }
}

// around every request and notification of the child that the client handles: the child's silence does not count while it is handled.
internal sealed class AnsweringTheChild<TRequest, TResponse>(ChildSilence silence) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, CancellationToken cancellationToken, RequestHandlerDelegate<TResponse> next)
    {
        using (silence.Answering())
        {
            return await next();
        }
    }
}
