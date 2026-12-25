using Newtonsoft.Json.Linq;
using System.Globalization;
using System.IO.Pipelines;
using System.Text;

namespace RDCore.Tests.Server;

/// <summary>
/// The messages of a JSON-RPC connection as they are on the wire, for a test that says what each one holds.
/// </summary>
internal static class RawMessages
{
    public static async Task SendAsync(PipeWriter writer, string body, CancellationToken token)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        _ = await writer.WriteAsync(Encoding.ASCII.GetBytes($"Content-Length: {bytes.Length}\r\n\r\n"), token);
        _ = await writer.WriteAsync(bytes, token);
    }

    public static async Task<JObject> ReceiveAsync(Stream received, CancellationToken token)
    {
        var header = new StringBuilder();
        var one = new byte[1];
        while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            await received.ReadExactlyAsync(one, token);
            header.Append((char)one[0]);
        }

        var body = new byte[int.Parse(header.ToString()["Content-Length: ".Length..].Trim(), CultureInfo.InvariantCulture)];
        await received.ReadExactlyAsync(body, token);
        return JObject.Parse(Encoding.UTF8.GetString(body));
    }
}
