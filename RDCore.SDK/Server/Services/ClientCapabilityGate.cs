using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.JsonRpc.Server;
using RDCore.SDK.Client;
using System.Globalization;

namespace RDCore.SDK.Server.Services;

/// <summary>
/// Refuses a request of an optional, client-driven request family to a client that did not advertise the capability the family belongs to.
/// </summary>
public static class ClientCapabilityGate
{
    /// <summary>
    /// Refuses the request unless the connected client advertised a language-server capability in the platform handshake.
    /// </summary>
    /// <remarks>
    /// The refusal is LSP's <c>RequestFailed</c> (-32803), whose message reaches the client as it is: it names the capability, in the language of the
    /// client's user interface. JSON-RPC's <c>InvalidRequest</c> (-32600) would say the message itself is malformed, and a client answers that code with
    /// a fixed text of its own, which loses the reason.
    /// </remarks>
    /// <typeparam name="TCapability">The capability, whose type name is the one the refusal names.</typeparam>
    /// <param name="clientCapabilities">What the connected client asked this server for.</param>
    /// <param name="capability">Selects the capability from the language-server group, e.g. <c>group =&gt; group.SessionStatus</c>.</param>
    /// <exception cref="RpcErrorException">The client did not advertise the capability: <c>RequestFailed</c>, with the capability's name.</exception>
    public static void Require<TCapability>(this IPlatformClientCapabilitiesService clientCapabilities,
        Func<LanguageServerCapabilities, TCapability> capability)
        where TCapability : CorePlatformClientCapability
    {
        ArgumentNullException.ThrowIfNull(clientCapabilities);
        if (!clientCapabilities.Expects(capability))
        {
            throw new RpcErrorException(ErrorCodes.RequestFailed, error: null!,
                string.Format(CultureInfo.CurrentUICulture, Exceptions.ClientCapability_NotAdvertised, typeof(TCapability).Name));
        }
    }
}
