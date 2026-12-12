using RDCore.SDK.Platform.Channels;
using System.IO.Pipes;

namespace RDCore.Tests.Platform;

/// <summary>
/// A channel of calls between two processes of the platform: each end calls methods of the other by name, waits for the answer, and is told when there is none.
/// </summary>
// one at a time: each test blocks threads on pipes opened for synchronous I/O, and each runs on a thread of its own under its timeout. A dozen alongside
// each other starve the thread pool that their own waits complete on, and time out; one at a time, each takes milliseconds.
[TestClass]
[TestCategory("Platform channels")]
[DoNotParallelize]
public sealed class CallChannelTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    // two ends of a channel, each with a pipe it reads and a pipe it writes: the methods are registered before the channels start.
    private sealed class Ends(CallChannel serving, CallChannel calling) : IDisposable
    {
        public CallChannel Serving { get; } = serving;

        public CallChannel Calling { get; } = calling;

        // the pipes of CallChannel.ListenAsync and CallChannel.Connect.
        public static async Task<Ends> ConnectAsync()
        {
            var name = NewPipeName();
            var listening = CallChannel.ListenAsync(name);
            var calling = CallChannel.Connect(name, Patience);
            return new Ends(await listening, calling);
        }

        // pipes of the test's own, where the serving end writes through what `output` makes of its pipe.
        public static async Task<Ends> ConnectAsync(Func<Stream, Stream> output)
        {
            var name = NewPipeName();
            var servingInput = new NamedPipeServerStream(name + ".in", PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly);
            var servingOutput = new NamedPipeServerStream(name + ".out", PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly);
            var callingOutput = new NamedPipeClientStream(".", name + ".in", PipeDirection.Out, PipeOptions.CurrentUserOnly);
            var callingInput = new NamedPipeClientStream(".", name + ".out", PipeDirection.In, PipeOptions.CurrentUserOnly);
            // the serving end waits for its connections on a thread of its own, as CallChannel.ListenAsync does: pipes opened for synchronous I/O block it.
            var accepted = OnAThreadOfItsOwn(() =>
            {
                servingInput.WaitForConnection();
                servingOutput.WaitForConnection();
                return true;
            });
            callingOutput.Connect(Patience);
            callingInput.Connect(Patience);
            await accepted.WaitAsync(Patience);
            return new Ends(new CallChannel(servingInput, output(servingOutput)), new CallChannel(callingInput, callingOutput));
        }

        // macOS: a pipe is a socket under $TMPDIR, and a socket path is at most 104 characters.
        private static string NewPipeName() => "rdc-channel-" + Guid.NewGuid().ToString("N")[..12];

        public void Start()
        {
            Serving.Start();
            Calling.Start();
        }

        // a channel closes its streams with it.
        public void Dispose()
        {
            Calling.Dispose();
            Serving.Dispose();
        }
    }

    // an end of a pipe that takes no write longer than `most` bytes, as a pipe takes none longer than the system can lock for it, and that breaks for good
    // once it has taken `breaksAfter` bytes, in the middle of a write.
    private sealed class Narrow(Stream pipe, int most, long breaksAfter = long.MaxValue) : Stream
    {
        private long _taken;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => pipe.Read(buffer, offset, count);

        public override int Read(Span<byte> buffer) => pipe.Read(buffer);

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (buffer.Length > most)
            {
                throw new IOException("Insufficient system resources exist to complete the requested service.");
            }

            var left = breaksAfter - _taken;
            if (buffer.Length > left)
            {
                pipe.Write(buffer[..(int)left]);
                pipe.Flush();
                _taken = breaksAfter;
                throw new IOException("The pipe has been ended.");
            }

            pipe.Write(buffer);
            _taken += buffer.Length;
        }

        public override void Flush() => pipe.Flush();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                pipe.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private sealed record class Greeting(string Name, int Times);

    // a caller that waits blocks its thread, as a program does: it gets a thread of its own, rather than one the pool shares with the tests that run alongside.
    private static Task<T> OnAThreadOfItsOwn<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        new Thread(() =>
        {
            try
            {
                done.SetResult(work());
            }
            catch (Exception exception)
            {
                done.SetException(exception);
            }
        }) { IsBackground = true }.Start();
        return done.Task;
    }

    [TestMethod]
    [Timeout(5_000)]
    public async Task ACall_IsAnsweredWithWhatItsHandlerReturns()
    {
        using var ends = await Ends.ConnectAsync();
        ends.Serving.Handle<Greeting, string>("greet", greeting => string.Concat(Enumerable.Repeat($"quack {greeting.Name}! ", greeting.Times)).Trim());
        ends.Start();

        Assert.AreEqual("quack Rick! quack Rick!", ends.Calling.Call<Greeting, string>("greet", new Greeting("Rick", 2)));
        Assert.AreEqual("quack Duck!", await ends.Calling.CallAsync<Greeting, string>("greet", new Greeting("Duck", 1)).WaitAsync(Patience));
    }

    [TestMethod]
    [Timeout(5_000)]
    public async Task WhatAHandlerThrows_IsTheCallersFailure()
    {
        using var ends = await Ends.ConnectAsync();
        ends.Serving.Handle<int, int>("divide", divisor => 42 / divisor);
        ends.Start();

        var failure = Assert.ThrowsExactly<CallChannelException>(() => ends.Calling.Call<int, int>("divide", 0));

        Assert.AreEqual(new DivideByZeroException().Message, failure.Message);
        Assert.AreEqual(21, ends.Calling.Call<int, int>("divide", 2), "a failure is the one call's, and the channel goes on");
    }

    [TestMethod]
    [Timeout(5_000)]
    public async Task AMethodTheOtherEndHasNot_IsAFailureThatSaysWhich()
    {
        using var ends = await Ends.ConnectAsync();
        ends.Start();

        var failure = Assert.ThrowsExactly<CallChannelException>(() => ends.Calling.Call<int, int>("nothing", 0));

        StringAssert.Contains(failure.Message, "nothing");
    }

    // a name is read from the frame as UTF-8, whatever its length or its characters.
    [TestMethod]
    [Timeout(5_000)]
    [DataRow("square")]
    [DataRow("carré²")]
    [DataRow(200)]
    public async Task AMethodOfAnyName_IsAnsweredByItsHandler_AndAMissingOneIsNamedInItsFailure(object name)
    {
        var method = name as string ?? new string('m', (int)name);
        using var ends = await Ends.ConnectAsync();
        ends.Serving.Handle<int, int>(method, value => value * value);
        ends.Start();

        Assert.AreEqual(9, ends.Calling.Call<int, int>(method, 3));
        var failure = Assert.ThrowsExactly<CallChannelException>(() => ends.Calling.Call<int, int>(method + "é", 3));
        StringAssert.Contains(failure.Message, method + "é");
    }

    private sealed class Loop
    {
        public Loop? Next { get; set; }
    }

    // what a handler answers is written as JSON once the handler returns: an answer that cannot be written is the caller's failure, as what a handler
    // throws is, and the channel goes on.
    [TestMethod]
    [Timeout(5_000)]
    public async Task AnAnswerThatCannotBeWrittenAsJson_IsTheCallersFailure_AndTheChannelGoesOn()
    {
        using var ends = await Ends.ConnectAsync();
        ends.Serving.Handle<int, Loop>("loop", _ =>
        {
            var loop = new Loop();
            loop.Next = loop;
            return loop;
        });
        ends.Serving.Handle<int, int>("square", value => value * value);
        ends.Start();

        _ = Assert.ThrowsExactly<CallChannelException>(() => ends.Calling.Call<int, Loop>("loop", 0));

        Assert.AreEqual(16, ends.Calling.Call<int, int>("square", 4));
    }

    // what an event of a server is: a call is being answered, and its handler calls the end that made it - which answers while it waits for its own answer.
    [TestMethod]
    [Timeout(5_000)]
    public async Task AHandlerThatCallsTheOtherEnd_IsAnsweredWhileTheCallItAnswersWaits()
    {
        using var ends = await Ends.ConnectAsync();
        ends.Serving.Handle<int, int>("outer", value => ends.Serving.Call<int, int>("inner", value) + 1);
        ends.Calling.Handle<int, int>("inner", value => value * 10);
        ends.Start();

        var answer = await OnAThreadOfItsOwn(() => ends.Calling.Call<int, int>("outer", 4)).WaitAsync(Patience);

        Assert.AreEqual(41, answer);
    }

    // calls made from a starved pool: more work items than it may have threads, each making a call it awaits, then one it waits for, then, once it has
    // yielded, another it awaits, so that the calls of several work items take turns on one thread. Each gets its own answer, its own length and text: what
    // a thread keeps for its next call, the frame it writes and the waiter it waits in, is never held across an await. The ends start first, since a
    // listening end accepts its connection on the pool, and the pool's limits are restored however the test ends.
    [TestMethod]
    [Timeout(5_000)]
    public async Task CallsFromAStarvedPool_TakingTurnsOnItsThreads_EachGetTheirOwnAnswer()
    {
        using var ends = await Ends.ConnectAsync();
        ends.Serving.Handle<string, string>("echo", text => text);
        ends.Start();

        var workItems = 4 * Environment.ProcessorCount;
        string[][] answers;
        ThreadPool.GetMinThreads(out var minWorkers, out var minIo);
        ThreadPool.GetMaxThreads(out var maxWorkers, out var maxIo);
        try
        {
            Assert.IsTrue(ThreadPool.SetMinThreads(1, minIo));
            Assert.IsTrue(ThreadPool.SetMaxThreads(Environment.ProcessorCount, maxIo));
            answers = await Task.WhenAll(Enumerable.Range(0, workItems).Select(item => Task.Run(async () =>
            {
                var mine = new string((char)('a' + (item % 26)), 1 + item);
                var first = await ends.Calling.CallAsync<string, string>("echo", mine + "1");
                var second = ends.Calling.Call<string, string>("echo", mine + "2");
                await Task.Yield();
                var third = await ends.Calling.CallAsync<string, string>("echo", mine + "3");
                return new[] { first, second, third };
            }))).WaitAsync(Patience);
        }
        finally
        {
            _ = ThreadPool.SetMaxThreads(maxWorkers, maxIo);
            _ = ThreadPool.SetMinThreads(minWorkers, minIo);
        }

        for (var item = 0; item < workItems; item++)
        {
            var mine = new string((char)('a' + (item % 26)), 1 + item);
            CollectionAssert.AreEqual(new[] { mine + "1", mine + "2", mine + "3" }, answers[item], $"work item {item}");
        }
    }

    [TestMethod]
    [Timeout(5_000)]
    public async Task CallsMadeAtOnce_EachGetTheirOwnAnswer()
    {
        using var ends = await Ends.ConnectAsync();
        ends.Serving.Handle<int, int>("square", value => value * value);
        ends.Start();

        var answers = await Task.WhenAll(Enumerable.Range(1, 20).Select(value => OnAThreadOfItsOwn(() => ends.Calling.Call<int, int>("square", value)))).WaitAsync(Patience);

        CollectionAssert.AreEqual(Enumerable.Range(1, 20).Select(value => value * value).ToArray(), answers);
    }

    [TestMethod]
    [Timeout(5_000)]
    public async Task WhenTheOtherEndGoesAway_ACallThatWaitsFails_AndTheChannelIsClosed()
    {
        using var ends = await Ends.ConnectAsync();
        using var answering = new ManualResetEventSlim();

        // the handler stalls until the test ends, rather than hold its thread for the rest of the run.
        var ended = new TaskCompletionSource();
        ends.Serving.Handle<int, int>("stall", value =>
        {
            answering.Set();
            ended.Task.Wait();
            return value;
        });
        ends.Start();

        try
        {
            var stalled = ends.Calling.CallAsync<int, int>("stall", 1);
            Assert.IsTrue(answering.Wait(Patience));
            ends.Serving.Dispose();

            await Assert.ThrowsExactlyAsync<CallChannelException>(() => stalled.WaitAsync(Patience));
            await ends.Calling.Closed.WaitAsync(Patience);
            Assert.ThrowsExactly<CallChannelException>(() => ends.Calling.Call<int, int>("stall", 2));
        }
        finally
        {
            ended.SetResult();
        }
    }

    // the answer of a whole column of a worksheet is 115 MB, more than a busy system can lock for one write to a pipe: a frame is written in pieces a
    // pipe takes.
    [TestMethod]
    [Timeout(5_000)]
    public async Task AnAnswerLongerThanAPipeTakesAtOnce_GoesInWritesItTakes()
    {
        using var ends = await Ends.ConnectAsync(output => new Narrow(output, most: 1024 * 1024));
        ends.Serving.Handle<int, string>("column", rows => new string('1', rows));
        ends.Start();

        var answer = await OnAThreadOfItsOwn(() => ends.Calling.Call<int, string>("column", 4 * 1024 * 1024)).WaitAsync(Patience);

        Assert.AreEqual(4 * 1024 * 1024, answer.Length);
    }

    // a call is woken by the system, with no thread-pool thread in between: one whose answer is longer than the pipe holds completes while every pool thread
    // is blocked and the pool may add none. The ends start first, since a listening end accepts its connection on the pool. The pool's queue is first in,
    // first out, and more work items that block are queued than the pool has threads or may add: while they block, the queue never reaches what comes
    // after them. The work item queued last, where a completion of the pool would be queued, is checked once the call completes: it has not run, so no
    // pool thread ran anything after the blocking ones. Nothing waits for it. Every work item is released, and the pool's limits restored, however the
    // test ends.
    [TestMethod]
    [TestCategory("Slow")]
    public async Task AnAnswerLongerThanThePipeHolds_CompletesWhileThePoolIsStarved()
    {
        using var ends = await Ends.ConnectAsync();
        ends.Serving.Handle<int, string>("column", rows => new string('1', rows));
        ends.Start();

        ThreadPool.GetMinThreads(out var minWorkers, out var minIo);
        ThreadPool.GetMaxThreads(out var maxWorkers, out var maxIo);
        // not disposed: the work items read them after the test returns.
        var release = new ManualResetEventSlim();
        var ranAfter = new ManualResetEventSlim();
        Task<string> call;
        bool answered;
        try
        {
            Assert.IsTrue(ThreadPool.SetMinThreads(1, minIo));
            Assert.IsTrue(ThreadPool.SetMaxThreads(Environment.ProcessorCount, maxIo));
            for (var blocked = ThreadPool.ThreadCount + Environment.ProcessorCount + 1; blocked > 0; blocked--)
            {
                _ = ThreadPool.UnsafeQueueUserWorkItem(_ => release.Wait(), null);
            }

            _ = ThreadPool.UnsafeQueueUserWorkItem(_ => ranAfter.Set(), null);
            call = OnAThreadOfItsOwn(() => ends.Calling.Call<int, string>("column", 4 * 1024 * 1024));
            answered = call.Wait(Patience);
            Assert.IsFalse(ranAfter.IsSet, "the pool was starved while the call was made");
        }
        finally
        {
            release.Set();
            _ = ThreadPool.SetMaxThreads(maxWorkers, maxIo);
            _ = ThreadPool.SetMinThreads(minWorkers, minIo);
        }

        Assert.IsTrue(answered, "the call completed while the pool was starved");
        Assert.AreEqual(4 * 1024 * 1024, (await call.WaitAsync(Patience)).Length);
    }

    // a frame that a failed write cut short leaves the other end waiting for the rest of it: the end that failed to write it closes the pipe, and the call
    // that waits for the answer fails.
    [TestMethod]
    [Timeout(5_000)]
    public async Task AnAnswerCutShort_FailsTheCall_AndClosesBothEnds()
    {
        using var ends = await Ends.ConnectAsync(output => new Narrow(output, most: int.MaxValue, breaksAfter: 1000));
        ends.Serving.Handle<int, string>("column", rows => new string('1', rows));
        ends.Start();

        var call = OnAThreadOfItsOwn(() => ends.Calling.Call<int, string>("column", 4000));

        await Assert.ThrowsExactlyAsync<CallChannelException>(() => call.WaitAsync(Patience));
        await ends.Serving.Closed.WaitAsync(Patience);
        await ends.Calling.Closed.WaitAsync(Patience);
    }

    // the obsolete one-stream constructor: over a duplex pipe opened for asynchronous I/O, as its users open it, a call is answered
    // and closing one end closes the other.
    [TestMethod]
    [Timeout(5_000)]
    public async Task OverOneDuplexPipe_ACallIsAnswered_AndClosingOneEndClosesTheOther()
    {
        var name = "rdc-duplex-" + Guid.NewGuid().ToString("N")[..12];
        var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var accepted = server.WaitForConnectionAsync();
        await client.ConnectAsync((int)Patience.TotalMilliseconds);
        await accepted.WaitAsync(Patience);
#pragma warning disable CS0618 // the obsolete constructor is what this test is about
        using var serving = new CallChannel(server);
        using var calling = new CallChannel(client);
#pragma warning restore CS0618
        serving.Handle<int, int>("square", value => value * value);
        serving.Start();
        calling.Start();

        Assert.AreEqual(9, await OnAThreadOfItsOwn(() => calling.Call<int, int>("square", 3)).WaitAsync(Patience));

        calling.Dispose();
        await serving.Closed.WaitAsync(Patience);
    }

    // both ends write at once: each write goes to a pipe of its own, which the other end's reader drains, so neither waits on the other.
    [TestMethod]
    [Timeout(5_000)]
    public async Task CallsBothWaysAtOnce_EachGetTheirOwnAnswer()
    {
        using var ends = await Ends.ConnectAsync();
        ends.Serving.Handle<int, int>("square", value => value * value);
        ends.Calling.Handle<int, int>("negate", value => -value);
        ends.Start();

        var calls = Enumerable.Range(1, 20).Select(value => OnAThreadOfItsOwn(() => ends.Calling.Call<int, int>("square", value)))
            .Concat(Enumerable.Range(1, 20).Select(value => OnAThreadOfItsOwn(() => ends.Serving.Call<int, int>("negate", value))));
        var answers = await Task.WhenAll(calls).WaitAsync(Patience);

        CollectionAssert.AreEqual(
            Enumerable.Range(1, 20).Select(value => value * value).Concat(Enumerable.Range(1, 20).Select(value => -value)).ToArray(), answers);
    }

    // an end that closes while its reader waits: the output closes first, which tells the other end there is no more, and that end closes too.
    [TestMethod]
    [Timeout(5_000)]
    public async Task ClosingAnEndWhileItsReaderWaits_ClosesTheOtherEnd()
    {
        using var ends = await Ends.ConnectAsync();
        ends.Serving.Handle<int, int>("square", value => value * value);
        ends.Start();
        Assert.AreEqual(9, await OnAThreadOfItsOwn(() => ends.Calling.Call<int, int>("square", 3)).WaitAsync(Patience), "both ends read before one closes");

        await OnAThreadOfItsOwn(() =>
        {
            ends.Calling.Dispose();
            return true;
        }).WaitAsync(Patience);

        await ends.Calling.Closed.WaitAsync(Patience);
        await ends.Serving.Closed.WaitAsync(Patience);
    }

    // the other end is connected but hung: it never writes, and never closes. A read of a pipe opened for synchronous I/O does not end when the pipe is
    // disposed - the channel ends it when it closes, rather than leave its thread blocked until the other end goes.
    [TestMethod]
    [Timeout(5_000)]
    public async Task ClosingAgainstAnEndThatNeverWrites_EndsTheReadThatWaits()
    {
        using var ends = await Ends.ConnectAsync();
        ends.Calling.Start();
        Assert.IsTrue(SpinWait.SpinUntil(() => ends.Calling.IsReading, Patience), "the channel waits in a read of its input");

        ends.Calling.Dispose();

        await ends.Calling.Stopped.WaitAsync(Patience);
        Assert.IsFalse(ends.Calling.IsReading);
    }

    // the other end is connected but hung: it never reads, and never closes. A call whose frame is more than the pipe takes waits in its write, and the
    // channel ends the write when it closes: the call fails, rather than wait until the other end goes.
    [TestMethod]
    [Timeout(5_000)]
    public async Task ClosingAgainstAnEndThatNeverReads_EndsTheWriteThatWaits_AndFailsItsCall()
    {
        using var ends = await Ends.ConnectAsync();
        ends.Calling.Start();
        var call = OnAThreadOfItsOwn(() => ends.Calling.Call<string, int>("count", new string('1', 1024 * 1024)));
        Assert.IsTrue(SpinWait.SpinUntil(() => ends.Calling.IsWriting, Patience), "the call waits in a write of its output");

        ends.Calling.Dispose();

        await Assert.ThrowsExactlyAsync<CallChannelException>(() => call.WaitAsync(Patience));
        await ends.Calling.Stopped.WaitAsync(Patience);
        Assert.IsFalse(ends.Calling.IsWriting);
    }
}
