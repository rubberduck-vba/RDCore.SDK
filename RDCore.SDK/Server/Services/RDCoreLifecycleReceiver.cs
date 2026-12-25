using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.JsonRpc.Server;
using OmniSharp.Extensions.JsonRpc.Server.Messages;
using OmniSharp.Extensions.LanguageServer.Protocol;

namespace RDCore.SDK.Server.Services;

/// <summary>
/// A pre-<c>Initialize</c> gate for incoming JSON-RPC messages that, unlike <c>OmniSharp</c>'s own
/// internal <c>LspServerReceiver</c>, lets a bare <c>Exit</c> notification through.
/// </summary>
/// <remarks>
/// <a href="https://microsoft.github.io/language-server-protocol/specifications/lsp/3.17/specification/#initialize">Server lifecycle § Initialize Request</a>
/// carves out an explicit exception: until <c>Initialize</c> completes, the server must reject any
/// other request with a <c>ServerNotInitialized</c> (<c>-32002</c>) error and silently drop any other
/// notification — <strong>except</strong> <c>Exit</c>, which lets a client that changes its mind before
/// ever initializing still terminate the server. <c>OmniSharp</c>'s own receiver does not implement
/// that exception: it drops a pre-<c>Initialize</c> <c>Exit</c> like any other notification, so
/// <see cref="Handlers.Lifecycle.ExitHandler"/> never runs, <see cref="States.IServerStateProvider.OnExit"/>
/// never fires, and the host's own wait on the process token
/// (<c>RDCoreServerApp.RunAsync</c>'s <c>serverExit.WaitAsync(...)</c>) hangs instead of exiting.
/// 👉 Registered ahead of <c>OmniSharp</c>'s own <c>IReceiver</c> via <c>LanguageServerOptions.Services</c>
/// (<see cref="ServerRequestScheduling.WithLifecycleReceiver"/>): the internal registration uses DryIoc's <c>Keep</c> semantics,
/// so an <see cref="IReceiver"/> registered before it wins over <c>OmniSharp</c>'s own.
/// <para>
/// Once the server is initialized, a request or a notification marked <see cref="HandledOnArrivalAttribute"/> is kept, and handled as it arrives
/// (<see cref="ArrivalRequests"/>): what is not returned here is never scheduled.
/// </para>
/// <para>
/// It also keeps the <c>locale</c> of the <c>initialize</c> request (<see cref="InitializeLocale"/>), which OmniSharp reads the request without.
/// </para>
/// <para>
/// On an input that replaces each message by a number (<see cref="MessagesAsWritten"/>), it takes the message first: all of the above is of the message itself.
/// </para>
/// <para>
/// The named parameters of a request or a notification are handed on as an object whose <c>ToString</c> is empty: OmniSharp writes them out as text for a logging
/// scope that no logger of the platform reads. Their values are the ones received, not copies.
/// </para>
/// </remarks>
/// <param name="logger">Logs each request the receiver rejects, and each notification it drops, before the server is initialized.</param>
/// <param name="arrivals">Handles the marked requests as they arrive; <see langword="null"/> when none are, and every request is scheduled.</param>
/// <param name="initializeLocale">Keeps the <c>locale</c> of the <c>initialize</c> request; <see langword="null"/> when it is not kept.</param>
/// <param name="messages">The messages the input replaced; <see langword="null"/> when OmniSharp reads the messages themselves.</param>
internal sealed class RDCoreLifecycleReceiver(ILogger<RDCoreLifecycleReceiver> logger, ArrivalRequests? arrivals = null, InitializeLocale? initializeLocale = null, MessagesAsWritten? messages = null) : Receiver
{
    public override (IEnumerable<Renor> results, bool hasResponse) GetRequests(JToken container)
    {
        container = messages?.Take(container) ?? container;
        if (_initialized)
        {
            var (received, responds) = base.GetRequests(container);
            return arrivals is null
                ? (received, responds)
                : (received.Where(renor => !(renor.IsRequest && arrivals.TryHandle(renor.Request!))
                    && !(renor.IsNotification && arrivals.TryHandle(renor.Notification!))).ToList(), responds);
        }

        var (parsed, hasResponse) = base.GetRequests(container);
        var allowed = new List<Renor>();

        foreach (var renor in parsed)
        {
            if (initializeLocale is not null && renor.IsRequest && renor.Request!.Method == GeneralNames.Initialize)
            {
                initializeLocale.Locale = LocaleOf(renor.Request.Params);
            }

            if (renor.IsResponse || renor.IsError
                || (renor.IsRequest && renor.Request!.Method == GeneralNames.Initialize)
                || (renor.IsNotification && (renor.Notification!.Method == GeneralNames.Initialized || renor.Notification!.Method == GeneralNames.Exit)))
            {
                allowed.Add(renor);
                continue;
            }

            if (renor.IsRequest)
            {
                logger.LogWarning("Rejecting request {Method} received before Initialize.", renor.Request!.Method);
                allowed.Add(new RpcError(renor.Request!.Id, renor.Request!.Method, new ErrorMessage(-32002, "Server Not Initialized")));
            }
            else if (renor.IsNotification)
            {
                logger.LogWarning("Dropping notification {Method} received before Initialize.", renor.Notification!.Method);
            }
        }

        return (allowed, hasResponse);
    }

    // OmniSharp 0.19.9 makes each Request and Notification here, and its router writes their parameters as text for a logging scope.
    protected override Renor GetRenor(JToken @object)
    {
        if (@object is JObject message && message["params"] is JObject parameters)
        {
            message["params"] = new UnloggedParameters(parameters);
        }

        return base.GetRenor(@object);
    }

    private static string? LocaleOf(JToken? parameters)
        => parameters is JObject named && named["locale"] is { Type: JTokenType.String } locale ? locale.Value<string>() : null;

    private sealed class UnloggedParameters : JObject
    {
        public UnloggedParameters(JObject parameters)
        {
            // moved, not copied: a property that still has a parent is cloned, with all it holds, when another object is given it.
            var properties = parameters.Properties().ToArray();
            parameters.RemoveAll();
            foreach (var property in properties)
            {
                Add(property);
            }
        }

        public override string ToString() => string.Empty;
    }
}
