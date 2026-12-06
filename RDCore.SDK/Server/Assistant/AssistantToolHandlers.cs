using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Server.Services;
using System.Globalization;

namespace RDCore.SDK.Server.Assistant;

/// <summary>
/// Serves <c>rdcore/tools/list</c>: the tools of the server's catalog, in the language of the client's user interface.
/// </summary>
/// <remarks>
/// <see cref="RDCoreServerApp"/> registers it for a server whose services hold an <see cref="AssistantToolCatalog"/>. A client that did not advertise
/// <see cref="Client.AssistantTools"/> is refused (<see cref="ClientCapabilityGate.Require{TCapability}"/>).
/// </remarks>
/// <param name="catalog">The server's tools.</param>
/// <param name="clientCapabilities">What the connected client asked this server for.</param>
public sealed class ToolsListHandler(AssistantToolCatalog catalog, IPlatformClientCapabilitiesService clientCapabilities)
    : RDCoreRequestHandler<ToolsListRequest, ToolsListReply>
{
    /// <inheritdoc/>
    protected override async Task<ToolsListReply> HandleAsync(ToolsListRequest request, CancellationToken token)
    {
        clientCapabilities.Require(group => group.AssistantTools);
        return new ToolsListReply(await catalog.ListAsync(CultureInfo.CurrentUICulture, token));
    }
}

/// <summary>
/// Serves <c>rdcore/tools/call</c>: calls a tool of the server's catalog, once the changes to the files the client said it wrote are read.
/// </summary>
/// <remarks>
/// <see cref="RDCoreServerApp"/> registers it for a server whose services hold an <see cref="AssistantToolCatalog"/>. A client that did not advertise
/// <see cref="Client.AssistantTools"/> is refused (<see cref="ClientCapabilityGate.Require{TCapability}"/>).
/// </remarks>
/// <param name="catalog">The server's tools.</param>
/// <param name="clientCapabilities">What the connected client asked this server for.</param>
/// <param name="incoming">The changes the client sent, of which those to its files are read before the tool is called.</param>
public sealed class ToolsCallHandler(AssistantToolCatalog catalog, IPlatformClientCapabilitiesService clientCapabilities, IncomingDocumentChanges incoming)
    : RDCoreRequestHandler<ToolCallRequest, ToolCallReply>
{
    /// <inheritdoc/>
    protected override async Task<ToolCallReply> HandleAsync(ToolCallRequest request, CancellationToken token)
    {
        clientCapabilities.Require(group => group.AssistantTools);

        // a tool answers of the files as the client last said they are: an edit the client applied, and said it wrote, is read before the tool is called.
        await incoming.WhenAllFileChangesReadAsync(token);
        return new ToolCallReply(await catalog.CallAsync(request, token));
    }
}
