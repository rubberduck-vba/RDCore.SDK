using Newtonsoft.Json.Linq;
using OmniSharp.Extensions.JsonRpc;
using System.Text.Json;

namespace RDCore.SDK.Platform;

/// <summary>
/// Messages of the platform's protocol whose parameters are JSON as written (<see cref="JsonElement"/>), carried by OmniSharp, whose own serializer
/// does not read or write them.
/// </summary>
/// <remarks>
/// A string that looks like an ISO 8601 date and time is written as it is, and may not be read as it was: see the remarks of
/// <see cref="Client.Connection.OmniSharpPlatformChannel"/>.
/// </remarks>
public static class OmniSharpJson
{
    /// <summary>
    /// Sends the peer of <paramref name="router"/> a notification, its parameters as they are written.
    /// </summary>
    /// <param name="router">The connection the notification is sent on: a language server's to its client, or a language client's to its server.</param>
    /// <param name="method">The notification's method.</param>
    /// <param name="parameters">Its parameters; <see langword="null"/> for a notification that has none.</param>
    public static void SendJsonNotification(this IResponseRouter router, string method, JsonElement? parameters)
    {
        if (parameters is { } json)
        {
            router.SendNotification(method, ToToken(json));
        }
        else
        {
            router.SendNotification(method);
        }
    }

    internal static JToken ToToken(JsonElement json)
    {
        // read as written: a string that looks like a date stays the string it is, on the way out (the way in is the serializer's, see the remarks).
        using var reader = new Newtonsoft.Json.JsonTextReader(new StringReader(json.GetRawText()))
        {
            DateParseHandling = Newtonsoft.Json.DateParseHandling.None,
        };
        return JToken.ReadFrom(reader);
    }

    internal static JsonElement? ToElement(JToken? token)
        => token is null || token.Type is JTokenType.Null or JTokenType.Undefined
            ? null
            : JsonSerializer.Deserialize<JsonElement>(token.ToString(Newtonsoft.Json.Formatting.None));
}
