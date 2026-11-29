namespace RDCore.SDK.Platform.Components;

/// <summary>
/// An outcome that the provider of an extension's library reported during a run of a run session
/// (<see cref="Extensibility.Libraries.IExtensionRuntime.Report"/>): what an assertion found, where the code called it.
/// </summary>
/// <remarks>
/// Part of the component protocol (<see cref="RDCoreComponentProtocol"/>), outside the SDK's compatibility promise.
/// </remarks>
public record class RunReport
{
    /// <summary>
    /// The name of the library whose provider reported it (<c>RDTest</c>).
    /// </summary>
    public string Library { get; init; } = string.Empty;

    /// <summary>
    /// What was found, in the library's own terms (<c>Passed</c>, <c>Failed</c>, <c>Inconclusive</c>).
    /// </summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>
    /// What the library says of it; <see langword="null"/> for nothing.
    /// </summary>
    public string? Message { get; init; }

    /// <summary>
    /// The programmatic name of the module of the call.
    /// </summary>
    public string ModuleName { get; init; } = string.Empty;

    /// <summary>
    /// The line of the call, counted from 0, as <see cref="Protocol.ExecuteResult.ErrorLine"/> is.
    /// </summary>
    public int Line { get; init; }

    /// <summary>
    /// The character the call starts at on its line, counted from 0.
    /// </summary>
    public int Character { get; init; }
}
