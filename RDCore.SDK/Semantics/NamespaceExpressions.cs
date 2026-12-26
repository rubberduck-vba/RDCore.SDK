using RDCore.SDK.Model;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Runtime.Abstract.Execution;

namespace RDCore.SDK.Semantics;

/// <summary>
/// Recognizing the expressions that name a project or a procedural module rather than a value
/// (<strong>MS-VBAL §5.6.12</strong>): the left-hand side of <c>Strings.LenB</c>, and of <c>VBA.Strings.LenB</c>.
/// </summary>
/// <remarks>
/// Such an expression is a namespace. It has no value to evaluate and no declared type, and a member access on it
/// resolves the member in the namespace (<see cref="ISymbolResolver.ResolveMember"/>) instead of looking it up among
/// the members of a value's type. Which of the two a left-hand side is has to be settled by what it resolves to,
/// from the scope it is written in, and the answer is the same whether the question is asked while compiling the
/// expression or while running it, so it is answered here once.
/// <para>
/// RD-VBA adds a third kind to <strong>MS-VBAL §5.6.12</strong>, as Visual Basic 6.0 has it: in the code of a module built on a library's class
/// (<see cref="VBClassModuleSymbol.BaseClass"/>), the name of that class qualifies its members, <c>UserControl.BackColor</c> in a UserControl's. It is
/// what the resolver binds the simple name to (<see cref="ISymbolResolver.ResolveValue"/>); no other class module qualifies a member.
/// </para>
/// </remarks>
public static class NamespaceExpressions
{
    /// <summary>
    /// The project, the procedural module or the base class <paramref name="expression"/> names, when it names one.
    /// </summary>
    /// <remarks>
    /// Classification is by what the name resolves to, so whatever is nearer than a module of that name (a local, a
    /// parameter, a variable of the module) is what the name means, as it is anywhere else. A member access whose own
    /// left-hand side is a namespace is one too, when its member is a project or a module: <c>VBA.Strings</c> in
    /// <c>VBA.Strings.LenB</c>. A base class is named by a simple name only: <c>VBA.Collection</c> is not a namespace.
    /// </remarks>
    /// <param name="resolver">The resolver names are bound by.</param>
    /// <param name="expression">The left-hand side of a member access.</param>
    /// <param name="scope">The <see cref="Uri"/> of the symbol the expression is written in.</param>
    /// <returns>
    /// The <see cref="VBProjectSymbol"/>, the <see cref="VBStandardModuleSymbol"/> or, for the base class, the <see cref="VBClassModuleSymbol"/> it names, or
    /// <see langword="null"/>.
    /// </returns>
    public static Symbol? NamespaceOf(this ISymbolResolver resolver, ExpressionNode expression, Uri scope)
    {
        switch (expression)
        {
            case SimpleNameExpressionNode name:
                // a class is a value name only as the base class of the module (ISymbolResolver.ResolveValue): a default instance is a variable.
                return resolver.ResolveValue(name, ScopeKind.Local, scope).Symbol is { } named && (IsNamespace(named) || named is VBClassModuleSymbol)
                    ? named
                    : null;

            case MemberAccessExpressionNode { Owner: { } owner } access:
                return resolver.NamespaceOf(access, resolver.NamespaceOf(owner, scope), scope);

            default:
                return null;
        }
    }

    /// <summary>
    /// The project or procedural module a member access names, given the namespace its owner names: one step of
    /// <see cref="NamespaceOf(ISymbolResolver, ExpressionNode, Uri)"/>, for a caller that already has the owner's answer.
    /// </summary>
    /// <remarks>
    /// <strong>MS-VBAL §5.6.12</strong>: the member of a project is a procedural module of it or, when the project is the
    /// enclosing one, a referenced project as well, so <c>Enclosing.OtherProject.Module</c> is a chain of three namespaces
    /// and its depth is not bounded by two. A caller that binds a chain from its root carries each owner's answer to the member
    /// access written on it, and resolves one member per level; asking <see cref="NamespaceOf(ISymbolResolver, ExpressionNode, Uri)"/>
    /// of every level resolves the whole chain below it again each time.
    /// </remarks>
    /// <param name="resolver">The resolver names are bound by.</param>
    /// <param name="access">The member access to classify.</param>
    /// <param name="ownerNamespace">What the owner of <paramref name="access"/> names, or <see langword="null"/> when it names none.</param>
    /// <param name="scope">The <see cref="Uri"/> of the symbol the expression is written in.</param>
    /// <returns>
    /// The <see cref="VBProjectSymbol"/> or <see cref="VBStandardModuleSymbol"/> the member names, or <see langword="null"/>
    /// when <paramref name="ownerNamespace"/> is <see langword="null"/> or the member is not a namespace.
    /// </returns>
    public static Symbol? NamespaceOf(this ISymbolResolver resolver, MemberAccessExpressionNode access, Symbol? ownerNamespace, Uri scope)
        => ownerNamespace is not null && resolver.ResolveMember(ownerNamespace, access.Member, scope).Symbol is { } member && IsNamespace(member)
            ? member
            : null;

    /// <summary>
    /// Whether <paramref name="symbol"/> is a namespace: a project, or a procedural module.
    /// </summary>
    /// <remarks>
    /// A class module is not one: its members are reached through an instance of it. The base class of the module that names it qualifies its members all the
    /// same, which depends on where the name is written: <see cref="NamespaceOf(ISymbolResolver, ExpressionNode, Uri)"/> answers it.
    /// </remarks>
    /// <param name="symbol">The symbol to classify.</param>
    public static bool IsNamespace(Symbol symbol) => symbol is VBProjectSymbol or VBStandardModuleSymbol;
}
