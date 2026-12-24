using Newtonsoft.Json.Linq;
using RDCore.SDK.Server;
using System.IO.Pipelines;
using System.Text;

namespace RDCore.Tests.Server;

/// <summary>
/// The stream that reads a connection's messages in OmniSharp's place (<see cref="MessagesAsWritten"/>): what it passes on, however the messages arrive, and
/// the message that each number it passes on stands for.
/// </summary>
[TestClass]
public sealed class MessagesAsWrittenTests
{
    private const string Dated = """{"jsonrpc":"2.0","method":"m","params":{"text":"2026-01-31T00:00:00+02:00"}}""";
    private const string Accented = """{"jsonrpc":"2.0","method":"é","params":["日本語 – 🐤"]}""";

    private static string Message(string body, string header = "Content-Length: ") => $"{header}{Encoding.UTF8.GetByteCount(body)}\r\n\r\n{body}";

    // everything the stream passes on, read to its end, of an input that arrives in these pieces.
    private static async Task<string> PassedOnAsync(MessagesAsWritten messages, params byte[][] pieces)
    {
        using var input = messages.Read(new Pieces(pieces));
        using var passedOn = new MemoryStream();
        await input.CopyToAsync(passedOn);
        return Encoding.UTF8.GetString(passedOn.ToArray());
    }

    private static Task<string> PassedOnAsync(MessagesAsWritten messages, string sent) => PassedOnAsync(messages, Encoding.UTF8.GetBytes(sent));

    // what the receiver takes for each message passed on, as the receiver is given it: parsed by OmniSharp's reader.
    private static List<JToken> Taken(MessagesAsWritten messages, string passedOn)
        => [.. passedOn.Split("Content-Length: ", StringSplitOptions.RemoveEmptyEntries)
            .Select(message => message.Split("\r\n\r\n", 2))
            .Select(message =>
            {
                Assert.AreEqual(message[0], Encoding.UTF8.GetByteCount(message[1]).ToString(), "the length of what is passed on");
                return messages.Take(JToken.Parse(message[1]));
            })];

    private static string Text(JToken token) => token.ToString(Newtonsoft.Json.Formatting.None);

    [TestMethod]
    public async Task Messages_AreTakenAsTheyWereWritten_WhereverTheInputIsSplit()
    {
        var sent = Encoding.UTF8.GetBytes(Message(Dated) + Message(Accented));

        for (var split = 0; split <= sent.Length; split++)
        {
            var messages = new MessagesAsWritten();
            byte[][] pieces = split == 0 ? [.. sent.Select(one => new[] { one })] : [sent[..split], sent[split..]];
            var taken = Taken(messages, await PassedOnAsync(messages, pieces));

            CollectionAssert.AreEqual(new[] { Dated, Accented }, taken.Select(Text).ToArray(), split == 0 ? "a byte at a time" : $"split at {split}");
            Assert.AreEqual(JTokenType.String, taken[0]["params"]!["text"]!.Type);
        }
    }

    // longer than any buffer on the way, and followed by another message.
    [TestMethod]
    public async Task ALongMessage_IsTakenWhole_AndSoIsTheOneAfterIt()
    {
        var messages = new MessagesAsWritten();
        var body = $$"""{"jsonrpc":"2.0","method":"m","params":["{{new string('é', 100_000)}}"]}""";

        var taken = Taken(messages, await PassedOnAsync(messages, Message(body) + Message(Dated)));

        Assert.HasCount(2, taken);
        Assert.IsTrue(body == Text(taken[0]), "the long message, as it was written");
        Assert.AreEqual(Dated, Text(taken[1]));
    }

    [TestMethod]
    public async Task ABatch_IsTakenAsOneMessage()
    {
        var messages = new MessagesAsWritten();

        var taken = Taken(messages, await PassedOnAsync(messages, Message($"[{Dated},{Accented}]")));

        Assert.AreEqual($"[{Dated},{Accented}]", Text(taken.Single()));
    }

    // OmniSharp answers each of these with an error.
    [TestMethod]
    [DataRow("[]")]
    [DataRow("5")]
    [DataRow("\"2026-01-31T00:00:00\"")]
    [DataRow("{\"jsonrpc\":")]
    [DataRow("not JSON")]
    [DataRow("")]
    public async Task WhatIsNoMessage_IsPassedOnUnchanged_AndTheNextMessageIsRead(string body)
    {
        var messages = new MessagesAsWritten();

        var passedOn = await PassedOnAsync(messages, Message(body) + Message(Dated));

        Assert.StartsWith(Message(body), passedOn);
        Assert.AreEqual(Dated, Text(Taken(messages, passedOn[Message(body).Length..]).Single()));
    }

