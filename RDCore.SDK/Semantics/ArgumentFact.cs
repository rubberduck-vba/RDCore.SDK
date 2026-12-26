using RDCore.SDK.Model;
using RDCore.SDK.Model.AST.Abstract;

namespace RDCore.SDK.Semantics;

/// <summary>
/// What the program has for the name an argument's text writes.
/// </summary>
/// <param name="IsFound">Whether the program has what the text names.</param>
public sealed record class TextNameLookup(bool IsFound)
{
    /// <summary>
    /// For a name that is not found, the one name of the program near it, as the text would write it; <see langword="null"/> when none or several are.
    /// </summary>
    public string? Closest { get; init; }

    /// <summary>
    /// The class the argument provides, when it is known not to be the type that <see cref="RDCore.SDK.Runtime.Libraries.ParameterTextName.GivesTypeOf"/>
    /// asks for, nor to implement it; <see langword="null"/> when it fits, and when that is not known.
    /// </summary>
    public string? OtherType { get; init; }
}

/// <summary>
/// An argument of a call, and the parameter it is mapped to (<strong>MS-VBAL §5.3.1.11</strong>): what the procedure called declares of the parameter, so
/// that what the argument is given to can be read without the procedure's declaration, which may be in another module or in a library.
/// </summary>
/// <remarks>
/// A fact is stated for each argument the static pass maps to a parameter of a procedure it knows: a call of a procedure of the project, of a library or of a
/// <c>Declare</c>, by its name, qualified, or as a member of an object of a known class. A call bound late, an index of an array, and an argument that maps to
/// no parameter have none.
/// </remarks>
/// <param name="Argument">
/// The argument, as the argument list writes it: a <c>ByVal</c> argument is the <c>ByVal</c> expression, and a named argument the value it names, not the
/// <c>name:=</c> around it.
/// </param>
/// <param name="Parameter">The address of the parameter.</param>
/// <param name="Mechanism">
/// How the parameter is declared to take its argument (<strong>MS-VBAL §5.3.1.5</strong>): <c>ByVal</c> (<see cref="ParameterKind.ExplicitByVal"/>),
/// <c>ByRef</c> (<see cref="ParameterKind.ExplicitByRef"/>), or neither. A parameter declared with neither is passed by reference
/// (<see cref="ParameterKind.ImplicitByRef"/>), except the value parameter of a <c>Property Let</c> or <c>Property Set</c>, which is passed by value
/// (<see cref="ParameterKind.ImplicitByVal"/>). A parameter of a library's procedure is <see cref="ParameterKind.ExplicitByRef"/> where the type library
/// declares it by reference, and <see cref="ParameterKind.ExplicitByVal"/> otherwise.
/// </param>
/// <param name="ParameterType">
/// The name of the parameter's declared type; the name of the unknown type for a parameter declared <c>As Any</c>, and for one whose type did not resolve.
/// <c>Array</c> for an array and for a <c>ParamArray</c>, whose elements' type <see cref="ArgumentFact.ParameterDeclaredType"/> names.
/// </param>
/// <param name="IsOptional">Whether the parameter is declared <c>Optional</c>.</param>
/// <param name="HasDefaultValue">Whether the parameter is declared with a default value (<c>Optional n As Long = 1</c>).</param>
/// <param name="IsParamArray">Whether the parameter is a <c>ParamArray</c>, which takes this argument and every one after it.</param>
/// <param name="IsExternal">Whether the procedure called is declared by a <c>Declare</c> statement (<strong>MS-VBAL §5.2.3.5</strong>).</param>
/// <param name="IsLibrary">
/// Whether the procedure called is a member of a library: the standard library, or a library the project references. A <c>Declare</c>d procedure is
/// declared in the project, and is not one.
/// </param>
public sealed record class ArgumentFact(
    SyntaxNodeId Argument,
    Uri Parameter,
    ParameterKind Mechanism,
    string ParameterType,
    bool IsOptional,
    bool HasDefaultValue,
    bool IsParamArray,
    bool IsExternal,
    bool IsLibrary)
{
    /// <summary>
    /// Whether the parameter is meant to be given a constant expression (<strong>MS-VBAL §5.6.16</strong>): a parameter of a library's member whose
    /// description says so (<see cref="RDCore.SDK.Runtime.Libraries.ParameterDescription.IsConstant"/>, <see cref="Model.Symbols.Abstract.SymbolProperties.ConstantOnly"/>).
    /// <see langword="false"/> unless the static pass says otherwise.
    /// </summary>
    public bool IsConstantOnly { get; init; }

    /// <summary>
    /// Whether the argument is a constant expression (<strong>MS-VBAL §5.6.16</strong>), as the static pass decides it: literals, constants, enumeration
    /// members and the operators over them, among others. The static pass may decide it only where <see cref="IsConstantOnly"/> is <see langword="true"/>;
    /// elsewhere <see langword="false"/> says nothing of the argument.
    /// </summary>
    public bool IsConstantExpression { get; init; }

    /// <summary>
    /// The name of the parameter's declared type, or of its elements' type for an array (<see cref="DeclaredTypeKinds.NameOf"/>): <c>Variant</c> for a
    /// <c>ParamArray</c>. <see langword="null"/> when the host does not say.
    /// </summary>
    public string? ParameterDeclaredType { get; init; }

    /// <summary>
    /// Whether the parameter is declared as an array or as a <c>ParamArray</c> (<strong>MS-VBAL §5.3.1.5</strong>); <see langword="null"/> when not
    /// known, which is never "no".
    /// </summary>
    public bool? ParameterIsArray { get; init; }

    /// <summary>
    /// Whether the parameter's declared type, or its elements' type for an array, is <c>LongPtr</c> (<see cref="DeclaredTypeKinds.IsLongPtr"/>);
    /// <see langword="null"/> when not known, which is never "no".
    /// </summary>
    public bool? ParameterIsLongPtr { get; init; }

    /// <summary>
    /// What the argument's text names; <see langword="null"/> when its parameter names nothing
    /// (<see cref="RDCore.SDK.Runtime.Libraries.ParameterDescription.TextName"/>), or when the host cannot tell, which is never "not found".
    /// </summary>
    public TextNameLookup? TextNameLookup { get; init; }
}
