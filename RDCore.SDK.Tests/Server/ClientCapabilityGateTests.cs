using NSubstitute;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.JsonRpc.Server;
using OmniSharp.Extensions.LanguageServer.Client;
using RDCore.SDK.Assistant;
using RDCore.SDK.Client;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Server;
using RDCore.SDK.Server.Assistant;
using RDCore.SDK.Server.Services;
using System.Globalization;
using System.IO.Pipelines;
using System.Text.Json.Nodes;
using OmniSharpLanguageServer = OmniSharp.Extensions.LanguageServer.Server.LanguageServer;

namespace RDCore.Tests.Server;

/// <summary>
/// A request of a family the client did not advertise is refused with <c>RequestFailed</c> and the capability's name, which the client sees as it is:
/// <c>InvalidRequest</c> reaches it as a fixed text of its own, and the reason is lost.
/// </summary>
[TestClass]
[TestCategory("Slow")]
public sealed class ClientCapabilityGateTests
{
    private static PlatformClientCapabilitiesService Advertised(bool tools)
    {
        var capabilities = new PlatformClientCapabilitiesService();
        capabilities.Record(new PlatformInitializeParams
        {
            ExpectedComponent = CoreServerComponent.LanguageServer,
            Expected = new CorePlatformClientCapabilities { LanguageServer = new LanguageServerCapabilities { AssistantTools = new AssistantTools(tools) } },
        });
        return capabilities;
    }

    // the answer of the SDK's tool handlers to a client that does or does not advertise the tools, over a connection.
    private static async Task<TResponse> AskAsync<TResponse>(bool advertised, MediatR.IRequest<TResponse> request)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var toServer = new Pipe();
        var toClient = new Pipe();
        var tool = Substitute.For<IAssistantTool>();
        tool.Name.Returns("outline");
        tool.Describe(Arg.Any<CultureInfo>()).Returns(new ToolDescriptor { Name = "outline", Description = "The outline of a module." });
        tool.CallAsync(Arg.Any<JsonObject>(), Arg.Any<CancellationToken>()).Returns(ToolCallResult.Of("done"));
        var catalog = new AssistantToolCatalog([tool]);
        var capabilities = Advertised(advertised);
        var serving = OmniSharpLanguageServer.From(server => server
            .WithInput(toServer.Reader)
            .WithOutput(toClient.Writer)
            .AddHandler(new ToolsListHandler(catalog, capabilities))
            .AddHandler(new ToolsCallHandler(catalog, capabilities, new IncomingDocumentChanges())), timeout.Token);
        var connecting = LanguageClient.From(client => client.WithInput(toClient.Reader).WithOutput(toServer.Writer), timeout.Token);
        await Task.WhenAll(serving, connecting);
        using var server = await serving;
        using var languageClient = await connecting;
        return await languageClient.SendRequest(request, timeout.Token);
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task AClientThatDidNotAdvertiseTheTools_SeesRequestFailed_AndTheCapabilityItDidNotAdvertise()
    {
        var listing = await Assert.ThrowsAsync<RequestException>(() => AskAsync<ToolsListReply>(advertised: false, new ToolsListRequest()));
        var calling = await Assert.ThrowsAsync<RequestException>(
            () => AskAsync<ToolCallReply>(advertised: false, new ToolCallRequest(new ToolCallParams { Name = "outline" })));

        foreach (var refused in new[] { listing, calling })
        {
            Assert.AreEqual(ErrorCodes.RequestFailed, refused.ErrorCode);
            // the message is in the language of the user interface, whichever it is here: it names the capability in any of them.
            StringAssert.Contains(refused.Message, nameof(AssistantTools));
        }
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task AClientThatAdvertisesTheTools_IsServedThem()
    {
        var listed = await AskAsync<ToolsListReply>(advertised: true, new ToolsListRequest());
        var called = await AskAsync<ToolCallReply>(advertised: true, new ToolCallRequest(new ToolCallParams { Name = "outline" }));

        Assert.AreEqual("outline", Assert.ContainsSingle(listed.Tools).Name);
        Assert.AreEqual("done", Assert.ContainsSingle(called.Content).Text);
    }

    [TestMethod]
    public void TheRefusal_IsInTheLanguageOfTheClientsUserInterface()
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-CA");
        try
        {
            var refused = Assert.ThrowsExactly<RpcErrorException>(() => Advertised(tools: false).Require(group => group.SessionStatus));

            Assert.AreEqual(ErrorCodes.RequestFailed, refused.Code);
            Assert.AreEqual("Le client n'a pas annoncé la capacité de plateforme « SessionStatus ».", refused.Message);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}
