using MediatR;
using OmniSharp.Extensions.JsonRpc;
using RDCore.SDK.Client;
using RDCore.SDK.Workspace;
using RDCore.SDK.Platform.Protocol;

namespace RDCore.SDK.Platform.Components;

/// <summary>
/// Request for <c>rdcore/host/entryPoints</c>: the language server asks the environment host where a program starts, by the rule a run of the project starts
/// by (<see cref="ProgramEntryPoint.Of"/>).
/// </summary>
/// <remarks>
/// The host answers from what its runtime session defined, which is what a run runs: a declaration is the one the live branch of its <c>#If</c> block writes,
/// under the project's constants, which only the host evaluates. A module the session does not have declares none.
/// <para>
/// Part of the component protocol (<see cref="RDCoreComponentProtocol"/>), outside the SDK's compatibility promise.
/// </para>
/// </remarks>
[Method(RDCoreComponentProtocol.HostEntryPoints, Direction.ClientToServer)]
public record class HostEntryPointsParams : IRequest, IRequest<HostEntryPointsResult>
{
    /// <summary>
    /// The procedure the program starts with, named as a project's <c>build</c> section names one (<see cref="ProjectBuild.EntryPoint"/>); a project that
    /// is a library is run from it all the same. <see langword="null"/> for where a run of the project starts: the procedure its <c>build</c> section names,
    /// or else a script's code (<see cref="ProgramEntryPoint.ScriptName"/>), or else a <c>Sub Main</c>.
    /// </summary>
    public string? EntryPoint { get; init; }

    /// <summary>
    /// The modules of the program, by programmatic name, in the order a refusal names them.
    /// </summary>
    public string[] Modules { get; init; } = [];
}

/// <summary>
/// Where the program starts, or why it has no entry point (<see cref="ProgramEntryPointResolution"/>).
/// </summary>
/// <remarks>
/// Part of the component protocol (<see cref="RDCoreComponentProtocol"/>), outside the SDK's compatibility promise.
/// </remarks>
public record class HostEntryPointsResult
{
    /// <summary>
    /// The module the program starts in, by programmatic name; <see langword="null"/> when it has no entry point.
    /// </summary>
    public string? Module { get; init; }

    /// <summary>
    /// The name of the procedure the program starts at, <see cref="ProgramEntryPoint.ScriptName"/> for a script's code; <see langword="null"/> when it has
    /// no entry point.
    /// </summary>
    public string? EntryPoint { get; init; }

    /// <summary>
    /// Why the program has no entry point; <see langword="null"/> when it has one, and when the host has no session yet.
    /// </summary>
    public ProgramEntryPointRefusal? Refusal { get; init; }

    /// <summary>
    /// The module of each entry point that answers, by programmatic name, when more than one does (<see cref="ProgramEntryPointRefusal.Ambiguous"/>); empty
    /// otherwise.
    /// </summary>
    public string[] Candidates { get; init; } = [];
}
