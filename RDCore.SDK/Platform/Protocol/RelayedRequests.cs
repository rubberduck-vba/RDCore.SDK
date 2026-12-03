using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.JsonRpc.Server;

namespace RDCore.SDK.Platform.Protocol;

/// <summary>
/// Answers a request that a server relays to another server of the platform as the other server answered it.
/// </summary>
public static class RelayedRequests
{
    /// <summary>
    /// Awaits the answer to a request relayed to another server, and answers that server's refusal as it is: with the same code and the same message.
    /// </summary>
    /// <typeparam name="TResult">The type of the answer.</typeparam>
    /// <param name="answer">The request, as sent to the other server.</param>
    /// <returns>The other server's answer.</returns>
    /// <exception cref="RpcErrorException">The other server refused the request: its code, and its message.</exception>
    public static async Task<TResult> RelayedAsync<TResult>(this Task<TResult> answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        try
        {
            return await answer;
        }
        catch (RequestException refused)
        {
            throw new RpcErrorException(refused.ErrorCode, error: null!, refused.Message);
        }
    }
}
