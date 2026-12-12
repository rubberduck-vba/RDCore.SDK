using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace RDCore.SDK.Platform.Channels;

/// <summary>
/// A duplex channel of calls between two processes of the platform: each end calls methods of the other by name, and waits for the answer.
/// </summary>
/// <remarks>
/// <para>
/// The language server protocol carries what an editor and the platform say to each other, and is built for it: a document changes, a request about it is ordered
/// after the change. A call that a program makes to something another process runs is not that, and cannot afford it - a program makes them by the thousand, one
/// after the other, each waiting for the last. This is the bare minimum such a call needs: a frame that says which call it is and which answer is its own, a
/// thread that reads them, and nothing else between a caller and the code it calls.
/// </para>
/// <para>
/// Each frame is its length, its kind, the number of the call it is or answers, the name of the method it calls, and its payload, which is JSON.
/// </para>
/// <para>
/// What a call costs is mostly the threads it wakes: one at the other end to read it, one at this end to read the answer, as a pipe that is pinged and ponged
/// costs. Nothing else is put in the way. A frame is read in one read of the pipe, not one for its length and one for the rest - each read of a pipe opened for
/// overlapped I/O is a wait of its own, which doubled what a call cost. The thread that reads a call answers it itself, and hands the reading over to another,
/// so that a handler that waits on the other end - whose answer has to be read meanwhile - never keeps the channel from being read. A caller that waits for its
/// answer (<see cref="Call"/>) looks for it for a moment before it sleeps, so that an answer that comes back at once does not have to wake it.
/// </para>
/// <para>
/// ⚠️ A handler runs on whatever thread read its call, and two can run at once: what a handler touches, it guards. The order of the calls is the callers' to
/// keep, by waiting for each answer before making the next call.
/// </para>
/// </remarks>
public sealed class CallChannel : IDisposable
{
    private const byte CallFrame = 1;
    private const byte AnswerFrame = 2;
    private const byte FailureFrame = 3;

    // the most a frame puts in the stream at once. A pipe takes no write longer than the system can lock for it: one of 600 MB fails ("Insufficient
    // system resources exist to complete the requested service"), and a busy system locks less: the answer of a whole column of a worksheet, 115 MB, can
    // be too much.
    private const int Slice = 1024 * 1024;

    // the pipes of ListenAsync and Connect, named from the listening end: it reads .In and writes .Out.
    private const string InSuffix = ".In";
    private const string OutSuffix = ".Out";

    // what a pipe of ListenAsync takes that is not read yet before a write waits: a call's frame, by and large.
    private const int PipeBuffer = 64 * 1024;

    // how long a caller looks for its answer before it sleeps: about what a call costs that the other end answers at once. A thread that sleeps has to be woken,
    // which costs as much again.
    private static readonly TimeSpan Spin = TimeSpan.FromMicroseconds(250);

    // how long closing the channel keeps cancelling a read or a write that waits on its pipes (EndWhatWaits).
    private static readonly TimeSpan CancelFor = TimeSpan.FromSeconds(1);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Stream _input;
    private readonly Stream _output;
    private readonly BufferedStream _reading;
    private readonly object _writing = new();
    private readonly ConcurrentDictionary<long, Waiter> _pending = new();
    private readonly Dictionary<string, Handler> _handlers = new(StringComparer.Ordinal);
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SemaphoreSlim _followers = new(0);
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // 1 while a thread of the channel is in a read of the input, or a write of the output: what closing the channel has to end (EndWhatWaits).
    private int _inRead;
    private int _inWrite;

    // whether the first write to the output is its asynchronous write, after which a write that waits waits where disposing the output ends it (Prime): a
    // pipe, on Linux and macOS. Read and written in a write.
    private bool _primes;
    private int _idle;
    private bool _started;

    // the handlers, looked up by the characters of a name: a call frame's name finds its handler without a string of its own.
    private Dictionary<string, Handler>.AlternateLookup<ReadOnlySpan<char>> _methods;
    private long _lastCall;
    private int _disposed;

