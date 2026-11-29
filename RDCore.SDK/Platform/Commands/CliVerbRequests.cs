using MediatR;
using OmniSharp.Extensions.JsonRpc;

namespace RDCore.SDK.Platform.Commands;

/// <summary>
/// The methods that run a verb an extension contributes to <c>rdc</c> (<see cref="Extensibility.Commands.ProvidesCliVerbAttribute{TVerb}"/>).
/// </summary>
/// <remarks>
/// The same two methods carry the verb on both of its legs: <c>rdc</c> asks the language server to run it, and the language server asks the extension that
/// declares it; what the verb writes comes back the same way, as notifications of the run.
/// </remarks>
public static class CliVerbRequests
{
    /// <summary>
    /// Runs a verb, and answers its exit code once it has ended (<see cref="CliExecuteParams"/>).
    /// </summary>
    public const string Execute = "rdcore/cli/execute";

    /// <summary>
    /// What a verb that runs writes, as it writes it (<see cref="CliOutputParams"/>).
    /// </summary>
    public const string Output = "rdcore/cli/output";
}

/// <summary>
/// Request for <c>rdcore/cli/execute</c>: runs a verb an extension contributes to <c>rdc</c>, with its arguments.
/// </summary>
/// <remarks>
/// A verb that no extension of the platform declares is refused with an error, and so is a request while the verb's extension is not connected. The answer
/// comes when the verb has ended: what it wrote came before it, as <c>rdcore/cli/output</c> notifications of the same <see cref="RunId"/>. Cancelling the
/// request (<c>$/cancelRequest</c>) cancels the verb.
/// </remarks>
[Method(CliVerbRequests.Execute, Direction.ClientToServer)]
public record class CliExecuteParams : IRequest, IRequest<CliExecuteResult>
{
    /// <summary>
    /// The requester's name for the run, which the notifications of what the verb writes carry.
    /// </summary>
    public string RunId { get; init; } = string.Empty;

    /// <summary>
    /// The verb, as it was written: its name, or one of its aliases.
    /// </summary>
    public string Verb { get; init; } = string.Empty;

    /// <summary>
    /// The arguments after the verb, as they were written on the command line.
    /// </summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>
    /// The full path of the workspace folder the platform was brought up with (<see cref="Extensibility.Commands.CliVerbWorkspace"/>).
    /// </summary>
    public string Workspace { get; init; } = string.Empty;

    /// <summary>
    /// The full path of the folder <c>rdc</c> was run in, which a relative path among <see cref="Arguments"/> is relative to.
    /// </summary>
    public string WorkingFolder { get; init; } = string.Empty;
}

/// <summary>
/// The answer to <see cref="CliExecuteParams"/>: the verb has ended.
/// </summary>
public record class CliExecuteResult
{
    /// <summary>
    /// The verb's exit code: <c>0</c> for a verb that did what it was asked.
    /// </summary>
    public int ExitCode { get; init; }

    /// <summary>
    /// How many <c>rdcore/cli/output</c> notifications the run sent before this answer. A requester may handle the answer before the notifications that
    /// came ahead of it; one that has handled fewer waits for the rest before it ends the run.
    /// </summary>
    public int Outputs { get; init; }
}

/// <summary>
/// Notification of <c>rdcore/cli/output</c>: text a verb that runs wrote, sent as it is written, a line or more at a time.
/// </summary>
[Method(CliVerbRequests.Output, Direction.ServerToClient)]
public record class CliOutputParams : IRequest
{
    /// <summary>
    /// The run that wrote the text: the <see cref="CliExecuteParams.RunId"/> of its request.
    /// </summary>
    public string RunId { get; init; } = string.Empty;

    /// <summary>
    /// The text, with the line breaks the verb wrote.
    /// </summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>
    /// Whether the verb wrote the text to standard error.
    /// </summary>
    public bool IsError { get; init; }
}
