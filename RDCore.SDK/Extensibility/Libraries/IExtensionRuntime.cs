using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Runtime.Shared;
using System.Diagnostics.CodeAnalysis;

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
    /// Gets the object of the session that <paramref name="handle"/>, an object of the library's own, is to RD-VBA: the object made for it before, or else a
    /// new object of the library's class <paramref name="className"/>, whose calls come back to the library's provider with the object as their receiver.
    /// </summary>
    /// <remarks>
    /// A handle is the same object by reference (<see cref="object.ReferenceEquals"/>), never by <see cref="object.Equals(object)"/>: two handles that are
    /// equal and not the same are two objects. The class is the library's class of that name as the composition has it, so a member that returns it may
    /// declare it by its name alone. When the session lets the object go, what it holds (<see cref="Hold"/>) is let go of, and then
    /// <paramref name="released"/> is told: the place for a library to free what the handle owns outside the session, such as a file or a window.
    /// </remarks>
    /// <param name="handle">The library's own object.</param>
    /// <param name="className">The name of a class of the library, as the library's description declares it.</param>
    /// <param name="released">
    /// Told the handle when the session lets its object go; <see langword="null"/> for nothing to tell. Only the one given when the object is made is told.
    /// </param>
    /// <returns>The object, as a value of the declared type <c>Object</c>.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="className"/> names no class of the library: a defect of the provider, not of the code that calls it.
    /// </exception>
    VBObjectValue Wrap(object handle, string className, Action<object>? released = null);

    /// <summary>
    /// Gets the library's own object that <paramref name="value"/> is, when it is an object <see cref="Wrap"/> made for this library and its handle is a
    /// <typeparamref name="T"/>.
    /// </summary>
    /// <remarks>
    /// The receiver of a class member's call is given as the call has it (<see cref="ExtensionCall.Receiver"/>); an argument is read as its parameter declares
    /// it, and then unwrapped, by <see cref="ExtensionCall.TryHandle{T}"/>.
    /// </remarks>
    /// <typeparam name="T">The type of handle the call expects.</typeparam>
    /// <param name="value">An object's identity, as an <see cref="IRuntimeValue{T}"/> of <see cref="VBRuntimeObjectId"/>.</param>
    /// <param name="handle">The handle; <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <returns>
    /// <see langword="false"/> for <c>Nothing</c>, for an object of another library or of RD-VBA, for a handle of another type, and for a value that is no
    /// object.
    /// </returns>
    bool TryUnwrap<T>(IRuntimeValue value, [NotNullWhen(true)] out T? handle) where T : class;

    /// <summary>
    /// Keeps <paramref name="value"/> for the object that <paramref name="handle"/> is, for as long as that object lives: an object the value refers to stays
    /// alive, by a reference of the session's that names the holding object, and that reference is dropped when the holding object is let go of.
    /// </summary>
    /// <remarks>
    /// Each value kept is a reference of its own, listed among the held object's holders as the holding object's, and each is dropped on its own: a
    /// profiler that lists what holds an object finds the library's object there.
    /// </remarks>
    /// <param name="handle">A handle that <see cref="Wrap"/> made an object for.</param>
    /// <param name="value">The value to keep.</param>
    /// <returns>The value as it is kept: a <c>Variant</c>'s content, and <c>Empty</c> for <c>Missing</c>.</returns>
    /// <exception cref="InvalidOperationException">No object of the session is made for <paramref name="handle"/>.</exception>
    VBTypedValue Hold(object handle, VBTypedValue value);

    /// <summary>
    /// Gets the run-time error <paramref name="number"/>, with the description RD-VBA gives it (<c>Err.Description</c>) in the language of the user interface.
    /// </summary>
    /// <param name="number">The number of the error, <c>Err.Number</c>.</param>
    /// <param name="location">Where it is raised: the call's site (<see cref="Runtime.Abstract.Execution.ExternalCallRequest.CallSite"/>).</param>
    /// <param name="verbose">What the library says of it, beyond the description; <see cref="string.Empty"/> for nothing.</param>
    /// <returns>The error, for the call to return.</returns>
    RuntimeSemanticsEvaluationResult Error(int number, SourceLocation location, string verbose);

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
