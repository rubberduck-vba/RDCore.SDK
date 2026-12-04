using RDCore.SDK.Model;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Libraries;
using RDCore.SDK.Runtime.Shared;
using RDCore.SDK.Semantics;
using System.Diagnostics.CodeAnalysis;

namespace RDCore.SDK.Extensibility.Libraries;

/// <summary>
/// One call to the provider of an extension's library (<see cref="IExternalCallProvider.Dispatch"/>), read as the member it is made to declares it: the
/// member, the receiver of a class member's call, each argument as its parameter declares it, and the run-time errors a library raises for a call it cannot
/// make.
/// </summary>
/// <remarks>
/// An argument is found by its position among the member's parameters. A member of a library class takes its receiver, <c>Me</c>, as its first parameter, so
/// its own parameters start at position 1; a procedure of a library module has no receiver, and its parameters start at 0.
/// </remarks>
public sealed class ExtensionCall
{
    // the errors a library raises for an argument a procedure does not take, and for a member an object does not have.
    private const int InvalidProcedureCallOrArgument = 5;
    private const int ObjectDoesNotSupportThisPropertyOrMethod = 438;

    private readonly IRuntimeSymbolResolver _resolver;
    private readonly IExtensionRuntime _runtime;

    /// <summary>
    /// Reads a call to the provider of a library.
    /// </summary>
    /// <param name="request">The call, as the provider is given it.</param>
    /// <param name="resolver">The resolver the provider is given with it, which reads an argument passed by reference.</param>
    /// <param name="runtime">The runtime of the library in the call's session (<see cref="IExtensionLibraryFactory.Create"/>).</param>
    public ExtensionCall(ExternalCallRequest request, IRuntimeSymbolResolver resolver, IExtensionRuntime runtime)
    {
        Request = request;
        _resolver = resolver;
        _runtime = runtime;
        Parameters = MemberParameters.Of(request.Member);
        Target = LibrarySymbolReader.TryParseExternalTarget(request.Member.GetProperty(SymbolProperties.ExternalTarget), out var target) ? target : null;
    }

    /// <summary>
    /// The call, as the provider is given it.
    /// </summary>
    public ExternalCallRequest Request { get; }

    /// <summary>
    /// The parameters of the member the call is made to, in the positions <see cref="Declared"/> and <see cref="Value"/> take: a class member's
    /// <c>Me</c> is at 0. Empty for a member that is not a procedure.
    /// </summary>
    public IReadOnlyList<VBParameterSymbol> Parameters { get; }

    /// <summary>
    /// The member of the library the call is made to; <see langword="null"/> for a member that is not a library's (<see cref="ExternalLibraryTarget"/>).
    /// </summary>
    public ExternalLibraryTarget? Target { get; }

    /// <summary>
    /// The receiver of a class member's call, <c>Me</c>, as the call gives it, for <see cref="IExtensionRuntime.TryUnwrap{T}"/>; <see langword="null"/> for
    /// a call of a module's procedure.
    /// </summary>
    public IRuntimeValue? Receiver
        => Parameters is [var first, ..] && MemberParameters.IsMe(first)
            && Request.Arguments.Length > 0
                ? Request.Arguments[0]
                : null;

    /// <summary>
    /// Gets the argument at <paramref name="position"/> as its parameter declares it: a <c>Variant</c> parameter's argument is the <c>Variant</c>, which
    /// an operator on two <c>Variant</c> values, such as a comparison (<strong>MS-VBAL §5.6.9.5</strong>), reads differently from the value it holds.
    /// </summary>
    /// <remarks>
    /// An argument passed by reference is the variable, and is read as the parameter declares it (<strong>MS-VBAL §5.3.1.11</strong>).
    /// </remarks>
    /// <param name="position">The position of the parameter among the member's.</param>
    /// <returns>
    /// The value, which for an omitted <c>Variant</c> argument is a <c>Variant</c> that holds <c>Missing</c>; <see langword="null"/> for a position the
    /// member has no parameter at.
    /// </returns>
    public VBTypedValue? Declared(int position)
    {
        if (position < 0 || position >= Request.Arguments.Length || position >= Parameters.Count)
        {
            return null;
        }

        var argument = Request.Arguments[position];
        var declared = Parameters[position].ResolvedType;
        while (argument is VBRuntimeReference reference && _resolver.TryRead(reference, declared, out var cell))
        {
            argument = cell.Value;
        }

        return declared.CreateValue(new ValueBindingHandle(argument));
    }

