using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;
using System.Collections.Immutable;

namespace RDCore.SDK.Model.Types.Complex;

/// <summary>
/// Represents any <c>Enum</c> type.
/// </summary>
/// <remarks>
/// <para>
/// An enumeration is the same type each time its declaration is read: two are equal when their symbols have the same address
/// (<see cref="Symbols.Abstract.Symbol.SemanticId"/>), and nothing else is compared. A value of either is a <c>Long</c>
/// (<strong>MS-VBAL §5.2.3.4</strong>), which an edit of the constants does not change.
/// </para>
/// <para>
/// So two equal types can have different <see cref="Members"/>: constants added, removed or given another value. Code that must know whether the constants
/// changed compares the <see cref="Members"/> themselves, by name and by <see cref="VBEnumConstMemberSymbol.DeclaredValue"/> in a workspace, or
/// <see cref="SymbolProperties.EnumValue"/> in a library. A workspace member's expression can name a constant declared elsewhere, whose edit changes the
/// member's value and not its <see cref="VBEnumConstMemberSymbol.DeclaredValue"/>.
/// </para>
/// <para>
/// A set or a dictionary keyed by the type can keep the older of two equal types and its members. So can an immutable dictionary whose <c>SetItem</c> is
/// given a value equal to the one it holds, where that comparison reaches the type.
/// </para>
/// </remarks>
public sealed record class VBEnumType : VBType, IVBMemberOwnerType
{
    /// <summary>
    /// Creates the type of an enumeration, named as its symbol.
    /// </summary>
    /// <param name="symbol">The symbol of the enumeration's declaration.</param>
    /// <param name="members">
    /// Its constants; none when <see langword="null"/>, for a type whose members are given later (<see cref="WithMembers"/>). A declared enumeration has at
    /// least one (<strong>MS-VBAL §5.2.3.4</strong>).
    /// </param>
    /// <param name="isHidden">Whether the type has no specified semantics, as an internal type of a library.</param>
    public VBEnumType(Symbol symbol, IEnumerable<VBEnumConstMemberSymbol>? members = null, bool isHidden = false)
        : base(symbol.Name, isHidden)
    {
        Symbol = symbol;
        Members = [.. (members ?? []).Cast<VBTypeMemberSymbol>()];
    }

    /// <summary>
    /// The symbol of the enumeration's declaration.
    /// </summary>
    public Symbol Symbol { get; init; }

    private static readonly Lazy<VBLongValue> _defaultValue = new(() => VBLongType.Zero, LazyThreadSafetyMode.PublicationOnly);
    public override VBTypedValue DefaultValue => _defaultValue.Value;

    /// <summary>
    /// A value of an enumeration type is a <c>Long</c> (<strong>MS-VBAL §5.2.3.4</strong>): what a variable declared as the enumeration holds is stored as one.
    /// </summary>
    public override VBTypedValue CreateValue(IBindingHandle handle) => new VBLongValue(handle);

    /// <summary>
    /// The declared type <paramref name="type"/> gives a declaration whose <c>As</c> clause names it: <c>Long</c> for an enumeration (<strong>MS-VBAL
    /// §5.2.3.4</strong>: "the meaning is the same as if the enum name was replaced with the declared type Long"), and any other type itself.
    /// </summary>
    /// <remarks>
    /// So an enumeration and <c>Long</c>, or two enumerations, are the same declared type where two declared types are matched: an event handler's
    /// parameters and its event's (§5.3.1.8), an implemented name declaration's and its interface member's (§5.3.1.9), and a <c>ByRef</c> parameter and
    /// the variable it is given (§5.3.1.11), by a call or by a <c>RaiseEvent</c> (§5.4.2.20). An <c>Integer</c> and a <c>Long</c> are not. Only the type
    /// itself is mapped, not an array's element type: an array of an enumeration is not an array of <c>Long</c> here.
    /// </remarks>
    /// <param name="type">The type an <c>As</c> clause names.</param>
    public static VBType AsDeclaredType(VBType type) => type is VBEnumType ? VBLongType.TypeInfo : type;

    public ImmutableArray<VBTypeMemberSymbol> Members { get; init; }
    ImmutableArray<VBDeferredTypeMemberSymbol> IVBMemberOwnerType.DeferredMembers { get; init; } = [];
    public IVBMemberOwnerType WithMembers(IEnumerable<VBTypeMemberSymbol> members) => this with { Members = [.. members] };

    /// <summary>
    /// Whether <paramref name="other"/> is the type of the same declaration: its <see cref="Symbol"/> has the address of this one's
    /// (<see cref="Symbols.Abstract.Symbol.SemanticId"/>).
    /// </summary>
    /// <param name="other">The other enumeration type.</param>
    /// <returns><see langword="true"/> when both are of one declaration, whatever their <see cref="Members"/>.</returns>
    public bool Equals(VBEnumType? other) => other is not null && Symbol.SemanticId == other.Symbol.SemanticId;

    /// <inheritdoc/>
    public override int GetHashCode() => Symbol.SemanticId.GetHashCode();
}
