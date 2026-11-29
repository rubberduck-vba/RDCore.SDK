using System.Reflection;

namespace RDCore.SDK.Extensibility;

/// <summary>
/// Declares a protocol of the extension's own that a client of the platform speaks through the language server: the requests and notifications the
/// extension serves under a method prefix, and the notifications it sends the client under it.
/// <c>[assembly: ProvidesClientRequests("rdcore/test/", Requests = ["rdcore/test/discover", "rdcore/test/run"], Notifications = ["rdcore/test/result"])]</c>.
/// </summary>
/// <remarks>
/// <para>
/// <c>rdc describe-ext</c> writes the declaration into the extension's manifest (<see cref="ExtensionInfo.ClientRequests"/>), and the language server
/// registers each method it names when the platform is assembled. The protocol's records are the extension's: the language server reads none of them.
/// </para>
/// <list type="bullet">
/// <item>
/// A request of the client named in <see cref="Requests"/> is sent to the extension once the workspace is defined in the environment host and the extension
/// is connected, with its parameters as the client wrote them, and the extension's answer reaches the client as the extension wrote it. A refusal reaches
/// the client with the extension's code and message; a library may give a standard JSON-RPC code a message of its own. The client's
/// <c>$/cancelRequest</c> cancels the request the extension is sent. A request the extension has not answered when it exits is refused with
/// <c>RequestFailed</c> (<c>-32803</c>).
/// </item>
/// <item>
/// A notification of the client named in <see cref="ClientNotifications"/> is sent to the extension as the client wrote it.
/// </item>
/// <item>
/// A notification of the extension named in <see cref="Notifications"/> is sent to the client as the extension wrote it, in the order the extension sent
/// them. One the declaration does not name is not sent on. The relay does not order notifications against answers: a request whose answer comes after
/// notifications of its own says in the answer how many it sent, for the client to wait for them.
/// </item>
/// <item>
/// A method of no extension's declaration is answered <c>MethodNotFound</c> (<c>-32601</c>), which is how a client finds that the extension is not installed.
/// </item>
/// </list>
/// <para>
/// The prefix is the extension's own (<see cref="ClientRequestPrefixes.RefusalOf(string)"/>). An extension whose prefix is under or over one that another
/// extension of the platform declares is started without its protocol, and the language server logs why.
/// </para>
/// </remarks>
/// <param name="prefix">The prefix of every method of the protocol, ending with <c>/</c>: <c>rdcore/test/</c>.</param>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class ProvidesClientRequestsAttribute(string prefix) : Attribute
{
    /// <summary>
    /// The prefix of every method of the protocol, ending with <c>/</c>: <c>rdcore/test/</c>.
    /// </summary>
    public string Prefix { get; } = prefix;

    /// <summary>
    /// The full names of the requests a client sends the extension: <c>rdcore/test/run</c>.
    /// </summary>
    public string[] Requests { get; init; } = [];

    /// <summary>
    /// The full names of the notifications a client sends the extension.
    /// </summary>
    public string[] ClientNotifications { get; init; } = [];

    /// <summary>
    /// The full names of the notifications the extension sends a client: <c>rdcore/test/result</c>.
    /// </summary>
    public string[] Notifications { get; init; } = [];
}

/// <summary>
/// A protocol of an extension's own, as its manifest describes it (<see cref="ExtensionInfo.ClientRequests"/>): the methods the language server relays
/// between a client and the extension (<see cref="ProvidesClientRequestsAttribute"/>).
/// </summary>
public sealed record class ExtensionClientRequests
{
    /// <summary>
    /// The prefix of every method of the protocol, ending with <c>/</c>: <c>rdcore/test/</c>.
    /// </summary>
    public string Prefix { get; init; } = string.Empty;

    /// <summary>
    /// The full names of the requests a client sends the extension.
    /// </summary>
    public string[] Requests { get; init; } = [];

    /// <summary>
    /// The full names of the notifications a client sends the extension.
    /// </summary>
    public string[] ClientNotifications { get; init; } = [];

    /// <summary>
    /// The full names of the notifications the extension sends a client.
    /// </summary>
    public string[] Notifications { get; init; } = [];

    /// <summary>
    /// Every method of the protocol: its requests, its client notifications and its notifications.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<string> Methods => Requests.Concat(ClientNotifications).Concat(Notifications);