    [TestMethod]
    [DataRow("content-length: ", DisplayName = "a header in another case")]
    [DataRow("Content-Type: application/vscode-jsonrpc; charset=utf-8\r\nContent-Length:", DisplayName = "after another header")]
    public async Task AHeader_IsReadHoweverItIsWritten(string header)
    {
        var messages = new MessagesAsWritten();

        Assert.AreEqual(Dated, Text(Taken(messages, await PassedOnAsync(messages, Message(Dated, header))).Single()));
    }

    [TestMethod]
    [DataRow("Content-Length: 80\r\n", DisplayName = "in a header")]
    [DataRow("Content-Length: 80\r\n\r\n{\"jsonrpc\":", DisplayName = "in a body")]
    public async Task AnInputThatEndsInAMessage_PassesOnWhatThereIsOfIt(string rest)
    {
        var messages = new MessagesAsWritten();

        var passedOn = await PassedOnAsync(messages, Message(Dated) + rest);

        Assert.EndsWith(rest, passedOn);
        Assert.AreEqual(Dated, Text(Taken(messages, passedOn[..^rest.Length]).Single()));
    }

    [TestMethod]
    [DataRow("Content-Type: text\r\n\r\n", DisplayName = "no length")]
    [DataRow("Content-Length: -1\r\n\r\n", DisplayName = "a negative length")]
    [DataRow("Content-Length: ten\r\n\r\n", DisplayName = "a length that is not a number")]
    [DataRow(null, DisplayName = "a header that does not end")]
    public async Task FromAHeaderThatCannotBeRead_EverythingIsPassedOnUnchanged(string? header)
    {
        var messages = new MessagesAsWritten();
        var rest = (header ?? new string('x', 10_000)) + Message(Dated);

        var passedOn = await PassedOnAsync(messages, Message(Accented) + rest);

        Assert.EndsWith(rest, passedOn);
        Assert.AreEqual(Accented, Text(Taken(messages, passedOn[..^rest.Length]).Single()));
    }

    // the first message is still kept when the peer's array arrives: the array is not taken for the number of it.
    [TestMethod]
    public async Task APeersOwnArrayOfANumber_IsTheMessageThatIsTaken()
    {
        var messages = new MessagesAsWritten();

        var taken = Taken(messages, await PassedOnAsync(messages, Message(Dated) + Message("[1]") + Message(Accented)));

        CollectionAssert.AreEqual(new[] { Dated, "[1]", Accented }, taken.Select(Text).ToArray());
    }

    [TestMethod]
    public async Task AMessageThatWasTaken_IsNotKept()
    {
        var messages = new MessagesAsWritten();
        var passedOn = await PassedOnAsync(messages, Message(Dated));
        Assert.AreEqual(Dated, Text(Taken(messages, passedOn).Single()));

        var standIn = JToken.Parse(passedOn.Split("\r\n\r\n")[1]);

        Assert.AreSame(standIn, messages.Take(standIn));
    }

    // a read is cancelled with half of a message received: the read after it has the message whole.
    [TestMethod]
    public async Task ACancelledRead_LosesNothingOfTheMessage()
    {
        var messages = new MessagesAsWritten();
        var pipe = new Pipe();
        using var input = messages.Read(pipe.Reader.AsStream());
        var sent = Encoding.UTF8.GetBytes(Message(Dated));
        var buffer = new byte[256];
        using var stopping = new CancellationTokenSource();

        await pipe.Writer.WriteAsync(sent.AsMemory(0, 40));
        var reading = input.ReadAsync(buffer, stopping.Token).AsTask();
        await stopping.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => reading);
        await pipe.Writer.WriteAsync(sent.AsMemory(40));

        var read = await input.ReadAsync(buffer);
        Assert.AreEqual(Dated, Text(Taken(messages, Encoding.UTF8.GetString(buffer, 0, read)).Single()));
    }

    [TestMethod]
    public void Disposed_ItDisposesTheStreamItReads()
    {
        var input = new MemoryStream();

        new MessagesAsWritten().Read(input).Dispose();

        Assert.IsFalse(input.CanRead);
    }

    // an input that arrives in pieces: a read gives one piece at most.
    private sealed class Pieces(byte[][] pieces) : MemoryStream
    {
        private int _piece;
        private int _read;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            while (_piece < pieces.Length && _read == pieces[_piece].Length)
            {
                _piece++;
                _read = 0;
            }

            if (_piece == pieces.Length)
            {
                return new(0);
            }

            var count = Math.Min(buffer.Length, pieces[_piece].Length - _read);
            pieces[_piece].AsSpan(_read, count).CopyTo(buffer.Span);
            _read += count;
            return new(count);
        }
    }
}
