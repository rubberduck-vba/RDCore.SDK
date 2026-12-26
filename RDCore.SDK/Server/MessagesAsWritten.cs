using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.JsonRpc.Server;
using OmniSharp.Extensions.LanguageServer.Client;
using OmniSharp.Extensions.LanguageServer.Server;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Pipelines;
using System.Text;

namespace RDCore.SDK.Server;

/// <summary>
/// The messages of one connection, read so that every string is the one the peer wrote, and handed to OmniSharp's <see cref="IReceiver"/> in place of what
/// OmniSharp read.
/// </summary>
/// <remarks>
/// <para>
/// OmniSharp 0.19.9 parses each message with a JSON reader of its own, which nothing registered replaces. That reader takes a string that looks like an
/// ISO 8601 date and time (<c>2026-01-31T00:00:00</c>), or <c>/Date(...)/</c>, for a date, and a handler is given the text of that date in another format, with
/// its offset, <c>Z</c> or fraction of a second lost.
/// </para>
/// <para>
/// The stream of <see cref="Read"/> parses each message itself, keeps it under a number, and passes on a message that holds only that number:
/// <c>[1]</c>. OmniSharp parses that one, and the connection's receiver takes the message it stands for (<see cref="Take"/>). A message that is an array with
/// something in it is replaced as well, so an array of one number that a peer sends is not mistaken for one of these.
/// </para>
/// <para>
/// A stream without its receiver gives OmniSharp nothing but numbers: a connection is given both by <see cref="MessagesAsWrittenOptions"/>.
/// </para>
/// </remarks>
internal sealed class MessagesAsWritten
{
    // written by the loop that reads the stream, and taken from by the loop that parses what it passes on.
    private readonly ConcurrentDictionary<long, JToken> _messages = new();
    private long _last;

    /// <summary>
    /// The messages of <paramref name="input"/>, each replaced by the number it is kept under.
    /// </summary>
    /// <remarks>
    /// What OmniSharp answers with an error whatever it holds (text that is not JSON, <c>[]</c>, a value that is neither an object nor an array) is passed on
    /// as it is. So is everything from a header that cannot be read (no valid <c>Content-Length</c>, or no end after 4096 bytes). What there is of a message
    /// when the input ends is left out: OmniSharp's loop goes on reading an input that ended for as long as it has something left to parse. The stream is
    /// read asynchronously, by one reader. Disposed, it disposes <paramref name="input"/>.
    /// </remarks>
    /// <param name="input">The stream the peer's messages arrive on.</param>
    /// <returns>The stream OmniSharp reads.</returns>
    public Stream Read(Stream input) => new StandIns(input, this);

    /// <summary>
    /// The message that <paramref name="received"/> stands for, which is no longer kept.
    /// </summary>
    /// <param name="received">What OmniSharp read.</param>
    /// <returns>The message; <paramref name="received"/> itself when it stands for none.</returns>
    public JToken Take(JToken received)
        => received is JArray { Count: 1 } array && array[0] is JValue { Value: long number } && _messages.TryRemove(number, out var message) ? message : received;

    // the message to pass on in place of the one whose body this is; null when the body is passed on as it is.
    private byte[]? StandInFor(byte[] buffer, int offset, int length)
    {
        JToken message;
        try
        {
            // as OmniSharp reads it, the dates aside.
            using var text = new StreamReader(new MemoryStream(buffer, offset, length));
            using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None };
            message = JToken.Load(reader);
        }
        catch (Exception)
        {
            // OmniSharp fails to read it as well, and answers so.
            return null;
        }

        if (message is not (JObject or JArray { Count: > 0 }))
        {
            return null;
        }

