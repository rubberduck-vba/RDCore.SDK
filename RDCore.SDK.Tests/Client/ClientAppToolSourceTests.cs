using NSubstitute;
using RDCore.SDK.Assistant;
using RDCore.SDK.Client;
using RDCore.SDK.Platform.Protocol;
using System.Text.Json.Nodes;

namespace RDCore.Tests.Client;

/// <summary>
/// A client app's tool source asks the language server it is connected to: <c>rdcore/tools/list</c> and <c>rdcore/tools/call</c> go over the app's connection.
/// </summary>
[TestClass]
public sealed class ClientAppToolSourceTests
{
    private static readonly ToolsListResult Catalog = new()
    {
        Tools =
        [
            new ToolDescriptor
            {
                Name = CoreAssistantTools.References,
                Description = "The names that refer to the symbol at a position.",
                InputSchema = new JsonObject { ["type"] = "object", ["required"] = new JsonArray("path") },
                Annotations = new ToolAnnotations { ReadOnlyHint = true },
            },
        ],
    };

    [TestMethod]
    public async Task TheToolsRequests_GoOverTheAppsConnection()
    {
        var app = Substitute.For<IRDCoreClientApp>();
        app.SendRequestAsync<ToolsListRequest, ToolsListReply>(Arg.Any<ToolsListRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ToolsListReply(Catalog));
        app.SendRequestAsync<ToolCallRequest, ToolCallReply>(Arg.Any<ToolCallRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ToolCallReply(ToolCallResult.Of("ok")));
        var source = new ClientAppToolSource(app);

        var listed = await source.ListAsync(CancellationToken.None);
        var answered = await source.CallAsync(new ToolCallParams { Name = CoreAssistantTools.References }, CancellationToken.None);

        Assert.AreEqual(CoreAssistantTools.References, listed.Tools.Single().Name);
        Assert.AreEqual("ok", answered.Content.Single().Text);
        await app.Received(1).SendRequestAsync<ToolCallRequest, ToolCallReply>(
            Arg.Is<ToolCallRequest>(request => request.Name == CoreAssistantTools.References), Arg.Any<CancellationToken>());
    }
}
