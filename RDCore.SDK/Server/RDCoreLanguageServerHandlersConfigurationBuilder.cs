using Newtonsoft.Json.Linq;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.LanguageServer.Server;
using RDCore.SDK.Platform;
using System.Text.Json;

namespace RDCore.SDK.Server;

/// <summary>
/// A <em>builder</em> that configures LSP handlers for this server app.
/// </summary>
public interface IRDCoreLSPHandlerConfigurationBuilder
{
    /// <summary>
    /// Configures a <strong>LSP 3.17</strong> (OmniSharp) <em>handler</em> for dependency injection in a <c>RDCore.SDK</c> application.
    /// </summary>
    /// <typeparam name="THandler">The specific concrete implementation type of <em>OmniSharp</em> LSP handler class to register.</typeparam>
    IRDCoreLSPHandlerConfigurationBuilder WithHandler<THandler>() where THandler : class, IJsonRpcHandler;

    /// <summary>
    /// Configures the handler of the requests of one method, which reads their parameters and writes its answer as JSON, as they are written
    /// (<see cref="OmniSharpJson"/>): what relays a protocol whose records the app does not have, such as an extension's own
    /// (<see cref="Extensibility.ProvidesClientRequestsAttribute"/>).
    /// </summary>
    /// <remarks>
    /// The requests are answered as they come, beside the app's other requests, and the token is cancelled when the peer cancels the request
    /// (<c>$/cancelRequest</c>). A handler refuses a request by throwing an <see cref="OmniSharp.Extensions.JsonRpc.Server.RpcErrorException"/>, whose
    /// code and message the peer is answered with.
    /// </remarks>
    /// <param name="method">The method of the requests.</param>
    /// <param name="handler">
    /// Answers a request: its parameters, as the peer wrote them; the answer, <see langword="null"/> for none. A request the peer sent without parameters
    /// arrives with an empty object.
    /// </param>
    /// <returns>The builder.</returns>
    IRDCoreLSPHandlerConfigurationBuilder WithJsonRequest(string method, Func<JsonElement?, CancellationToken, Task<JsonElement?>> handler);

    /// <summary>
    /// Configures the handler of the notifications of one method, which reads their parameters as JSON, as they are written (<see cref="OmniSharpJson"/>).
    /// </summary>
    /// <remarks>
    /// The notifications are handled one after the other, in the order the peer sent them.
    /// </remarks>
    /// <param name="method">The method of the notifications.</param>
    /// <param name="handler">Handles a notification: its parameters, as the peer wrote them.</param>
    /// <returns>The builder.</returns>
    IRDCoreLSPHandlerConfigurationBuilder WithJsonNotification(string method, Func<JsonElement?, CancellationToken, Task> handler);
}


/// <summary>
/// A <em>builder</em> that configures LSP handlers for this server app.
/// </summary>
/// <param name="Options">The LSP language server options.</param>
public class RDCoreLanguageServerHandlersConfigurationBuilder(LanguageServerOptions Options) : IRDCoreLSPHandlerConfigurationBuilder
{
    private LanguageServerOptions Options { get; } = Options;

    /// <summary>
    /// Configures a <strong>LSP 3.17</strong> (OmniSharp) <em>handler</em> for dependency injection in a <c>RDCore.SDK</c> application.
    /// </summary>
    /// <typeparam name="THandler">The specific concrete implementation type of <em>OmniSharp</em> LSP handler class to register.</typeparam>
    IRDCoreLSPHandlerConfigurationBuilder IRDCoreLSPHandlerConfigurationBuilder.WithHandler<THandler>()
    {
        // no JsonRpcHandlerOptions: the SDK core handlers register the same way and route fine;
        // RequestProcessType.Parallel here left custom-method request handlers undispatched.
        Options.WithHandler<THandler>();
        return this;
    }

    IRDCoreLSPHandlerConfigurationBuilder IRDCoreLSPHandlerConfigurationBuilder.WithJsonRequest(string method,
        Func<JsonElement?, CancellationToken, Task<JsonElement?>> handler)
    {
        Options.OnJsonRequest(method, JsonHandlers.Answering(handler), JsonHandlers.Parallel);
        return this;
    }

    IRDCoreLSPHandlerConfigurationBuilder IRDCoreLSPHandlerConfigurationBuilder.WithJsonNotification(string method,
        Func<JsonElement?, CancellationToken, Task> handler)
    {
        Options.OnJsonNotification(method, JsonHandlers.Handling(handler), JsonHandlers.Serial);
        return this;
    }
}

// what both builders register a JSON handler with.
internal static class JsonHandlers
{
    public static readonly JsonRpcHandlerOptions Parallel = new() { RequestProcessType = RequestProcessType.Parallel };

    public static readonly JsonRpcHandlerOptions Serial = new() { RequestProcessType = RequestProcessType.Serial };

    public static Func<JToken, CancellationToken, Task<JToken>> Answering(Func<JsonElement?, CancellationToken, Task<JsonElement?>> handler)
        => async (parameters, token) => await handler(OmniSharpJson.ToElement(parameters), token) is { } answer
            ? OmniSharpJson.ToToken(answer)
            : JValue.CreateNull();

    public static Func<JToken, CancellationToken, Task> Handling(Func<JsonElement?, CancellationToken, Task> handler)
        => (parameters, token) => handler(OmniSharpJson.ToElement(parameters), token);
}