        var number = ++_last;
        _messages[number] = message;
        var body = string.Create(CultureInfo.InvariantCulture, $"[{number}]");
        return Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"Content-Length: {body.Length}\r\n\r\n{body}"));
    }

    private sealed class StandIns(Stream inner, MessagesAsWritten messages) : Stream
    {
        private const int BufferSize = 4096;

        // no header is longer: what is read is not the header of a message.
        private const int LongestHeader = 4096;

        // a buffer that a longer message made is not kept once it is read.
        private const int LargestKeptBuffer = 65536;

        // what was read and not passed on: from _start to _end.
        private byte[] _received = new byte[BufferSize];
        private int _start;
        private int _end;

        // the message at _start, once its header is read: where its body starts, after _start, and how long it is. -1 until then.
        private int _header = -1;
        private int _body;

        // what is ready to be passed on.
        private ReadOnlyMemory<byte> _ready;

        // the input is passed on unchanged from here: a header could not be read.
        private bool _unchanged;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (buffer.IsEmpty)
            {
                return 0;
            }

            // a read that fails or is cancelled leaves what was received as it was: the next one goes on from there.
            while (_ready.IsEmpty)
            {
                if (_unchanged)
                {
                    return await inner.ReadAsync(buffer, cancellationToken);
                }

                if (TryReadMessage())
                {
                    continue;
                }

                MakeRoom();
                var read = await inner.ReadAsync(_received.AsMemory(_end), cancellationToken);
                if (read == 0)
                {
                    return 0;
                }

                _end += read;
            }

            var count = Math.Min(buffer.Length, _ready.Length);
            _ready[..count].CopyTo(buffer);
            _ready = _ready[count..];
            return count;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        // makes the message at _start ready, if it is there whole.
        private bool TryReadMessage()
        {
            var received = _received.AsSpan(_start, _end - _start);
            if (_header < 0)
            {
                var end = received.IndexOf("\r\n\r\n"u8);
                if (end < 0 && received.Length <= LongestHeader)
                {
                    return false;
                }

                if (end < 0 || !TryReadLength(received[..end], out _body))
                {
                    PassOnTheRest();
                    return true;
                }

                _header = end + 4;
            }

            if (received.Length - _header < _body)
            {
                return false;
            }

            var length = _header + _body;
            _ready = messages.StandInFor(_received, _start + _header, _body) ?? _received.AsMemory(_start, length);
            _start += length;
            _header = -1;
            return true;
        }

        private void PassOnTheRest()
        {
            _ready = _received.AsMemory(_start, _end - _start);
            _start = _end;
            _unchanged = true;
        }

        // nothing is ready here: no part of the buffer is still to be passed on but what was received of the next message.
        private void MakeRoom()
        {
            var kept = _end - _start;
            var needed = _header < 0 ? kept + 1 : _header + (long)_body;
            if (kept == 0 && _received.Length > LargestKeptBuffer)
            {
                _received = new byte[BufferSize];
                _start = _end = 0;
            }
            else if (needed > _received.Length && kept > _received.Length / 2)
            {
                // it grows with what arrives, and not by what a header says will.
                var larger = new byte[(int)Math.Min(Math.Max(needed, BufferSize), Math.Min(_received.Length * 2L, Array.MaxLength))];
                _received.AsSpan(_start, kept).CopyTo(larger);
                _received = larger;
                (_start, _end) = (0, kept);
            }
            else if (_start > 0)
            {
                _received.AsSpan(_start, kept).CopyTo(_received);
                (_start, _end) = (0, kept);
            }
        }

        private static bool TryReadLength(ReadOnlySpan<byte> header, out int length)
        {
            foreach (var line in Encoding.ASCII.GetString(header).Split("\r\n"))
            {
                var colon = line.IndexOf(':', StringComparison.Ordinal);
                if (colon > 0 && line.AsSpan(0, colon).Trim().Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                {
                    return int.TryParse(line.AsSpan(colon + 1).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out length);
                }
            }

            length = 0;
            return false;
        }

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

/// <summary>
/// Gives a language server or a language client an input whose strings its handlers get as the peer wrote them: the stream of <see cref="MessagesAsWritten"/>,
/// and the receiver that goes with it.
/// </summary>
internal static class MessagesAsWrittenOptions
{
    /// <summary>
    /// Has the server read <paramref name="input"/>, with the receiver of an RDCore server (<see cref="ServerRequestScheduling.WithLifecycleReceiver"/>).
    /// </summary>
    /// <remarks>
    /// OmniSharp's own receiver stays the output filter: it is never told that the server is initialized, and what the server sends waits until the server has
    /// started.
    /// </remarks>
    /// <param name="options">The server's options.</param>
    /// <param name="input">The stream the client's messages arrive on.</param>
    /// <param name="opened">Completes once the server's connection is open (<see cref="ServerInput(PipeReader, Task?)"/>).</param>
    /// <returns>The same options.</returns>
    public static LanguageServerOptions WithInputAsWritten(this LanguageServerOptions options, Stream input, Task? opened = null)
    {
        var messages = new MessagesAsWritten();
        options.Services.AddSingleton(messages);
        return options.WithLifecycleReceiver().WithInput(new ServerInput(PipeReader.Create(messages.Read(input)), opened));
    }

    /// <summary>
    /// Has the client read <paramref name="input"/>.
    /// </summary>
    /// <remarks>
    /// Call this once everything else is configured. OmniSharp makes its receiver the client's output filter only when none is registered
    /// (<see cref="Client.ClientAnswers.WithErrorAnswersDuringInitialize"/> registers one), and this does the same.
    /// </remarks>
    /// <param name="options">The client's options.</param>
    /// <param name="input">The stream the server's messages arrive on.</param>
    /// <returns>The same options.</returns>
    public static LanguageClientOptions WithInputAsWritten(this LanguageClientOptions options, Stream input)
    {
        var messages = new MessagesAsWritten();
        options.Services
            .AddSingleton(messages)
            .AddSingleton<ClientReceiver>()
            .AddSingleton<IReceiver>(services => services.GetRequiredService<ClientReceiver>())
            // the same object: the filter lets messages out once the receiver is told that the client is initialized.
            .TryAddSingleton<IOutputFilter>(services => services.GetRequiredService<ClientReceiver>());
        return options.WithInput(PipeReader.Create(messages.Read(input)));
    }

    private sealed class ClientReceiver(ILogger<LspClientReceiver> logger, MessagesAsWritten messages) : LspClientReceiver(logger)
    {
        public override (IEnumerable<Renor> results, bool hasResponse) GetRequests(JToken container) => base.GetRequests(messages.Take(container));
    }
}
