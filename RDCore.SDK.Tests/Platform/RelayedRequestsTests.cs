using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.JsonRpc.Server;
using RDCore.SDK.Platform.Protocol;

namespace RDCore.Tests.Platform;

/// <summary>
/// A request relayed to another server of the platform is answered as that server answered it: its refusal with the same code and the same message.
/// </summary>
[TestClass]
public sealed class RelayedRequestsTests
{
    [TestMethod]
    public async Task TheOtherServersAnswer_IsTheAnswer()
        => Assert.AreEqual(42, await Task.FromResult(42).RelayedAsync());

    [TestMethod]
    public async Task TheOtherServersRefusal_IsAnsweredWithItsCodeAndItsMessage()
    {
        var refusal = new RequestException(ErrorCodes.RequestFailed, null, "No extension of the platform has the verb 'test'.");

        var relayed = await Assert.ThrowsExactlyAsync<RpcErrorException>(() => Task.FromException<int>(refusal).RelayedAsync());

        Assert.AreEqual(ErrorCodes.RequestFailed, relayed.Code);
        Assert.AreEqual("No extension of the platform has the verb 'test'.", relayed.Message);
    }
}