    /// <summary>
    /// Opens the listening end of a channel over two one-way named pipes, and waits for the other end to <see cref="Connect">connect</see>.
    /// </summary>
    /// <param name="pipeName">The name the two pipes are named after: <c>&lt;pipeName&gt;.In</c>, which this end reads, and <c>&lt;pipeName&gt;.Out</c>,
    /// which it writes.</param>
    /// <returns>Completes with this end's channel, not started, once the other end has connected to both pipes; faults with what failed the wait (an
    /// <see cref="IOException"/>, by and large), the pipes closed.</returns>
    /// <remarks>
    /// <para>
    /// Both pipes exist when this method returns, before the task completes: a process that says it is up after calling it can be connected to at once.
    /// The pipes are opened for synchronous I/O and for the current user only, and each takes 64 KB that is not read yet before a write waits.
    /// </para>
    /// <para>
    /// The wait is on a thread of its own, never the thread pool's: a pipe opened for synchronous I/O blocks the thread that waits for its connection.
    /// A process that no other end connects to keeps that thread, which is a background thread, until it exits.
    /// </para>
    /// </remarks>
    public static Task<CallChannel> ListenAsync(string pipeName)
    {
        var (input, output) = OpenListeningPipes(pipeName);
        var accepted = new TaskCompletionSource<CallChannel>(TaskCreationOptions.RunContinuationsAsynchronously);
        new Thread(() =>
        {
            try
            {
                // the other end connects to the input first, then the output.
                input.WaitForConnection();
                output.WaitForConnection();
                accepted.SetResult(new CallChannel(input, output));
            }
            // whatever fails the wait (a broken pipe, a socket error, a connection from another user) faults the task: an exception left on this thread
            // would end the process.
            catch (Exception failure)
            {
                output.Dispose();
                input.Dispose();
                accepted.SetException(failure);
            }
        }) { IsBackground = true, Name = "RDCore call channel listener" }.Start();
        return accepted.Task;
    }

