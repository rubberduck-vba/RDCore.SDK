using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.Source;

namespace RDCore.SDK.Model.AST.Directives;

/// <summary>
/// A <c>DirectiveNode</c> representing an <c>Option</c> module directive.
/// </summary>
/// <param name="Identity">A unique identifier for this specific syntax node.</param>
/// <param name="SourceLocation">Where the node is written: its document <c>Uri</c> and <c>Range</c>.</param>
/// <param name="ModuleOption">The <c>ModuleOptions</c> value being configured.</param>
public record class ModuleOptionDirectiveNode(SyntaxNodeId Identity, SourceLocation SourceLocation, ModuleOptions ModuleOption)
    : DirectiveNode(Identity, SourceLocation, []);
