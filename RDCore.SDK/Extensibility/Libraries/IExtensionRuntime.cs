using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Runtime.Shared;

namespace RDCore.SDK.Extensibility.Libraries;

/// <summary>
/// What the provider of an extension's library may reach of RD-VBA, without the runtime that implements it: the environment host implements it, for one
/// library in one session (<see cref="IExtensionLibraryFactory.Create"/>).
/// </summary>
public interface IExtensionRuntime
{
    /// <summary>
    /// RD-VBA's comparison of two values, as the relational operators compare them.
    /// </summary>
    IExtensionComparison Compare { get; }

    /// <summary>
    /// Let-coerces <paramref name="value"/> to <paramref name="type"/>, as an assignment to a variable of that declared type does (<strong>MS-VBAL
    /// §5.5.1.2</strong>).
    /// </summary>
    /// <param name="value">The value to coerce.</param>
    /// <param name="type">The declared type to coerce it to.</param>
    /// <returns>The coerced value, or the run-time error the coercion raises (6 Overflow, 13 Type mismatch).</returns>
    RuntimeSemanticsEvaluationResult LetCoerce(VBTypedValue value, VBType type);

    /// <summary>
    /// Reports an outcome of the library's call to the runner of the run session the call is made in, which the answer of the run carries
    /// (<see cref="Platform.Components.HostRunSessionExecuteResult.Reports"/>), in the order of the calls. A report made outside a run session is dropped.
    /// </summary>
    /// <remarks>
    /// A report ends nothing: the code goes on after the call, as it does after any call that returns. It is how a library that a test calls (an assertion)
    /// says what it found, where a run-time error would end the test, or be ignored by an <c>On Error Resume Next</c>.
    /// </remarks>
    /// <param name="kind">What was found, in the library's own terms (<c>Passed</c>, <c>Failed</c>, <c>Inconclusive</c>).</param>
    /// <param name="message">What the library says of it; <see langword="null"/> for nothing.</param>
    /// <param name="callSite">The call the report is made for (<see cref="Runtime.Abstract.Execution.ExternalCallRequest.CallSite"/>).</param>
    void Report(string kind, string? message, SourceLocation callSite);
}

/// <summary>
/// RD-VBA's comparison of two values (<see cref="IExtensionRuntime.Compare"/>).
/// </summary>
public interface IExtensionComparison
{
    /// <summary>
    /// Evaluates <c>left = right</c> (<strong>MS-VBAL §5.6.9.5</strong>), as the calling module's <c>Option Compare</c> compares strings: the module that
    /// declares the procedure that made the library's call.
    /// </summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><c>True</c>, <c>False</c> or <c>Null</c>, or the run-time error the comparison raises (13 Type mismatch).</returns>
    RuntimeSemanticsEvaluationResult Equal(VBTypedValue left, VBTypedValue right);

    /// <summary>
    /// Evaluates <c>left Is right</c> (<strong>MS-VBAL §5.6.9.7</strong>): whether both refer to the same object, or both are <c>Nothing</c>.
    /// </summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><c>True</c> or <c>False</c>, or the run-time error the comparison raises (424 Object required) for an operand that is not an object.</returns>
    RuntimeSemanticsEvaluationResult Is(VBTypedValue left, VBTypedValue right);
}
