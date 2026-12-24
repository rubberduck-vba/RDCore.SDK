using MediatR;
using OmniSharp.Extensions.JsonRpc;
using RDCore.SDK.Client;
using NewtonsoftConverter = Newtonsoft.Json.JsonConverterAttribute;

namespace RDCore.SDK.Platform.Protocol;

/// <summary>
/// <see cref="KeyEditsParams"/> as a request of <c>rdcore/textDocument/keyEdits</c>, answered with the edits, or <see langword="null"/> for none.
/// </summary>
/// <remarks>
/// Its <see cref="KeyEditsParams.Kind"/> is written by name, which only System.Text.Json does as the wire has it (<see cref="SystemTextJsonBridge{T}"/>).
/// </remarks>
[Method(RDCorePlatformProtocol.KeyEdits, Direction.ClientToServer)]
[NewtonsoftConverter(typeof(SystemTextJsonBridge<KeyEditsRequest>))]
public sealed record class KeyEditsRequest : KeyEditsParams, IRequest, IRequest<IReadOnlyList<RefactorTextEdit>?>
{
    /// <summary>
    /// A request about no document.
    /// </summary>
    public KeyEditsRequest() { }

    /// <summary>
    /// A request of what a client says of a key.
    /// </summary>
    /// <param name="key">The key, and where it was pressed.</param>
    public KeyEditsRequest(KeyEditsParams key) : base(key) { }
}
