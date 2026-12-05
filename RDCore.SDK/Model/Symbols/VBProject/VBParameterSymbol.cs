using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.AST.Abstract;

namespace RDCore.SDK.Model.Symbols.VBProject;

/// <summary>
/// Represents a parameter symbol.
/// </summary>
/// <param name="WorkspaceRoot">The workspace root for this symbol. For an external project or library, this should be different than the user's project workspace.</param>
/// <param name="ParentUri">The <c>Uri</c> of the parent symbol.</param>
/// <param name="Name">The identifier name of the symbol.</param>
/// <param name="Range">A <c>Range</c> pointing to the document location that belongs to this symbol.</param>
/// <param name="SelectionRange">A <c>Range</c> pointing to the document location that should be selected when navigating to this symbol.</param>
/// <param name="ParameterKind">Describes how an argument is passed to this parameter.</param>
/// <param name="ResolvedType">The resolved type of the symbol, if available. <c>VBUnknownType</c> otherwise.</param>
/// <param name="IsOptional"><c>true</c> if the parameter has an <c>Optional</c> token.</param>
/// <param name="DefaultValue">
/// The parameter's own <c>&lt;default-value&gt;</c> clause (<strong>MS-VBAL §5.3.1.5</strong>): a
/// constant expression, exactly as a <c>Const</c> declaration's own is, and reduced to a value the same
/// way and in the same place. <c>null</c> when <see cref="IsOptional"/> is <c>true</c> but no default
/// was specified: an unmapped call-site argument then falls back to <see cref="BoundTypedSymbol.ResolvedType"/>'s own
/// default value instead (<strong>MS-VBAL §5.3.1.11</strong>).
/// </param>
public record VBParameterSymbol(Uri WorkspaceRoot, Uri ParentUri, string Name, SourceRange Range, SourceRange SelectionRange, ParameterKind ParameterKind, VBType ResolvedType, bool IsOptional = false, ExpressionNode? DefaultValue = null)
    : VBLocalVariableSymbol(WorkspaceRoot, ParentUri, Name, ScopeKind.Local, Range, SelectionRange, ResolvedType: ResolvedType)
{
    /// <summary>
    /// <c>true</c> for the implicit <c>Me</c> parameter that a class's <c>Sub</c>, <c>Function</c> and <c>Property</c> have as their parameter 0
    /// (<strong>MS-VBAL §5.6.11</strong>, Instance Expressions), which the call gives and no declaration writes; an <c>Event</c> and a <c>Declare</c>
    /// have none. Set only by <see cref="ImplicitMe"/>. The name is not how it is found: a foreign name, <c>[Me]</c>, declares a parameter named
    /// <c>Me</c> that is not this one.
    /// </summary>
    public bool IsImplicitMe { get; private init; }

    /// <summary>
    /// Creates the implicit <c>Me</c> parameter of an instance member: a <see cref="ParameterKind.ImplicitByRef"/> parameter named <c>Me</c>, of the
    /// object the call is dispatched on, with <see cref="IsImplicitMe"/> set. Every place that gives a member its <c>Me</c> creates it here.
    /// </summary>
    /// <param name="workspaceRoot">The workspace root for the symbol.</param>
    /// <param name="parentUri">The <c>Uri</c> of the member the parameter belongs to.</param>
    /// <param name="range">The document location of the symbol, as the member's own; <see cref="SourceRange.Empty"/> when there is no source.</param>
    public static VBParameterSymbol ImplicitMe(Uri workspaceRoot, Uri parentUri, SourceRange range)
        => new(workspaceRoot, parentUri, Tokens.Me, range, range, ParameterKind.ImplicitByRef, VBObjectType.TypeInfo) { IsImplicitMe = true };
}

/// <summary>
/// A <c>ParamArray</c> parameter: <strong>MS-VBAL §5.3.1.5</strong> declares it a resizable array of <c>Variant</c>, which every argument from where it is on
/// is collected into, bounds 0 to the count less one.
/// </summary>
/// <remarks>
/// Being resizable, it is let-assigned another array as a resizable array variable is (<strong>MS-VBAL §5.5.1.2.7</strong>): <c>Args = Array(1)</c> runs.
/// It keeps the dimensions the call gave it: <c>ReDim</c>, <c>ReDim Preserve</c> and <c>Erase</c> of it are "Invalid ParamArray use" (MS-VBA, observed in
/// Excel), as is passing it to a <c>ByRef</c> parameter. Writing an element is allowed.
/// </remarks>
/// <param name="WorkspaceRoot">The workspace root for this symbol. For an external project or library, this should be different than the user's project workspace.</param>
/// <param name="ParentUri">The <c>Uri</c> of the parent symbol.</param>
/// <param name="Name">The identifier name of the symbol.</param>
/// <param name="Range">A <c>Range</c> pointing to the document location that belongs to this symbol.</param>
/// <param name="SelectionRange">A <c>Range</c> pointing to the document location that should be selected when navigating to this symbol.</param>
/// <param name="ParameterKind">
/// Describes how an argument is passed to this parameter: <see cref="ParameterKind.ImplicitByRef"/>. <strong>MS-VBAL §5.3.1.5</strong> declares a param array with
/// no parameter mechanism, and its elements are "byref" positional parameters of declared type <c>Variant</c>; a mechanism written on one is a syntax error.
/// </param>
public record ParamArrayParameterSymbol(Uri WorkspaceRoot, Uri ParentUri, string Name, SourceRange Range, SourceRange SelectionRange, ParameterKind ParameterKind)
    : VBParameterSymbol(WorkspaceRoot, ParentUri, Name, Range, SelectionRange, ParameterKind, VBResizableArrayType.TypeInfo, IsOptional: false)
{ }
