using MediatR;
using OmniSharp.Extensions.JsonRpc;
using OmniSharp.Extensions.LanguageServer.Protocol;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Platform.Components;
using RDCore.SDK.Platform.Protocol;

namespace RDCore.SDK.Extensibility;

/// <summary>
/// The names of the methods of the RDCore platform's own protocol (<c>rdcore/*</c>) that an extension sends the language server: the services of the platform
/// an extension uses (<see cref="PlatformService"/>).
/// </summary>
/// <remarks>
/// The language server answers a request only from an extension that declares the service (<see cref="UsesPlatformServiceAttribute{TService}"/>), and
/// refuses it otherwise.
/// </remarks>
public static class RDCorePlatformRequests
{
    /// <summary>
    /// Opens a run session of a project of the workspace (<see cref="RunProcedures"/>).
    /// </summary>
    public const string RunOpen = "rdcore/run/open";

    /// <summary>
    /// Runs one procedure in a run session (<see cref="RunProcedures"/>).
    /// </summary>
    public const string RunExecute = "rdcore/run/execute";

    /// <summary>
    /// Closes a run session (<see cref="RunProcedures"/>).
    /// </summary>
    public const string RunClose = "rdcore/run/close";

    /// <summary>
    /// Asks whether a constant argument Let-coerces to the declared type of its parameter (<see cref="StaticSemantics"/>).
    /// </summary>
    public const string StaticLetCoercion = "rdcore/static/letCoercion";
}

/// <summary>
/// Request for <c>rdcore/run/open</c>: opens a run session of a project of the workspace, in which its procedures are run one request at a time and its
/// module-level state lasts from one to the next.
/// </summary>
/// <remarks>
/// The language server opens it on the environment host (<see cref="HostRunSessionOpenParams"/>), and the answer names it for the extension. The session
/// lasts until the extension closes it, the project is reloaded, or the extension exits.
/// </remarks>
[Method(RDCorePlatformRequests.RunOpen, Direction.ServerToClient)]
public record class RunOpenParams : IRequest<HostRunSessionOpenResult>
{
    /// <summary>
    /// The project file (<c>.rdproj</c>) of the project to run: a workspace can hold several.
    /// </summary>
    public Uri ProjectUri { get; init; } = default!;
}

/// <summary>
/// Request for <c>rdcore/run/execute</c>: runs one procedure of a run session's project, with the arguments of a data row, unattended.
/// </summary>
/// <remarks>
/// The run is the one <see cref="HostRunSessionExecuteParams"/> describes: an unhandled error ends only the procedure, and an <c>End</c> statement or a
/// cancelled request resets the session (<see cref="HostRunSessionExecuteResult.SessionReset"/>). The answer carries what the providers of extensions'
/// libraries reported (<see cref="HostRunSessionExecuteResult.Reports"/>).
/// </remarks>
[Method(RDCorePlatformRequests.RunExecute, Direction.ServerToClient)]
public record class RunExecuteParams : IRequest<HostRunSessionExecuteResult>
{
    /// <summary>
    /// The run session, as the answer to <see cref="RunOpenParams"/> named it.
    /// </summary>
    public string SessionId { get; init; } = string.Empty;

    /// <summary>
    /// The programmatic name of the module of the project that declares <see cref="EntryPoint"/>.
    /// </summary>
    public string ModuleName { get; init; } = string.Empty;

    /// <summary>
    /// The name of the procedure to run.
    /// </summary>
    public string EntryPoint { get; init; } = string.Empty;

    /// <summary>
    /// The arguments, in the procedure's declared parameter order, each Let-coerced to its parameter's declared type (<strong>MS-VBAL §5.5.1.2</strong>).
    /// </summary>
    public IReadOnlyList<RunValue> Arguments { get; init; } = [];

    /// <summary>
    /// The fakes the run starts with, which replace the session's; <see langword="null"/> keeps the session's table.
    /// </summary>
    public FakesTable? Fakes { get; init; }
}

/// <summary>
/// Request for <c>rdcore/run/close</c>: closes a run session. A session that is closed or was never opened is ignored, and the answer says so
/// (<see cref="HostRunSessionCloseResult.Closed"/>).
/// </summary>
[Method(RDCorePlatformRequests.RunClose, Direction.ServerToClient)]
public record class RunCloseParams : IRequest<HostRunSessionCloseResult>
{
    /// <summary>
    /// The run session, as the answer to <see cref="RunOpenParams"/> named it.
    /// </summary>
    public string SessionId { get; init; } = string.Empty;
}

/// <summary>
/// Request for <c>rdcore/static/letCoercion</c>: whether the constant expression an argument is written with Let-coerces to the declared type of the
/// parameter it is passed to (<strong>MS-VBAL §5.5.1.2</strong>), and with which error when it does not.
/// </summary>
/// <remarks>
/// The language server reads the expression from its own syntax tree of the document, and resolves the parameter's declared type itself: the extension sends
/// no text and names no type.
/// </remarks>
[Method(RDCorePlatformRequests.StaticLetCoercion, Direction.ServerToClient)]
public record class StaticLetCoercionParams : IRequest<StaticLetCoercionResult>
{
    /// <summary>
    /// The document the argument is written in.
    /// </summary>
    public DocumentUri Uri { get; init; } = default!;

    /// <summary>
    /// The name of the procedure of the document's module that declares the parameter.
    /// </summary>
    public string Procedure { get; init; } = string.Empty;

    /// <summary>
    /// The parameter, by its position in the procedure's declared parameters, counted from 0.
    /// </summary>
    public int ParameterIndex { get; init; }

    /// <summary>
    /// Where the argument's expression is written in the document.
    /// </summary>
    public SourceRange Argument { get; init; }
}

/// <summary>
/// The answer to <see cref="StaticLetCoercionParams"/>.
/// </summary>
public record class StaticLetCoercionResult
{
    /// <summary>
    /// Whether the expression Let-coerces to the parameter's declared type.
    /// </summary>
    public StaticLetCoercionOutcome Outcome { get; init; }

    /// <summary>
    /// The run-time error the coercion raises when it fails (6 Overflow, 13 Type mismatch); <see langword="null"/> otherwise.
    /// </summary>
    public int? ErrorNumber { get; init; }

    /// <summary>
    /// The coerced value when the expression coerces; <see langword="null"/> otherwise.
    /// </summary>
    public RunValue? Value { get; init; }
}

/// <summary>
/// Whether a constant expression Let-coerces to a declared type (<see cref="StaticLetCoercionResult.Outcome"/>).
/// </summary>
public enum StaticLetCoercionOutcome
{
    /// <summary>
    /// What the static semantics do not fold: an expression that is not constant, or a coercion they do not cover. The run is the check, and an extension
    /// reports nothing of it.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// The expression Let-coerces to the declared type (<see cref="StaticLetCoercionResult.Value"/>).
    /// </summary>
    Coerces = 1,

    /// <summary>
    /// The coercion raises a run-time error (<see cref="StaticLetCoercionResult.ErrorNumber"/>).
    /// </summary>
    Fails = 2,
}
