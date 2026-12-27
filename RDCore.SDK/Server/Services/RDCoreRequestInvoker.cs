using Microsoft.Extensions.Logging;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.JsonRpc.Server;
using System.Reactive.Concurrency;

namespace RDCore.SDK.Server.Services;

/// <summary>
/// Schedules what a server or a client receives as OmniSharp does, and lets go of each request and notification once it is handled.
/// </summary>
/// <remarks>
/// <para>
/// OmniSharp 0.19.9 keeps what it received, with its parameters, in two places. Its scheduler keeps every message until one of the other kind arrives (one
/// handled in parallel after some handled in order, or the reverse), which for some servers is never. The table it finds a cancelled request in
/// (<c>$/cancelRequest</c>) keeps for good each request that was handled before it was added, as one whose handler does not wait is.
/// </para>
/// <para>
/// The scheduler is given a stand-in without parameters, which holds the message until it is handled. The table is given a handle without parameters, which
/// leaves it once the request is handled, or abandoned, and the next message is scheduled.
/// </para>
/// <para>
/// The scheduler keeps the stand-ins, and what it made to schedule them, until a message of the other kind arrives. So once it was given
/// <see cref="KeptAtMost"/> messages handled in order and none is being handled, it is given an empty one handled in parallel before the next.
/// </para>
/// <para>
/// Messages handled in parallel are never followed by an empty one, and their stand-ins stay until one handled in order arrives: the next
/// message could then start later than what is read after it, such as the answer to a request of ours.
/// </para>
/// </remarks>
internal sealed class RDCoreRequestInvoker : DefaultRequestInvoker
{
    // how many messages handled in order the scheduler is given before it is made to let go of them.
    private const int KeptAtMost = 64;

    private readonly Queue _queue;

    /// <summary>
    /// Takes what OmniSharp gives its own invoker.
    /// </summary>
    /// <param name="router">Hands a request or a notification to its handler.</param>
    /// <param name="output">Sends the answers.</param>
    /// <param name="identifier">Says whether a message is handled in order or in parallel.</param>
    /// <param name="options">The timeout and the concurrency of the server or the client.</param>
    /// <param name="loggerFactory">Makes OmniSharp's own loggers.</param>
    /// <param name="scheduler">Times what is handled, for the timeout: the default scheduler of the server or the client.</param>
    public RDCoreRequestInvoker(IRequestRouter<IHandlerDescriptor?> router, IOutputHandler output, IRequestProcessIdentifier identifier,
        RequestInvokerOptions options, ILoggerFactory loggerFactory, IScheduler scheduler)
        : this(router, output, new Queue(identifier), options, loggerFactory, scheduler)
    {
    }

    // the base class asks the same object what kind a message is.
    private RDCoreRequestInvoker(IRequestRouter<IHandlerDescriptor?> router, IOutputHandler output, Queue queue,
        RequestInvokerOptions options, ILoggerFactory loggerFactory, IScheduler scheduler)
        : base(new Router(router, queue), output, queue, options, loggerFactory, scheduler)
    {
        _queue = queue;
    }

    // the last request scheduled. OmniSharp's one reader adds its handle to the table after InvokeRequest returns, and before it reads another message.
    private Handle? _last;

    public override RequestInvocationHandle InvokeRequest(IRequestDescriptor<IHandlerDescriptor?> descriptor, Request request)
    {
        LastIsInTheTable();
        TurnIfIdle(descriptor);
        var handle = new Handle(request);
        var standIn = new RequestStandIn(request, handle, _queue);
        var scheduled = base.InvokeRequest(descriptor, standIn);

        // a request abandoned while it waits its turn (ContentModified) is never routed. That takes a later message, so it is not missed here.
        scheduled.OnComplete += _ => standIn.End();

        // the handler's token is that of OmniSharp's own handle. The table is given ours, so it is ours that is cancelled.
        _ = handle.CancellationTokenSource.Token.UnsafeRegister(
            static source => ((CancellationTokenSource)source!).Cancel(), scheduled.CancellationTokenSource);
        return _last = handle;
    }

    public override void InvokeNotification(IRequestDescriptor<IHandlerDescriptor?> descriptor, Notification notification)
    {
        LastIsInTheTable();
        TurnIfIdle(descriptor);
        base.InvokeNotification(descriptor, new NotificationStandIn(notification));
    }

