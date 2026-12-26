using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Semantics;
using System.Text.Json.Nodes;

namespace RDCore.SDK.Runtime.Hosting;

/// <summary>
/// The JSON Schemas of what a host gives and receives when it invokes a procedure of a composed program (<see cref="IComposedProgram.JsonSchemasAsync"/>):
/// each parameter's, and the returned value's, by <see cref="JsonSchemaSet"/>.
/// </summary>
/// <param name="procedureOf">
/// The procedure of the program that a module and a procedure name, as an invocation names them (<see cref="ProgramInvocation"/>), with its parameters and its
/// type as the binding has them; <see langword="null"/> for a name that names none.
/// </param>
/// <param name="classModuleOf">The class module of the program that declares a class type (<see cref="JsonSchemaSet"/>).</param>
/// <param name="referencePrefix">What a reference to a definition is, before its name (<see cref="JsonSchemaSet"/>).</param>
public sealed class ProgramJsonSchemas(
    Func<string, string, VBTypeMemberSymbol?> procedureOf, Func<VBClassType, VBClassModuleSymbol?> classModuleOf, string referencePrefix)
{
    private readonly JsonSchemaSet _schemas = new(classModuleOf, referencePrefix);

    /// <summary>
    /// The definition of each class of the workspace that a signature refers to, by name, in the order the signatures reached them
    /// (<see cref="JsonSchemaSet.Definitions"/>).
    /// </summary>
    public IReadOnlyDictionary<string, JsonObject> Definitions => _schemas.Definitions;

    /// <summary>
    /// The JSON Schemas of a procedure's parameters and of its value; a class they reach is added to <see cref="Definitions"/>.
    /// </summary>
    /// <param name="module">The name of the module, as an invocation names it.</param>
    /// <param name="procedure">The name of the procedure, as an invocation names it.</param>
    /// <returns>
    /// The procedure's signature; <see langword="null"/> when the names name no <c>Sub</c>, <c>Function</c> or <c>Property Get</c> of the program.
    /// </returns>
    public ProcedureJsonSchema? SignatureOf(string module, string procedure)
    {
        var symbol = procedureOf(module, procedure);
        if (symbol is not (VBProcedureMemberSymbol or VBFunctionMemberSymbol or VBPropertyGetMemberSymbol))
        {
            return null;
        }

        // a ParamArray is given no argument: an argument that names it is refused.
        var parameters = MemberParameters.WithoutMe(MemberParameters.Of(symbol)).Where(parameter => parameter is not ParamArrayParameterSymbol)
            .Select(parameter =>
            {
                var (typeKind, isArray) = DeclaredTypeKinds.Of(parameter.ResolvedType);
                return new ParameterJsonSchema(parameter.Name, _schemas.SchemaOf(parameter.ResolvedType), parameter.IsOptional)
                {
                    TypeKind = typeKind,
                    IsArray = isArray,
                    TypeLibrary = DeclaredTypeKinds.LibraryOf(parameter.ResolvedType),
                };
            });
        return new ProcedureJsonSchema([.. parameters], symbol is VBProcedureMemberSymbol ? null : _schemas.SchemaOf(symbol.ResolvedType))
        {
            ValueTypeLibrary = DeclaredTypeKinds.LibraryOf(symbol.ResolvedType),
        };
    }
}

/// <summary>
/// The JSON Schemas of what a host gives and receives when it invokes a procedure (<see cref="ProgramJsonSchemas.SignatureOf"/>).
/// </summary>
/// <param name="Parameters">The parameters an invocation can name, in the order the procedure declares them: all but a <c>ParamArray</c>.</param>
/// <param name="Value">
/// The schema of the value a <c>Function</c> or a <c>Property Get</c> returns; <see langword="null"/> for a <c>Sub</c>, and for a type no JSON value
/// converts to.
/// </param>
public sealed record class ProcedureJsonSchema(IReadOnlyList<ParameterJsonSchema> Parameters, JsonObject? Value)
{
    /// <summary>
    /// The name of the library, or of the referenced project, that declares the class a <c>Function</c> or a <c>Property Get</c> returns, or the class of
    /// the elements of the array it returns (<see cref="DeclaredTypeKinds.LibraryOf"/>). <see langword="null"/> for a class of the project itself, for a
    /// type that is not a class, for one that did not resolve, and for a <c>Sub</c>.
    /// </summary>
    public string? ValueTypeLibrary { get; init; }
}

/// <summary>
/// The JSON Schema of the argument a parameter is given (<see cref="ProcedureJsonSchema.Parameters"/>).
/// </summary>
/// <param name="Name">The parameter's name, as the procedure declares it.</param>
/// <param name="Schema">The schema of its argument (<see cref="JsonSchemaSet.SchemaOf"/>); <see langword="null"/> for a type no JSON value converts to.</param>
/// <param name="IsOptional">Whether it is <c>Optional</c>: an invocation can give it no argument.</param>
public sealed record class ParameterJsonSchema(string Name, JsonObject? Schema, bool IsOptional)
{
    /// <summary>
    /// The kind of the parameter's declared type, or of its elements' type for an array (<see cref="DeclaredTypeKinds.Of"/>). An interface is a class module,
    /// so its kind is <see cref="DeclaredTypeKind.Class"/>, as is that of a library's class. <see langword="null"/> for a type that did not resolve: its
    /// kind is not known, which is never "not a class". <see cref="Schema"/> does not tell the kind: an <c>Object</c> and a <c>Scripting.Dictionary</c> have
    /// the same one.
    /// </summary>
    public DeclaredTypeKind? TypeKind { get; init; }

    /// <summary>
    /// Whether the parameter is declared as an array, in which case <see cref="TypeKind"/> is that of its elements. It is <see langword="true"/> for an
    /// array of a type that did not resolve, too.
    /// </summary>
    public bool IsArray { get; init; }

    /// <summary>
    /// The name of the library, or of the referenced project, that declares the class of the parameter's declared type, or of its elements' type for an
    /// array (<see cref="DeclaredTypeKinds.LibraryOf"/>). <see langword="null"/> for a class of the project itself, for a type that is not a class, and
    /// for one that did not resolve.
    /// </summary>
    public string? TypeLibrary { get; init; }
}
