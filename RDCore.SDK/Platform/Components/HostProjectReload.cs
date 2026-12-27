using MediatR;
using OmniSharp.Extensions.JsonRpc;
using RDCore.SDK.Client;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Workspace;
using NewtonsoftConverter = Newtonsoft.Json.JsonConverterAttribute;

namespace RDCore.SDK.Platform.Components;

/// <summary>
/// Request for <c>rdcore/host/project/reload</c>: the language server asks the component that owns the runtime session to compose it again from the project
/// file as it is now (<see cref="ProjectReload"/>).
/// </summary>
/// <remarks>
/// <para>
/// What a client that rewrote the <c>.rdproj</c> is given: the modules it lists now, a class among them, are the session's, as they are when the session is
/// composed at start-up. The session is composed anew, empty of what was defined in it: the language server defines the whole workspace again afterwards,
/// in its three phases.
/// </para>
/// <para>
/// A program that is running or waits keeps the session it runs in, and nothing is composed (<see cref="HostProjectReloadResult.IsProgramRunning"/>).
/// </para>
/// <para>
/// Part of the component protocol (<see cref="RDCoreComponentProtocol"/>), outside the SDK's compatibility promise.
/// </para>
/// </remarks>
[Method(RDCoreComponentProtocol.HostProjectReload, Direction.ClientToServer)]
public record class HostProjectReloadParams : IRequest, IRequest<HostProjectReloadResult>
{
    /// <summary>
    /// The root of the workspace: the folder the project file is in.
    /// </summary>
    public Uri WorkspaceRoot { get; init; } = default!;

    /// <summary>
    /// The identifier of the language the project is written in from this reload on (<see cref="Workspace.SupportedLanguage.Id"/>). The language server
    /// decides it by the same rule as at start-up: the language the client names wins, and otherwise the project's file says it
    /// (<see cref="Workspace.SupportedLanguages.OfProject"/>). The session is composed again in that language. <see langword="null"/> keeps the project's
    /// current language.
    /// </summary>
    /// <remarks>
    /// The language server is the one place that decides a project's language: at start-up it hands the component its decision as a setting, and on reload
    /// it hands it here. A project imported from a Visual Basic 6 project once the workspace is open (<c>rdcore.importProject</c>) is written in VB6 from
    /// its reload on.
    /// </remarks>
    public string? Language { get; init; }

    /// <summary>
    /// The modules each file the language server holds open declares, read from the text of its buffer
    /// (<see cref="ModuleKinds.ModulesOf(RDCoreModule, string?, Server.Configuration.SdkWorkspaceOptions)"/>), keyed by the file's
    /// <see cref="RDCoreFile.RelativeUri"/> as the project file lists it. <see langword="null"/> when it knows none.
    /// </summary>
    /// <remarks>
    /// A file that is open and not saved has its text in the client's buffer, and what is on disk may be an older text, or none: a class created in an editor
    /// is an empty file until it is saved. The component takes the modules of each file this lists from here, and reads every other file the project lists
    /// from disk. A sender that has no buffers, or one built on an SDK without this member, leaves it out, and every file is read from disk.
    /// </remarks>
    // through System.Text.Json: OmniSharp's serializer writes the keys of a dictionary in camel case, and Board.cls is not board.cls to the component.
    [NewtonsoftConverter(typeof(SystemTextJsonBridge<IReadOnlyDictionary<string, IReadOnlyList<DeclaredModule>>>))]
    public IReadOnlyDictionary<string, IReadOnlyList<DeclaredModule>>? KnownModules { get; init; }
}

/// <summary>
/// What composing the runtime session again did.
/// </summary>
/// <remarks>
/// Part of the component protocol (<see cref="RDCoreComponentProtocol"/>), outside the SDK's compatibility promise.
/// </remarks>
public record class HostProjectReloadResult
{
    /// <summary>
    /// Whether the session was composed again, from the project file as it is now.
    /// </summary>
    public bool Composed { get; init; }

    /// <summary>
    /// Whether nothing was composed because a program is running or waits in the session.
    /// </summary>
    public bool IsProgramRunning { get; init; }

    /// <summary>
    /// The number of modules the project lists now, when the session was composed again.
    /// </summary>
    public int ModuleCount { get; init; }
}