    // schedules an empty message handled in parallel, so that the scheduler lets go of those handled in order. The one arriving then replaces it.
    private void TurnIfIdle(IRequestDescriptor<IHandlerDescriptor?> descriptor)
    {
        if (!_queue.IsDue(descriptor.Default!))
        {
            return;
        }

        _queue.Turning = true;
        try
        {
            // the descriptor is only there because the base class asks for one: the empty message goes to no handler.
            base.InvokeNotification(descriptor, new Turn());
        }
        finally
        {
            _queue.Turning = false;
        }
    }

    private void LastIsInTheTable()
    {
        _last?.Release();
        _last = null;
    }

    // leaves the table when it is disposed: once the request is handled, and OmniSharp listens for it (it does by the time it reads the next message).
    private sealed class Handle(Request request) : RequestInvocationHandle(new Request(request.Id, request.Method, null))
    {
        private int _awaited = 2;

        public void Release()
        {
            if (Interlocked.Decrement(ref _awaited) == 0)
            {
                Dispose();
            }
        }
    }

    // says what kind the scheduler's messages are, and counts them. All but Ended is called by OmniSharp's one reader.
    private sealed class Queue(IRequestProcessIdentifier identifier) : IRequestProcessIdentifier
    {
        // of the messages the scheduler was last given: it starts with those handled in order.
        private RequestProcessType _kind = RequestProcessType.Serial;
        private int _given;
        private int _unhandled;

        // the empty message is being scheduled.
        public bool Turning { get; set; }

        public RequestProcessType Identify(IHandlerDescriptor descriptor)
        {
            var kind = Turning ? RequestProcessType.Parallel : identifier.Identify(descriptor);
            if (kind != _kind)
            {
                (_kind, _given) = (kind, 0);
            }

            _given++;
            if (!Turning)
            {
                _ = Interlocked.Increment(ref _unhandled);
            }

            return kind;
        }

        public void Ended() => Interlocked.Decrement(ref _unhandled);

        public bool IsDue(IHandlerDescriptor arriving)
            => _kind == RequestProcessType.Serial && _given >= KeptAtMost && Volatile.Read(ref _unhandled) == 0
                // one handled in parallel replaces them itself.
                && identifier.Identify(arriving) == RequestProcessType.Serial;
    }

    private sealed class Turn() : Notification("rdcore/turn", null);

    private sealed class RequestStandIn(Request request, Handle handle, Queue queue) : Request(request.Id, request.Method, null)
    {
        private Request? _received = request;
        private int _ended;

        // abandoned just as its turn comes, it is cancelled.
        public Request Take() => Interlocked.Exchange(ref _received, null) ?? throw new OperationCanceledException();

        public void End()
        {
            _received = null;
            if (Interlocked.Exchange(ref _ended, 1) == 0)
            {
                queue.Ended();
                handle.Release();
            }
        }
    }

    private sealed class NotificationStandIn(Notification notification) : Notification(notification.Method, null)
    {
        private Notification? _received = notification;

        public Notification Take() => Interlocked.Exchange(ref _received, null)!;
    }

    // what the scheduler routes is a stand-in or an empty message, once: the handler is given the message received.
    private sealed class Router(IRequestRouter<IHandlerDescriptor?> router, Queue queue) : IRequestRouter<IHandlerDescriptor?>
    {
        public async Task<ErrorResponse> RouteRequest(IRequestDescriptor<IHandlerDescriptor?> descriptors, Request request, CancellationToken token)
        {
            var standIn = (RequestStandIn)request;
            try
            {
                return await router.RouteRequest(descriptors, standIn.Take(), token).ConfigureAwait(false);
            }
            finally
            {
                standIn.End();
            }
        }

        public async Task RouteNotification(IRequestDescriptor<IHandlerDescriptor?> descriptors, Notification notification, CancellationToken token)
        {
            if (notification is Turn)
            {
                return;
            }

            try
            {
                await router.RouteNotification(descriptors, ((NotificationStandIn)notification).Take(), token).ConfigureAwait(false);
            }
            finally
            {
                queue.Ended();
            }
        }

        public IRequestDescriptor<IHandlerDescriptor?> GetDescriptors(Notification notification) => router.GetDescriptors(notification);

        public IRequestDescriptor<IHandlerDescriptor?> GetDescriptors(Request request) => router.GetDescriptors(request);
    }
}
