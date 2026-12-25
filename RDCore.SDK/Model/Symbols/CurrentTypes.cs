using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Runtime.Abstract.Execution;

namespace RDCore.SDK.Model.Symbols;

/// <summary>
/// The class a declaration is of, as the composition has it now.
/// </summary>
/// <remarks>
/// A declaration bound to a class of the workspace (<c>Dim o As Widget</c>) holds the class by its identity, and what the class declares - its members, its
/// default member (<strong>MS-VBAL §5.5.1.2.13</strong>) - is read from the class as it is when it is asked, not as it was when the declaration was bound: a
/// module listed before the class it uses is bound before the class is composed. A class of a source project that the enclosing project references
/// (<see cref="SymbolProperties.OfSourceProject"/>) is a class of the workspace too, found again by its library and its name. A class of a library project
/// (<see cref="SymbolProperties.IsOfALibraryProject"/>) is the library's from the start, and so is a type that is more than a class (a <c>Collection</c>).
/// </remarks>
public static class CurrentTypes
{
    /// <summary>
    /// The class of <paramref name="declared"/> as the composition has it now; <paramref name="declared"/> itself when there is nothing to resolve it in, it is
    /// a library project's, or the composition does not have it.
    /// </summary>
    /// <param name="resolver">The resolver names are bound by, as the composition has it now; <see langword="null"/> when there is none.</param>
    /// <param name="declared">The class a declaration was bound to.</param>
    /// <returns>The class to read members and the default member of.</returns>
    public static VBClassType Of(ISymbolResolver? resolver, VBClassType declared)
        => declared.IsNamed ? OfNamed(resolver, declared)
            : resolver is not null
            && declared.GetType() == typeof(VBClassType)
            && !SymbolProperties.IsOfALibraryProject(declared.Symbol)
            && VBProjectSymbol.ResolveClass(resolver, declared.Symbol) is { } current
            && !ReferenceEquals(current, declared.Symbol)
                ? VBClassType.Of(current) with { IsHidden = declared.IsHidden }
                : declared;

    // the type of a class an As clause names, as the caller's resolver has the class, or else the type itself, which asks its own.
    private static VBClassType OfNamed(ISymbolResolver? resolver, VBClassType declared)
        => resolver is not null && VBProjectSymbol.ResolveClass(resolver, declared.Identity) is { } current
            && current.Uri.AbsoluteUri == declared.Identity.Uri.AbsoluteUri
                ? declared.IsHidden ? VBClassType.FromClassModule(current) with { IsHidden = true } : VBClassType.FromClassModule(current)
                : declared;

    /// <summary>
    /// The user-defined type of <paramref name="declared"/> as the composition has it now, with the fields its declaration has bound; <paramref name="declared"/>
    /// itself when there is nothing to resolve it in, it is an external library's, or the composition no longer has it.
    /// </summary>
    /// <remarks>
    /// A type is declared before its fields are bound (<see cref="Platform.Components.DefineSymbolsParams.DeclareTypesOnly"/>): a declaration bound to it, in
    /// a module listed before the one that declares it, holds the type as it was declared, and a field of it that names another type not yet bound. The type
    /// is found again by its name in the module that declares it (<strong>MS-VBAL §5.2.3.3</strong>), as a member access reads its fields.
    /// </remarks>
    /// <param name="resolver">The resolver names are bound by, as the composition has it now; <see langword="null"/> when there is none.</param>
    /// <param name="declared">The user-defined type a declaration was bound to.</param>
    /// <returns>The type to read fields of.</returns>
    public static VBUserDefinedType Of(ISymbolResolver? resolver, VBUserDefinedType declared)
        => resolver is not null
            && declared.GetType() == typeof(VBUserDefinedType)
            && resolver.ResolveType(declared.Symbol.Name, ScopeKind.Global, declared.Symbol.ParentUri).Symbol is VBUserDefinedTypeMemberSymbol current
            && !ReferenceEquals(current, declared.Symbol)
                ? new VBUserDefinedType(current, current.Members)
                : declared;

    /// <summary>
    /// The type <paramref name="declared"/> is as the composition has it now: a class as <see cref="Of(ISymbolResolver?, VBClassType)"/> has it, a
    /// user-defined type as <see cref="Of(ISymbolResolver?, VBUserDefinedType)"/> has it, and a type whose name, qualified by a library, did not resolve when
    /// the declaration was read (<see cref="VBUnresolvedType"/>) as that library declares it; <paramref name="declared"/> itself for any other type, and for
    /// a name that still does not resolve.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A member of a library that is declared as a class of the libraries read with it has the type of that class
    /// (<see cref="Runtime.Libraries.LibrarySymbolReader"/>): there is nothing to resolve. A name is what a declaration has when the type it names was not
    /// known where the declaration was read: a class of a library that was not read with it, or a descriptor's type that its reader could not resolve
    /// (<see cref="Platform.Protocol.SymbolDescriptorReader"/>). A name qualified by a library is resolved in that library, and binds to the library's own
    /// type: neither the project nor the module that uses the declaration can declare a type that stands for it.
    /// </para>
    /// <para>
    /// A name that no library qualifies is not resolved: it stays a <see cref="VBUnresolvedType"/>, a type not known, and what is accessed on it is
    /// late-bound, even where the project declares a class of that name.
    /// </para>
    /// </remarks>
    /// <param name="resolver">The resolver names are bound by, as the composition has it now; <see langword="null"/> when there is none.</param>
    /// <param name="declared">The type a declaration was bound to.</param>
    /// <returns>The type to read members, the default member, or fields of.</returns>
    public static VBType Of(ISymbolResolver? resolver, VBType declared) => declared switch
    {
        VBClassType classType => Of(resolver, classType),
        VBUserDefinedType record => Of(resolver, record),
        VBUnresolvedType { DeclaredName: var name } when resolver is not null && Resolve(resolver, name) is { } resolved => resolved,
        _ => declared,
    };

    // a type name qualified by a library, as a type the library itself declares; null for a name no library qualifies, which no library declares.
    private static VBType? Resolve(ISymbolResolver resolver, string name)
    {
        var dot = name.IndexOf('.');
        if (dot <= 0
            || resolver.ResolveQualifier(name[..dot], ScopeKind.Global, StaticSymbol.GlobalUri).Symbol is not VBProjectSymbol library
            || !string.Equals(library.GetProperty(SymbolProperties.Library), name[..dot], StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var found = resolver.ResolveProjectType(library, name[(dot + 1)..]);
        return found.IsResolved ? DeclaredTypes.Of(found.Symbol) : null;
    }
}
