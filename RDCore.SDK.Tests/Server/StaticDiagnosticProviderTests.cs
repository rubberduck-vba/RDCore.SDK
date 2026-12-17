using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using OmniSharp.Extensions.LanguageServer.Protocol.Server.Capabilities;
using RDCore.SDK.Server;

namespace RDCore.Tests.Server;

/// <summary>
/// The <c>initialize</c> answer announces the diagnostic provider only to a client that does not register it dynamically: for one that does, the registration
/// that follows is the single announcement, and a second one makes the client list every finding twice. The answer is given with the provider already set, as
/// OmniSharp leaves it when the workspace handler comes first, so the order of its hash set does not matter here.
/// </summary>
[TestClass]
public sealed class StaticDiagnosticProviderTests
{
    private static InitializeParams Request(bool? dynamicDocumentPulls) => new()
    {
        Capabilities = new ClientCapabilities
        {
            TextDocument = dynamicDocumentPulls is null
                ? null
                : new TextDocumentClientCapabilities { Diagnostic = new DiagnosticClientCapabilities { DynamicRegistration = dynamicDocumentPulls.Value } },
        },
    };

    private static InitializeResult AnnouncingAnswer() => new()
    {
        Capabilities = new ServerCapabilities { DiagnosticProvider = new() },
    };

    [TestMethod]
    public void A_client_that_registers_dynamically_gets_no_static_provider()
    {
        var answer = AnnouncingAnswer();

        RDCoreServerApp.WithholdStaticDiagnosticProvider(Request(true), answer);

        Assert.IsNull(answer.Capabilities.DiagnosticProvider);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(null)]
    public void A_client_that_does_not_register_dynamically_keeps_the_static_provider(bool? dynamicDocumentPulls)
    {
        var answer = AnnouncingAnswer();

        RDCoreServerApp.WithholdStaticDiagnosticProvider(Request(dynamicDocumentPulls), answer);

        Assert.IsNotNull(answer.Capabilities.DiagnosticProvider);
    }

    [TestMethod]
    public void An_answer_without_a_provider_stays_without_one()
    {
        var answer = new InitializeResult { Capabilities = new ServerCapabilities() };

        RDCoreServerApp.WithholdStaticDiagnosticProvider(Request(true), answer);

        Assert.IsNull(answer.Capabilities.DiagnosticProvider);
    }
}
