using NSubstitute;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.JsonRpc.Server;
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

    [TestMethod]
    public async Task TheInProcessLibrariesOfACall_AreAskedOverTheAppsConnection()
    {
        var app = Substitute.For<IRDCoreClientApp>();
        app.SendRequestAsync<InProcessLibrariesRequest, InProcessLibrariesReply>(Arg.Any<InProcessLibrariesRequest>(), Arg.Any<CancellationToken>())
            .Returns(new InProcessLibrariesReply(new InProcessLibrariesResult { Libraries = ["mylib"] }));
        IAssistantToolSource source = new ClientAppToolSource(app);

        var answered = await source.InProcessLibrariesAsync(new ToolCallParams { Name = "run_procedure" }, CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "mylib" }, answered.Libraries.ToArray());
        await app.Received(1).SendRequestAsync<InProcessLibrariesRequest, InProcessLibrariesReply>(
            Arg.Is<InProcessLibrariesRequest>(request => request.Name == "run_procedure"), Arg.Any<CancellationToken>());
    }

    // a language server that predates the method answers MethodNotFound: it runs no library in process, so there is none to name. Any other refusal is
    // the source failing, which fails the call it was asked about.
    [TestMethod]
    public async Task ALanguageServerWithoutTheMethod_RunsNoLibraryInProcess_AndAnyOtherRefusalFails()
    {
        var unknown = Substitute.For<IRDCoreClientApp>();
        unknown.SendRequestAsync<InProcessLibrariesRequest, InProcessLibrariesReply>(Arg.Any<InProcessLibrariesRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<InProcessLibrariesReply>(new MethodNotSupportedException(1, RDCorePlatformProtocol.ToolsInProcessLibraries)));
        var refusing = Substitute.For<IRDCoreClientApp>();
        refusing.SendRequestAsync<InProcessLibrariesRequest, InProcessLibrariesReply>(Arg.Any<InProcessLibrariesRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<InProcessLibrariesReply>(new RequestException(ErrorCodes.RequestFailed, 1, "the workspace is not loaded")));
        var call = new ToolCallParams { Name = "run_procedure" };

        var none = await new ClientAppToolSource(unknown).InProcessLibrariesAsync(call, CancellationToken.None);
        var failure = await Assert.ThrowsAsync<RequestException>(() => new ClientAppToolSource(refusing).InProcessLibrariesAsync(call, CancellationToken.None));

        Assert.IsEmpty(none.Libraries);
        StringAssert.Contains(failure.Message, "the workspace is not loaded");
    }
}