    /// <summary>
    /// Why the language server does not relay the protocol, read as a manifest gives it: its prefix is not the extension's own to take
    /// (<see cref="ClientRequestPrefixes.RefusalOf(string)"/>), or it names a method twice, or a method that is not under its prefix.
    /// </summary>
    /// <returns>The reason, in English, for a log; <see langword="null"/> when the protocol can be relayed.</returns>
    public string? Refusal()
    {
        if (ClientRequestPrefixes.RefusalOf(Prefix) is { } refused)
        {
            return refused;
        }

        if (Methods.FirstOrDefault(method => !method.StartsWith(Prefix, StringComparison.Ordinal) || method.Length == Prefix.Length) is { } outside)
        {
            return $"The method '{outside}' is not under the prefix '{Prefix}'.";
        }

        return Methods.GroupBy(method => method, StringComparer.Ordinal).FirstOrDefault(named => named.Count() > 1) is { } twice
            ? $"The method '{twice.Key}' is named twice under the prefix '{Prefix}'."
            : null;
    }
}

/// <summary>
/// The prefixes of the methods of extensions' protocols (<see cref="ProvidesClientRequestsAttribute"/>): which an extension may take, and which are the
/// platform's own.
/// </summary>
public static class ClientRequestPrefixes
{
    /// <summary>
    /// The prefixes of the platform's own methods, which no extension's protocol may be under or over.
    /// </summary>
    public static IReadOnlyList<string> Reserved { get; } =
    [
        "rdcore/cli/", "rdcore/diagnostics/", "rdcore/external/", "rdcore/formatting/", "rdcore/host/", "rdcore/parser/", "rdcore/platform/",
        "rdcore/refactor/", "rdcore/run/", "rdcore/semantics/", "rdcore/session/", "rdcore/settings/", "rdcore/static/", "rdcore/tools/", "rdcore/workspace/",
    ];

    /// <summary>
    /// Whether two prefixes overlap: one is the other, or is under it, so that a method under one could be under the other.
    /// </summary>
    /// <param name="prefix">A prefix.</param>
    /// <param name="other">Another prefix.</param>
    /// <returns><see langword="true"/> when a method could be under both.</returns>
    public static bool Overlap(string prefix, string other)
        => prefix.StartsWith(other, StringComparison.Ordinal) || other.StartsWith(prefix, StringComparison.Ordinal);

    /// <summary>
    /// Why a prefix is not one an extension may take: it does not start with <c>rdcore/</c>, does not end with <c>/</c>, has no segment of its own after
    /// <c>rdcore/</c>, or overlaps one of the platform's own (<see cref="Reserved"/>).
    /// </summary>
    /// <param name="prefix">The prefix an extension declares.</param>
    /// <returns>The reason, in English; <see langword="null"/> for a prefix an extension may take.</returns>
    public static string? RefusalOf(string prefix)
    {
        const string Root = "rdcore/";
        if (!prefix.StartsWith(Root, StringComparison.Ordinal) || !prefix.EndsWith('/') || prefix.Length <= Root.Length
            || prefix[Root.Length..^1].Split('/').Any(string.IsNullOrEmpty))
        {
            return $"The prefix '{prefix}' is not of the form 'rdcore/<name>/'.";
        }

        return Reserved.FirstOrDefault(reserved => Overlap(prefix, reserved)) is { } platforms
            ? $"The prefix '{prefix}' overlaps the platform's own '{platforms}'."
            : null;
    }
}

/// <summary>
/// The protocols an extension's assembly declares (<see cref="ProvidesClientRequestsAttribute"/>).
/// </summary>
public static class ProvidedClientRequests
{
    /// <summary>
    /// The protocols <paramref name="assembly"/> declares, as its manifest describes them.
    /// </summary>
    /// <param name="assembly">The extension's assembly.</param>
    /// <returns>The protocols, in the order they are declared.</returns>
    /// <exception cref="InvalidOperationException">
    /// A protocol's prefix is not one an extension may take, a method is not under its prefix or is named twice, or two of the assembly's prefixes overlap.
    /// </exception>
    public static IReadOnlyList<ExtensionClientRequests> Reflect(Assembly assembly)
    {
        var protocols = new List<ExtensionClientRequests>();
        foreach (var declared in assembly.GetCustomAttributes<ProvidesClientRequestsAttribute>())
        {
            var protocol = new ExtensionClientRequests
            {
                Prefix = declared.Prefix,
                Requests = declared.Requests,
                ClientNotifications = declared.ClientNotifications,
                Notifications = declared.Notifications,
            };
            if (protocol.Refusal() is { } refused)
            {
                throw new InvalidOperationException(refused);
            }

            if (protocols.FirstOrDefault(other => ClientRequestPrefixes.Overlap(other.Prefix, protocol.Prefix)) is { } overlapped)
            {
                throw new InvalidOperationException($"The prefixes '{overlapped.Prefix}' and '{protocol.Prefix}' overlap.");
            }

            protocols.Add(protocol);
        }

        return protocols;
    }
}