    // the listening end's two pipes; the first is closed if the second fails to open.
    private static (NamedPipeServerStream Input, NamedPipeServerStream Output) OpenListeningPipes(string pipeName)
    {
        var input = new NamedPipeServerStream(
            pipeName + InSuffix, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly, PipeBuffer, 0);
        try
        {
            return (input, new NamedPipeServerStream(
                pipeName + OutSuffix, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly, 0, PipeBuffer));
        }
        catch
        {
            input.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Connects to the two pipes of a channel's listening end (<see cref="ListenAsync"/>), on the thread that calls it.
    /// </summary>
    /// <param name="pipeName">The name the listening end was given.</param>
    /// <param name="timeout">How long to wait for both pipes, all told.</param>
    /// <returns>This end's channel, not started.</returns>
    /// <exception cref="TimeoutException">The pipes were not there in time.</exception>
    /// <remarks>
    /// The connect is synchronous: when the listening end's pipes already exist, as they do once its process says it is up, it waits for nothing.
    /// </remarks>
    public static CallChannel Connect(string pipeName, TimeSpan timeout)
    {
        var started = Stopwatch.GetTimestamp();
        var output = new NamedPipeClientStream(".", pipeName + InSuffix, PipeDirection.Out, PipeOptions.CurrentUserOnly);
        var input = new NamedPipeClientStream(".", pipeName + OutSuffix, PipeDirection.In, PipeOptions.CurrentUserOnly);
        try
        {
            output.Connect(timeout);
            var left = timeout - Stopwatch.GetElapsedTime(started);
            input.Connect(left > TimeSpan.Zero ? left : TimeSpan.Zero);
            return new CallChannel(input, output);
        }
        catch
        {
            output.Dispose();
            input.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Creates a channel over one connected duplex stream, which it both reads and writes. Nothing is read until <see cref="Start"/>.
    /// </summary>
    /// <param name="stream">A duplex stream that is connected to the other end.</param>
    /// <remarks>
    /// ⚠️ On Windows, a duplex pipe opened for synchronous I/O deadlocks the channel: a write waits behind the read that waits on the same handle for the
    /// other end, whose own write waits the same way. A duplex pipe works only when it is opened with <see cref="PipeOptions.Asynchronous"/>, and then
    /// every read and write waits on a completion of the thread pool. <see cref="ListenAsync"/> and <see cref="Connect"/> open two one-way pipes instead,
    /// which can deadlock no channel and need no pool thread.
    /// </remarks>
    [Obsolete("Use CallChannel.ListenAsync and CallChannel.Connect, or CallChannel(Stream input, Stream output): on Windows, one duplex pipe opened for "
        + "synchronous I/O deadlocks a channel.")]
    public CallChannel(Stream stream)
        : this(stream, stream)
    {
    }

    /// <summary>
    /// Creates a channel over two connected one-way streams: what the other end writes is read from <paramref name="input"/>, and what this end writes
    /// goes to <paramref name="output"/>. Nothing is read until <see cref="Start"/>.
    /// </summary>
    /// <param name="input">The stream the other end's calls and answers arrive on.</param>
    /// <param name="output">The stream this end's calls and answers are written to.</param>
    /// <remarks>
    /// <para>
    /// Each stream is only read or only written, so both can be opened for synchronous I/O: a thread that waits on one of them is woken by the system
    /// itself, where a synchronous read or write of a stream opened for asynchronous I/O waits on a completion that another thread receives first.
    /// <see cref="ListenAsync"/> and <see cref="Connect"/> open such a pair of named pipes.
    /// </para>
    /// <para>
    /// ⚠️ On Windows, one duplex pipe opened for synchronous I/O, given as both streams, deadlocks the channel: a write waits behind the read that waits
    /// on the same handle for the other end, whose own write waits the same way.
    /// </para>
    /// <para>
    /// On Linux and macOS, the channel's first write to a pipe given as <paramref name="output"/> is the pipe's asynchronous write, which sets it
    /// non-blocking: a write that waits for the other end to read then waits in .NET, where disposing the channel ends it, and no thread-pool thread wakes
    /// it. On macOS, disposing a pipe does not end a write that waits in the system.
    /// </para>
    /// </remarks>
    public CallChannel(Stream input, Stream output)
    {
        _input = input;
        _output = output;
        _primes = !OperatingSystem.IsWindows() && output is PipeStream;

        // a frame is read as one read of what has arrived, rather than one for its length and another for the rest: each read of a pipe costs a wait of its own.
        _reading = new BufferedStream(input, 64 * 1024);
    }

    /// <summary>
    /// Completes when the channel is closed: the other end closed it or went away, a frame failed to be written, or this end was disposed. The streams
    /// close with the channel, so that the other end is told.
    /// </summary>
    public Task Closed => _closed.Task;

    /// <summary>
    /// Says how the calls of a method are answered. Every method is registered before the channel is <see cref="Start">started</see>.
    /// </summary>
    /// <typeparam name="TCall">What the method is called with.</typeparam>
    /// <typeparam name="TAnswer">What it answers.</typeparam>
    /// <param name="method">The name of the method.</param>
    /// <param name="handler">Answers a call; what it throws is the caller's failure.</param>
    /// <exception cref="InvalidOperationException">The channel has started.</exception>
    public void Handle<TCall, TAnswer>(string method, Func<TCall, TAnswer> handler)
    {
        if (_started)
        {
            throw new InvalidOperationException("The methods of a channel are registered before it starts.");
        }

        _handlers[method] = new Handler<TCall, TAnswer>(handler);
    }

    /// <summary>
    /// Starts reading what the other end sends.
    /// </summary>
    public void Start()
    {
        _started = true;
        _methods = _handlers.GetAlternateLookup<ReadOnlySpan<char>>();
        Read();
    }

    /// <summary>
    /// Calls a method of the other end, and waits for the answer.
    /// </summary>
    /// <typeparam name="TCall">What the method is called with.</typeparam>
    /// <typeparam name="TAnswer">What it answers.</typeparam>
    /// <param name="method">The name of the method.</param>
    /// <param name="call">What it is called with.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="CallChannelException">The other end failed to answer, or the channel closed first.</exception>
    public TAnswer Call<TCall, TAnswer>(string method, TCall call)
    {
        var waiter = SynchronousWaiter.Take();
        Send(method, call, waiter);
        return JsonSerializer.Deserialize<TAnswer>(waiter.Wait().Span, Json)!;
    }

    /// <summary>
    /// Calls a method of the other end.
    /// </summary>
    /// <typeparam name="TCall">What the method is called with.</typeparam>
    /// <typeparam name="TAnswer">What it answers.</typeparam>
    /// <param name="method">The name of the method.</param>
    /// <param name="call">What it is called with.</param>
    /// <returns>Completes with the answer; faults with a <see cref="CallChannelException"/> when the other end failed to answer, or the channel closed first.</returns>
    public Task<TAnswer> CallAsync<TCall, TAnswer>(string method, TCall call)
    {
        var waiter = new AsynchronousWaiter();
        try
        {
            Send(method, call, waiter);
        }
        catch (CallChannelException failure)
        {
            return Task.FromException<TAnswer>(failure);
        }

        return waiter.Answer.ContinueWith(
            static answered => JsonSerializer.Deserialize<TAnswer>(answered.GetAwaiter().GetResult().Span, Json)!,
            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private void Send<TCall>(string method, TCall call, Waiter waiter)
    {
        var number = Interlocked.Increment(ref _lastCall);
        var frame = FrameWriter.Of(CallFrame, number, method, call);
        try
        {
            _pending[number] = waiter;
            if (_closed.Task.IsCompleted)
            {
                _ = _pending.TryRemove(number, out _);
                throw new CallChannelException(Exceptions.CallChannel_Closed);
            }

            try
            {
                Write(frame.Written);
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
            {
                _ = _pending.TryRemove(number, out _);
                Close();
                throw new CallChannelException(Exceptions.CallChannel_Closed, exception);
            }
        }
        finally
        {
            frame.Give();
        }
    }

    private void Write(ReadOnlyMemory<byte> frame)
    {
        lock (_writing)
        {
            Volatile.Write(ref _inWrite, 1);
            try
            {
                for (var written = _primes ? Prime(frame) : 0; written < frame.Length; written += Slice)
                {
                    _output.Write(frame.Span.Slice(written, Math.Min(Slice, frame.Length - written)));
                }

                _output.Flush();
            }
            finally
            {
                Leave(ref _inWrite);
            }
        }
    }

    // On Linux and macOS, a pipe is a socket, opened blocking, and a synchronous write that waits for the other end to read waits in the system: on
    // macOS, neither the write nor the pipe's disposal ends until the other end reads or goes. The pipe's asynchronous write sets its socket
    // non-blocking, once: its synchronous write then waits in .NET, woken by the thread that watches the sockets with no pool thread, and disposing the
    // pipe ends that wait, which fails the write (an IOException). The first frame's length prefix is that asynchronous write: nothing was written to the
    // pipe before it, so it completes at once. Gives how much of the frame it wrote. One race is left to .NET: the thread that watches the sockets reads
    // whether a socket's next send is synchronous without a lock, and when it reads it wrong it gives the wake to the thread pool instead
    // (SocketAsyncContext.HandleSyncEventsSpeculatively, dotnet/runtime v11.0.1 SocketAsyncContext.Unix.cs:2228-2236): rare, and then that wait waits for
    // a pool thread, for as long as the pool is starved. On Linux, each wait also queues one work item to the pool that does nothing the writer waits on:
    // the pipe's socket reads as readable on every edge, and its receive queue has no synchronous operation to settle (SocketAsyncEngine.Unix.cs:284-308).
    private int Prime(ReadOnlyMemory<byte> frame)
    {
        _primes = false;
        _output.WriteAsync(frame[..4]).AsTask().GetAwaiter().GetResult();
        return 4;
    }

    private void ReadExactly(Span<byte> buffer)
    {
        Volatile.Write(ref _inRead, 1);
        try
        {
            _reading.ReadExactly(buffer);
        }
        finally
        {
            Leave(ref _inRead);
        }
    }

    // a thread leaves a read or a write: the last one out of a closed channel says it has stopped.
    private void Leave(ref int inside)
    {
        _ = Interlocked.Exchange(ref inside, 0);
        StoppedIfIdle();
    }

    private void StoppedIfIdle()
    {
        if (_closed.Task.IsCompleted && Volatile.Read(ref _inRead) == 0 && Volatile.Read(ref _inWrite) == 0)
        {
            _ = _stopped.TrySetResult();
        }
    }

    // One thread reads at a time: the one that reads a call hands the reading to another and answers the call, then waits to be handed the reading back. The
    // threads are the channel's own, not the pool's - a handler blocks its thread for as long as it waits, and a reader that the pool has no thread for would
    // keep every answer from being read: one that is idle takes over, or a new one when none is.
    private void Read()
    {
        int idle;
        do
        {
            idle = Volatile.Read(ref _idle);
            if (idle == 0)
            {
                new Thread(Follow) { IsBackground = true, Name = "RDCore call channel" }.Start();
                return;
            }
        }
        while (Interlocked.CompareExchange(ref _idle, idle - 1, idle) != idle);

        _ = _followers.Release();
    }

    private void Follow()
    {
        while (ReadUntilACall() is { } call)
        {
            Answer(call.Number, call.Method, call.Handler, call.Payload);

            // the next call comes as soon as the last one is answered: the thread looks for its turn for a moment before it sleeps.
            _ = Interlocked.Increment(ref _idle);
            var started = Stopwatch.GetTimestamp();
            var promoted = false;
            while (!(promoted = _followers.Wait(0)) && Stopwatch.GetElapsedTime(started) < Spin)
            {
                Thread.SpinWait(20);
            }

            if (!promoted)
            {
                _followers.Wait();
            }

            if (_closed.Task.IsCompleted)
            {
                return;
            }
        }
    }

    // a frame's payload is read where it lies in the frame, which is the one array a frame costs: whoever has the payload keeps it for as long as it needs.
    private (long Number, string Method, Handler? Handler, ReadOnlyMemory<byte> Payload)? ReadUntilACall()
    {
        Span<byte> header = stackalloc byte[4];
        try
        {
            // a closed channel reads nothing more, not even what its buffer already holds: a call there would be answered after Dispose returned.
            while (!_closed.Task.IsCompleted)
            {
                ReadExactly(header);
                var frame = new byte[BinaryPrimitives.ReadInt32LittleEndian(header)];
                ReadExactly(frame);

                var kind = frame[0];
                var number = BinaryPrimitives.ReadInt64LittleEndian(frame.AsSpan(1));
                var name = BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(9));
                var payload = frame.AsMemory(11 + name);

                switch (kind)
                {
                    case CallFrame when _closed.Task.IsCompleted:
                        return null;
                    case CallFrame:
                        Read();
                        var method = MethodOf(frame.AsSpan(11, name), out var handler);
                        return (number, method, handler, payload);
                    case AnswerFrame when _pending.TryRemove(number, out var answered):
                        answered.Complete(payload);
                        break;
                    case FailureFrame when _pending.TryRemove(number, out var failed):
                        failed.Fail(new CallChannelException(Encoding.UTF8.GetString(payload.Span)));
                        break;
                }
            }

            return null;
        }
        catch (Exception exception) when (exception is IOException or EndOfStreamException or ObjectDisposedException or OperationCanceledException)
        {
            // the other end is gone, or this one was disposed: either way, nothing more is read.
            Close();
            return null;
        }
    }

    // the name of the method a call frame names, and what answers it: a name that a handler has is that handler's own string.
    private string MethodOf(ReadOnlySpan<byte> name, out Handler? handler)
    {
        Span<char> characters = stackalloc char[128];
        if (name.Length <= characters.Length)
        {
            characters = characters[..Encoding.UTF8.GetChars(name, characters)];
            if (_methods.TryGetValue(characters, out var method, out handler))
            {
                return method;
            }

            return new string(characters);
        }

        var named = Encoding.UTF8.GetString(name);
        _ = _handlers.TryGetValue(named, out handler);
        return named;
    }

    private void Answer(long number, string method, Handler? handler, ReadOnlyMemory<byte> payload)
    {
        FrameWriter answer;
        try
        {
            answer = handler?.Answer(number, payload.Span)
                ?? throw new CallChannelException(string.Format(System.Globalization.CultureInfo.CurrentCulture, Exceptions.CallChannel_NoSuchMethod, method));
        }
        catch (Exception exception)
        {
            answer = FrameWriter.OfText(FailureFrame, number, exception.Message);
        }

        try
        {
            Write(answer.Written);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // a caller that is gone has nobody to answer, and an answer that failed to go is cut short: either way, the channel closes.
            Close();
        }
        finally
        {
            answer.Give();
        }
    }

    // the calls that wait for an answer get none: they fail, and say why.
    private void Close()
    {
        if (!_closed.TrySetResult())
        {
            return;
        }

        foreach (var number in _pending.Keys)
        {
            if (_pending.TryRemove(number, out var waiting))
            {
                waiting.Fail(new CallChannelException(Exceptions.CallChannel_Closed));
            }
        }

        // the threads that wait for their turn to read have nothing left to read, and go.
        _ = _followers.Release(Math.Max(1, Volatile.Read(ref _idle)));

        // the other end reads what this one writes: a frame that a failed write cut short would keep it waiting for the rest, and its caller for an answer
        // that never comes. The streams close with the channel, which tells the other end there is no more. The output closes first: the other end, told
        // there is no more, closes its own, which ends a read of the input that is still waiting.
        var output = HeldHandleOf(_output);
        var input = HeldHandleOf(_input);
        _output.Dispose();
        _input.Dispose();
        EndWhatWaits(output, input);
    }

    // A read or a write of a pipe opened for synchronous I/O does not end when the pipe is disposed while the other end is alive but hung: the handle stays
    // open until the call returns, which is when the other end writes, reads, closes or goes. On Windows, the I/O that waits on the channel's own pipes is
    // cancelled repeatedly until no thread of the channel waits there, for a second at most; past that, a thread that still waits is left to the other end's
    // going. A read of a pipe or a write that starts after the pipes are disposed fails at once, and the reader reads nothing more once the channel is
    // closed, not even what its buffer holds: only a read or a write that had started can wait. On Linux and macOS, disposing a pipe ends a read that
    // waits on it, and a write that waits on it waits in .NET, which disposing the pipe ends too (Prime).
    private void EndWhatWaits(SafePipeHandle? output, SafePipeHandle? input)
    {
        try
        {
            if (output is null && input is null)
            {
                return;
            }

            var started = Stopwatch.GetTimestamp();
            while ((Volatile.Read(ref _inRead) | Volatile.Read(ref _inWrite)) != 0 && Stopwatch.GetElapsedTime(started) < CancelFor)
            {
                Cancel(output);
                Cancel(input);
                Thread.Sleep(1);
            }
        }
        finally
        {
            output?.DangerousRelease();
            input?.DangerousRelease();
            StoppedIfIdle();
        }
    }

    // the handle of a pipe, kept open past the stream's disposal until its I/O is cancelled; none off Windows, or for a stream that is not a pipe.
    private static SafePipeHandle? HeldHandleOf(Stream stream)
    {
        if (!OperatingSystem.IsWindows() || stream is not PipeStream pipe)
        {
            return null;
        }

        try
        {
            var handle = pipe.SafePipeHandle;
            var held = false;
            handle.DangerousAddRef(ref held);
            return held ? handle : null;
        }
        catch (Exception exception) when (exception is ObjectDisposedException or InvalidOperationException)
        {
            return null;
        }
    }

    // every I/O of this process on the handle, and nothing else: the handle is the channel's own.
    private static void Cancel(SafePipeHandle? handle)
    {
        if (handle is not null)
        {
            _ = CancelIoEx(handle.DangerousGetHandle(), IntPtr.Zero);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CancelIoEx(IntPtr file, IntPtr overlapped);

    /// <summary>
    /// Whether a thread of the channel is in a read of its input.
    /// </summary>
    internal bool IsReading => Volatile.Read(ref _inRead) != 0;

    /// <summary>
    /// Whether a thread of the channel is in a write of its output.
    /// </summary>
    internal bool IsWriting => Volatile.Read(ref _inWrite) != 0;

    /// <summary>
    /// Completes once the channel is closed and none of its threads is in a read or a write of its streams.
    /// </summary>
    internal Task Stopped => _stopped.Task;

    /// <summary>
    /// Closes the channel, and the streams it reads and writes: the output first, then the input. On Windows, a read or a write of a pipe that waits on
    /// the other end while it is alive but hung is cancelled, which can take up to a second.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Close();
    }

    // what answers the calls of a method: it reads a call, runs the handler, and writes the answer as a frame.
    private abstract class Handler
    {
        public abstract FrameWriter Answer(long number, ReadOnlySpan<byte> payload);
    }

    // the frame is taken once the handler has answered: a handler that calls the other end writes that call's frame first.
    private sealed class Handler<TCall, TAnswer>(Func<TCall, TAnswer> handler) : Handler
    {
        public override FrameWriter Answer(long number, ReadOnlySpan<byte> payload) =>
            FrameWriter.Of(AnswerFrame, number, string.Empty, handler(JsonSerializer.Deserialize<TCall>(payload, Json)!));
    }

    // A frame being written: [length][kind][number][method length][method][payload], the length counting everything after itself, and set once the
    // payload is in. A thread keeps its frame for the next one it writes, buffer and all, unless the buffer grew past a slice: a frame that long is rare,
    // and its buffer is let go. A thread that writes a frame while its kept one is in use gets a new one.
    private sealed class FrameWriter
    {
        [ThreadStatic]
        private static FrameWriter? t_kept;

        private readonly ArrayBufferWriter<byte> _buffer = new(256);
        private readonly Utf8JsonWriter _json;

        private FrameWriter()
        {
            _json = new Utf8JsonWriter(_buffer, new JsonWriterOptions { Encoder = Json.Encoder, Indented = Json.WriteIndented });
        }

        // the frame, its length set.
        public ReadOnlyMemory<byte> Written
        {
            get
            {
                _ = MemoryMarshal.TryGetArray(_buffer.WrittenMemory, out var frame);
                BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(0, 4), frame.Count - 4);
                return frame;
            }
        }

        // a frame whose payload is a value, as JSON.
        public static FrameWriter Of<T>(byte kind, long number, string method, T value)
        {
            var frame = Begin(kind, number, method);
            try
            {
                frame._json.Reset(frame._buffer);
                JsonSerializer.Serialize(frame._json, value, Json);
                frame._json.Flush();
                return frame;
            }
            catch
            {
                frame.Give();
                throw;
            }
        }

        // a frame whose payload is a text, as UTF-8.
        public static FrameWriter OfText(byte kind, long number, string text)
        {
            var frame = Begin(kind, number, string.Empty);
            _ = Encoding.UTF8.GetBytes(text, frame._buffer);
            return frame;
        }

        public void Give()
        {
            if (_buffer.Capacity <= Slice)
            {
                t_kept = this;
            }
        }

        private static FrameWriter Begin(byte kind, long number, string method)
        {
            var frame = t_kept ?? new FrameWriter();
            t_kept = null;
            frame._buffer.ResetWrittenCount();

            var name = Encoding.UTF8.GetByteCount(method);
            var head = frame._buffer.GetSpan(15 + name);
            head[4] = kind;
            BinaryPrimitives.WriteInt64LittleEndian(head[5..], number);
            BinaryPrimitives.WriteUInt16LittleEndian(head[13..], checked((ushort)name));
            _ = Encoding.UTF8.GetBytes(method, head[15..]);
            frame._buffer.Advance(15 + name);
            return frame;
        }
    }

    // what waits for the answer to a call.
    private abstract class Waiter
    {
        public abstract void Complete(ReadOnlyMemory<byte> payload);

        public abstract void Fail(Exception failure);
    }

    // A thread that waits: it looks for its answer for a moment before it sleeps, so that an answer that comes back at once does not have to wake it. A
    // thread waits for one answer at a time, and keeps its waiter for its next call once the answer is in: the waiter is only kept once whoever answered
    // has left it, which is under its lock, and a waiter whose call failed to go is not kept, as whoever closed the channel may yet fail it.
    private sealed class SynchronousWaiter : Waiter
    {
        [ThreadStatic]
        private static SynchronousWaiter? t_kept;

        private ReadOnlyMemory<byte> _payload;
        private Exception? _failure;
        private volatile bool _done;

        public static SynchronousWaiter Take()
        {
            var waiter = t_kept ?? new SynchronousWaiter();
            t_kept = null;
            return waiter;
        }

        public override void Complete(ReadOnlyMemory<byte> payload)
        {
            lock (this)
            {
                _payload = payload;
                _done = true;
                Monitor.Pulse(this);
            }
        }

        public override void Fail(Exception failure)
        {
            lock (this)
            {
                _failure = failure;
                _done = true;
                Monitor.Pulse(this);
            }
        }

        public ReadOnlyMemory<byte> Wait()
        {
            var started = Stopwatch.GetTimestamp();
            while (!_done && Stopwatch.GetElapsedTime(started) < Spin)
            {
                Thread.SpinWait(20);
            }

            ReadOnlyMemory<byte> payload;
            Exception? failure;
            lock (this)
            {
                while (!_done)
                {
                    _ = Monitor.Wait(this);
                }

                (payload, failure) = (_payload, _failure);
                (_payload, _failure, _done) = (default, null, false);
            }

            t_kept = this;
            return failure is null ? payload : throw failure;
        }
    }

    private sealed class AsynchronousWaiter : Waiter
    {
        private readonly TaskCompletionSource<ReadOnlyMemory<byte>> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<ReadOnlyMemory<byte>> Answer => _answer.Task;

        public override void Complete(ReadOnlyMemory<byte> payload) => _answer.TrySetResult(payload);

        public override void Fail(Exception failure) => _answer.TrySetException(failure);
    }
}

/// <summary>
/// A call over a <see cref="CallChannel"/> got no answer: the other end failed to answer it, or the channel closed before it did.
/// </summary>
public sealed class CallChannelException : Exception
{
    /// <summary>
    /// Creates the failure.
    /// </summary>
    /// <param name="message">What the other end said, or why there was no answer.</param>
    /// <param name="inner">What made it fail, when it failed at this end.</param>
    public CallChannelException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}