    /// <summary>
    /// Gets the argument at <paramref name="position"/> as its parameter declares it (<see cref="Declared"/>), and a <c>Variant</c> argument as the value
    /// it holds, through every <c>Variant</c> that holds another.
    /// </summary>
    /// <param name="position">The position of the parameter among the member's.</param>
    /// <returns>
    /// The value; <see langword="null"/> for an argument that is omitted (<c>Missing</c>), and for a position the member has no parameter at.
    /// </returns>
    public VBTypedValue? Value(int position)
    {
        // a Variant holds a value of another type, which may itself be a Variant's: the provider is given the value at the end of them.
        var value = Declared(position);
        while (value is VBVariantValue variant)
        {
            value = variant.TypedValue;
        }

        return value is VBMissingValue ? null : value;
    }

    /// <summary>
    /// Gets the argument at <paramref name="position"/>, let-coerced to <paramref name="type"/> as an assignment to a variable of that declared type is
    /// (<strong>MS-VBAL §5.5.1.2</strong>).
    /// </summary>
    /// <param name="position">The position of the parameter among the member's.</param>
    /// <param name="type">The declared type to coerce the argument to.</param>
    /// <returns>
    /// The coerced value, or the run-time error the coercion raises (6 Overflow, 13 Type mismatch); <see langword="null"/> for an argument that is omitted.
    /// </returns>
    public RuntimeSemanticsEvaluationResult? Coerce(int position, VBType type)
        => Value(position) switch
        {
            null => null,
            var value when value.TypeInfo == type => RuntimeSemanticsEvaluationResult.Success(value),
            var value => _runtime.LetCoerce(value, type),
        };

    /// <summary>
    /// Gets the library's own object that the argument at <paramref name="position"/> is (<see cref="IExtensionRuntime.TryUnwrap{T}"/>).
    /// </summary>
    /// <typeparam name="T">The type of handle the call expects.</typeparam>
    /// <param name="position">The position of the parameter among the member's.</param>
    /// <param name="handle">The handle; <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <returns>
    /// <see langword="false"/> for an argument that is omitted or <c>Nothing</c>, that is an object of another library or of RD-VBA, or whose handle is not
    /// a <typeparamref name="T"/>.
    /// </returns>
    public bool TryHandle<T>(int position, [NotNullWhen(true)] out T? handle) where T : class
    {
        if (Value(position) is VBObjectValue held && !held.IsNothing())
        {
            return _runtime.TryUnwrap(new VBRuntimeValue<VBRuntimeObjectId>(held.Value), out handle);
        }

        handle = null;
        return false;
    }

    /// <summary>
    /// Gets run-time error 5, <em>Invalid procedure call or argument</em>, for an argument the member does not take.
    /// </summary>
    /// <param name="detail">What is wrong with the argument, which the error's verbose text gives after the call.</param>
    /// <returns>The error, for the call to return.</returns>
    public RuntimeSemanticsEvaluationResult InvalidArgument(string detail)
        => _runtime.Error(InvalidProcedureCallOrArgument, Request.CallSite, $"{Request.Describe()}: {detail}");

    /// <summary>
    /// Gets run-time error 438, <em>Object doesn't support this property or method</em>, for a member the provider does not have.
    /// </summary>
    /// <returns>The error, for the call to return.</returns>
    public RuntimeSemanticsEvaluationResult NotSupported()
        => _runtime.Error(ObjectDoesNotSupportThisPropertyOrMethod, Request.CallSite, Request.Describe());
}
