using RDCore.SDK.Model.Symbols.Abstract;

namespace RDCore.SDK.Runtime.Libraries;

/// <summary>
/// The member of a library a call is made to, as the key the member carries as <see cref="SymbolProperties.ExternalTarget"/> names it:
/// <c>Library.Owner.Member/kind</c>, read by <see cref="LibrarySymbolReader.TryParseExternalTarget"/> in the format
/// <see cref="LibrarySymbolReader.ExternalTargetOf(LibraryDescription, ClassDescription, MemberDescription)"/> writes.
/// </summary>
/// <param name="Library">The name of the library.</param>
/// <param name="Owner">The name of the module or the class that declares the member.</param>
/// <param name="Member">The name of the member.</param>
/// <param name="Kind">Which member of that name: a method, or one accessor of a property.</param>
public sealed record class ExternalLibraryTarget(string Library, string Owner, string Member, ExternalTargetKind Kind)
{
    /// <summary>
    /// Whether the member is one of <paramref name="library"/>'s, by its name compared without regard to case, as VBA compares names.
    /// </summary>
    /// <param name="library">The name of a library.</param>
    /// <returns><see langword="true"/> when the member is declared by that library.</returns>
    public bool Is(string library) => string.Equals(Library, library, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Which member of its name an external target is (<see cref="ExternalLibraryTarget.Kind"/>): the accessors of a property share their name.
/// </summary>
public enum ExternalTargetKind
{
    /// <summary>
    /// A <c>Sub</c> or a <c>Function</c>, written <c>method</c>.
    /// </summary>
    Method,

    /// <summary>
    /// A <c>Property Get</c>, written <c>get</c>.
    /// </summary>
    Get,

    /// <summary>
    /// A <c>Property Let</c>, written <c>let</c>.
    /// </summary>
    Let,

    /// <summary>
    /// A <c>Property Set</c>, written <c>set</c>.
    /// </summary>
    Set,
}
