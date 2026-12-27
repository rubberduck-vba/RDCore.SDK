using RDCore.SDK.Model;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Runtime.Abstract.Execution;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text;

namespace RDCore.SDK.Model.Types.Complex;

/// <summary>
/// Represents a class type that can be consumed by VB code, not necessarily defined in user code.
/// </summary>
public record class VBClassType(VBClassModuleSymbol Symbol, ImmutableArray<VBTypeMemberSymbol> Members, bool IsHidden = false)
    : VBType(Symbol.Name, IsHidden), IVBMemberOwnerType
{
    // fields, not automatic properties, for Bind alone: it gives them to a type that members were declared as before its class was read.
    private VBClassModuleSymbol _symbol = Symbol;
    private ImmutableArray<VBTypeMemberSymbol> _members = Members;
    private VBType[] _supertypes = [VBObjectType.TypeInfo];
    private VBTypeMemberSymbol? _defaultMember;

    // set for the type of an As clause that names a class of the workspace (Named): what is asked of the type is asked of the class as this resolver has it
    // then, and the type holds only the class's name and address (_symbol), so a declaration keeps no version of the class reachable.
    private ISymbolResolver? _lookup;

    /// <summary>
    /// The class module the type is of.
    /// </summary>
    /// <remarks>
    /// The type of a class of the workspace that an <c>As</c> clause names (<see cref="DeclaredTypes.Resolve"/>) holds no class: this property,
    /// <see cref="Members"/>, <see cref="Supertypes"/> and <see cref="DefaultMember"/> give what the resolver that resolved the name has for the class when
    /// they are read. When it no longer has the class (it was removed, or its module is no longer a class), this is a class module of its name and address
    /// with no members, the type has no members, no default member and no supertype but <see cref="VBObjectType"/>.
    /// </remarks>
    public VBClassModuleSymbol Symbol { get => _lookup is null ? _symbol : Named() ?? _symbol; init { Hold(); _symbol = value; } }

    /// <summary>
    /// The members of the class's default interface, which a member access on an object of the class names (<strong>MS-VBAL §5.6.12</strong>).
    /// </summary>
    /// <remarks>
    /// The type of a member, of one of its parameters or of its result can be this class, or one that leads back to it (<c>Range.Cells</c> returns a
    /// <c>Range</c>). Code that follows these types keeps track of the classes it has visited.
    /// </remarks>
    public ImmutableArray<VBTypeMemberSymbol> Members
    {
        get => _lookup is null ? _members : Named() is { } named ? FromClassModule(named).Members : [];
        init { Hold(); _members = value; }
    }

    /// <summary>
    /// The type of a class that is known only by its name and its library: members can be declared as it, the class's own among them, before
    /// <see cref="Bind"/> makes it the type of the class.
    /// </summary>
    /// <param name="identity">A class module of the class's name and address, with no members.</param>
    /// <returns>A type with no members, no default member and no supertype but <see cref="VBObjectType"/>.</returns>
    internal static VBClassType Declare(VBClassModuleSymbol identity) => new(identity, []);

    /// <summary>
    /// The type an <c>As</c> clause holds for a class of the workspace (<see cref="DeclaredTypes.Resolve"/>): it holds the class's name and address,
    /// and asks <paramref name="lookup"/> for the class whenever the class is asked for.
    /// </summary>
    /// <param name="classModule">The class module the name resolved to.</param>
    /// <param name="lookup">What resolved the name, which is asked for the class at its address.</param>
    internal static VBClassType NamedBy(VBClassModuleSymbol classModule, ISymbolResolver lookup)
        => new(IdentityOf(classModule), []) { _lookup = lookup };

    // one for each version of a class, so that two types are equal when they were made from one version, as when they held it. The value is a copy of the
    // key that holds none of what the key declares, or the key would never be collected.
    private static VBClassModuleSymbol IdentityOf(VBClassModuleSymbol classModule)
        => Identities.GetValue(classModule, static symbol => symbol with { Members = [], DefaultInterfaceMembers = [], ImplementedInterfaces = [], ExcludedImplementedInterfaces = [] });

    private static readonly ConditionalWeakTable<VBClassModuleSymbol, VBClassModuleSymbol> Identities = new();

    // the class at an address as a resolver has it, or null when it has none there. It is asked with the scope ScopeKind.Instance and the class's own
    // address, which is how a resolver knows the question from the binding of a name (DeclaredTypes.Resolve).
    internal static VBClassModuleSymbol? At(ISymbolResolver resolver, VBClassModuleSymbol identity)
        => resolver.ResolveType(identity.Name, ScopeKind.Instance, identity.Uri).Symbol is VBClassModuleSymbol found
            && found.Uri.AbsoluteUri == identity.Uri.AbsoluteUri
                ? found
                : null;

    private VBClassModuleSymbol? Named() => At(_lookup!, _symbol);

    // makes the type hold what it gives now, so that one member of it can be given another value (with).
    private void Hold()
    {
        if (_lookup is not null)
        {
            (_symbol, _members, _supertypes, _defaultMember) = (Symbol, Members, Supertypes, DefaultMember);
            _lookup = null;
        }
    }

    // the class's name and address, without asking for the class.
    internal VBClassModuleSymbol Identity => _symbol;

    internal bool IsNamed => _lookup is not null;

    /// <summary>
    /// Makes this the type of <paramref name="classModule"/>: it has what <see cref="FromClassModule(VBClassModuleSymbol)"/> gives the type of a class, and
    /// is what that method returns for the class module.
    /// </summary>
    /// <remarks>
    /// This is the one change ever made to what a type holds. (What the type of a class of the workspace gives changes with the class, though the type
    /// does not: see <see cref="Symbol"/>.) The caller is the reader that declared the type (<see cref="Declare"/>), which binds it once, before it
    /// returns a symbol that holds it; nothing else has the type until then.
    /// </remarks>
    /// <param name="classModule">The class module, with its members and the interfaces it implements.</param>
    /// <returns><paramref name="classModule"/>.</returns>
    internal VBClassModuleSymbol Bind(VBClassModuleSymbol classModule)
    {
        var read = FromClassModule(classModule, [classModule.Uri.AbsoluteUri]);
        (_symbol, _members, _supertypes, _defaultMember) = (classModule, read.Members, read.Supertypes, read.DefaultMember);
        Built.AddOrUpdate(classModule, this);
        return classModule;
    }

    /// <summary>
    /// The hash code of the class's address: equal types are of one class.
    /// </summary>
    /// <remarks>
    /// The default member is left out, because it can return the class itself (<c>Range.Item</c>), or a class whose own default member returns this one.
    /// </remarks>
    public override int GetHashCode() => _symbol.SemanticId.GetHashCode();

    /// <summary>
    /// Whether two types are equal: they hold the same class module and members, or, for a type an <c>As</c> clause names a class of the workspace by,
    /// they are of the same version of the class.
    /// </summary>
    /// <param name="other">The other type.</param>
    public virtual bool Equals(VBClassType? other)
        => ReferenceEquals(this, other)
            || base.Equals(other)
            && (_lookup is null && other!._lookup is null
                ? EqualityComparer<VBClassModuleSymbol>.Default.Equals(_symbol, other._symbol) && _members.Equals(other._members)
                    && ReferenceEquals(_supertypes, other._supertypes) && EqualityComparer<VBTypeMemberSymbol?>.Default.Equals(_defaultMember, other._defaultMember)
                    && ((IVBMemberOwnerType)this).DeferredMembers.Equals(((IVBMemberOwnerType)other).DeferredMembers)
                : ReferenceEquals(_lookup is null ? IdentityOf(_symbol) : _symbol, other!._lookup is null ? IdentityOf(other._symbol) : other._symbol));

    /// <summary>
    /// Prints the type's name and its class's address for <see cref="object.ToString"/>.
    /// </summary>
    /// <remarks>
    /// The members are left out, because one can be declared as the class itself.
    /// </remarks>
    /// <param name="builder">What the text is appended to.</param>
    /// <returns><see langword="true"/>: something was printed.</returns>
    protected override bool PrintMembers(StringBuilder builder)
    {
        base.PrintMembers(builder);
        builder.Append(", Symbol = ").Append(Symbol.Uri);
        return true;
    }

    /// <summary>
    /// Builds the class's own default interface: its <c>Public</c>, implicitly-public, and
    /// <c>Friend</c> members, the surface visible to a member-access expression typed against this
    /// class, whether the reference is <c>Me</c> or any other variable declared as this class.
    /// <c>Friend</c> counts as visible here because only a class of the enclosing project has <c>Friend</c> members: every member of a
    /// referenced library's class is <c>Public</c>. Code of the enclosing project is the only code that reaches them, and MS-VBAL's
    /// <c>Friend</c> accessibility is visible project-wide. <c>Private</c> members are reached,
    /// from inside the class's own code, only through ordinary lexical name resolution, never through
    /// member access, so they alone are excluded from <see cref="Members"/> here.
    /// </summary>
    /// <remarks>
    /// <c>WorkspaceSymbolResolver.Compose</c> populates <see cref="VBClassModuleSymbol.DefaultInterfaceMembers"/> with it, and the run time asks it of
    /// the class of an object each time it Set-coerces the object or calls its default member: the type is built once for each class module symbol,
    /// which is immutable, and the same type is returned for it every time.
    /// </remarks>
    /// <param name="classModule">The class module.</param>
    /// <returns>The class's type.</returns>
    public static VBClassType FromClassModule(VBClassModuleSymbol classModule)
        => Built.GetValue(classModule, static symbol => FromClassModule(symbol, [symbol.Uri.AbsoluteUri]));

    private static readonly ConditionalWeakTable<VBClassModuleSymbol, VBClassType> Built = new();

    /// <summary>
    /// The type a name resolved to a class module is: its precomputed default interface (<see cref="VBClassModuleSymbol.DefaultInterfaceMembers"/>, which is
    /// not built again) with what that interface does not carry - the interfaces the class implements, which an object of it may be Set to, and its default
    /// member, which indexing an object of it calls.
    /// </summary>
    /// <param name="classModule">The class module, as the composition has it.</param>
    public static VBClassType Of(VBClassModuleSymbol classModule)
        => FromClassModule(classModule) with { Members = classModule.DefaultInterfaceMembers };

    // classModule.ImplementedInterfaces isn't itself validated yet (MS-VBAL §5.2.3.6 disallows a
    // circular Implements chain, but nothing enforces that today) - visited guards this recursion
    // against looping forever over a malformed workspace exactly like it would over a well-formed one.
    // Keyed by Uri.AbsoluteUri (an ordinal string), not Uri itself: Uri's own Equals/GetHashCode ignore
    // Fragment, which is exactly where this codebase's symbol identity lives - two distinct classes
    // could otherwise collide in this set.
    private static VBClassType FromClassModule(VBClassModuleSymbol classModule, HashSet<string> visited)
    {
        VBType[] supertypes =
        [
            VBObjectType.TypeInfo,
            .. classModule.ImplementedInterfaces
                .Where(interfaceModule => visited.Add(interfaceModule.Uri.AbsoluteUri))
                .Select(interfaceModule => FromClassModule(interfaceModule, visited)),
        ];
        // MS-VBAL §5.5.1.2.13's own "simple data value" definition: a public default Property Get or
        // public default function, denoted by VB_UserMemId = 0 (WellKnownDispIds.Value). TryGetProperty,
        // not GetProperty: 0 is also GetProperty's own "unset" default for an int property, so a plain
        // equality check would wrongly treat every member as the default one.
        var defaultMember = classModule.Members
            .OfType<VBReturningMemberSymbol>()
            .FirstOrDefault(IsMarkedDefault);

        // MS-VBAL §2.5: the public interface of a class is its public procedures and variables (and the events an object raises). An Enum or a Type the
        // class declares is a type of the project, not a member of an object: `obj.PlayerType` is the Property Get, whatever Enum takes its name.
        return new(classModule, [.. classModule.Members.Where(member => member.AccessModifier is AccessModifier.Public or AccessModifier.Implicit or AccessModifier.Friend
            && member is not (VBEnumMemberSymbol or VBUserDefinedTypeMemberSymbol))])
        {
            Supertypes = supertypes,
            DefaultMember = defaultMember,
        };
    }

    private static bool IsMarkedDefault(VBTypeMemberSymbol member)
        => member is not VBEventMemberSymbol && member.AccessModifier is AccessModifier.Public or AccessModifier.Implicit
            && member.TryGetProperty(SymbolProperties.UserMemId, out var userMemId) && userMemId == WellKnownDispIds.Value;

    private static ImmutableArray<VBTypeMemberSymbol> Named(ImmutableArray<VBTypeMemberSymbol> members, string name)
        => [.. members.Where(member => member is not VBEventMemberSymbol && string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase))];

    /// <summary>
    /// An array of class types that this class directly inherits from, including interfaces.
    /// </summary>
    /// <remarks>
    /// Every class always includes <see cref="VBObjectType"/>; <c>Implements</c> directives
    /// (<strong>MS-VBAL §5.2.4.2</strong>, via <see cref="VBClassModuleSymbol.ImplementedInterfaces"/>)
    /// each contribute one more, recursively (an interface's own <c>Implements</c> directives are
    /// included too: see <see cref="FromClassModule(VBClassModuleSymbol)"/>). Left at the default
    /// <c>[VBObjectType.TypeInfo]</c> for a <see cref="VBClassType"/> built any other way than through
    /// <see cref="FromClassModule(VBClassModuleSymbol)"/>, except the type of a class of the workspace that an <c>As</c> clause names (<see cref="Symbol"/>).
    /// Nothing prevents two classes from implementing one another, so code that follows the supertypes of a supertype keeps track of the classes it has
    /// visited.
    /// </remarks>
    public VBType[] Supertypes
    {
        get => _lookup is null ? _supertypes : Named() is { } named ? FromClassModule(named).Supertypes : _supertypes;
        init { Hold(); _supertypes = value; }
    }
    /// <summary>
    /// The default member of the class, if any.
    /// </summary>
    /// <remarks>
    /// Controlled by the <c>VB_UserMemId</c> attribute (<c>VB_VarUserMemId</c> for a variable) or <c>@DefaultMember</c> annotation.
    /// The type of the default member can be this class, or a class whose own default member leads back to it: DAO's <c>User</c> does through other
    /// classes, and Excel's <c>Range.Item</c> returns a <c>Range</c>. Code that follows default members keeps track of the classes it has visited, and ends
    /// when it comes back to one.
    /// <para>
    /// It is the member that is read, so a default property that has no <c>Property Get</c> has none: <see cref="DefaultAccessors"/> also has the accessors
    /// that assign.
    /// </para>
    /// </remarks>
    public VBTypeMemberSymbol? DefaultMember
    {
        get => _lookup is null ? _defaultMember : Named() is { } named ? FromClassModule(named).DefaultMember : null;
        init { Hold(); _defaultMember = value; }
    }

    /// <summary>
    /// The members of <see cref="Members"/> that are the class's default property: its <c>Property Get</c>, <c>Property Let</c> and <c>Property Set</c>,
    /// those of them it declares. An assignment through the default property binds its <c>Property Let</c> or <c>Property Set</c>
    /// (<strong>MS-VBAL §5.4.3.8</strong>, <strong>§5.4.3.9</strong>), and a read binds <see cref="DefaultMember"/> (<strong>MS-VBAL §5.5.1.2.13</strong>).
    /// </summary>
    /// <remarks>
    /// The default property is the name of <see cref="DefaultMember"/>; where there is none, the name of the first <c>Public</c> or implicitly public
    /// member marked <c>VB_UserMemId = 0</c>. Every accessor of that name belongs to it, whether it carries the attribute itself or not. A default function,
    /// subroutine or variable is returned the same way, as the one member of its name. Members of any other name are left out, marked or not. An interface
    /// the class implements does not give the class its default property.
    /// <para>
    /// A <c>Friend</c> accessor of that name is one of them, as it is one of <see cref="Members"/>: a caller in another project leaves it out by its
    /// access. A <c>Private</c> accessor is not one of <see cref="Members"/>, so it is not one of these either.
    /// </para>
    /// <para>
    /// The array is made from <see cref="Members"/> each time it is read, and is not stored.
    /// </para>
    /// </remarks>
    public ImmutableArray<VBTypeMemberSymbol> DefaultAccessors
        => (DefaultMember ?? Members.FirstOrDefault(IsMarkedDefault))?.Name is { } name ? Named(Members, name) : [];

    private readonly static Lazy<VBObjectValue> _defaultValue = new(() => VBObjectValue.Nothing, LazyThreadSafetyMode.PublicationOnly);
    public override VBObjectValue DefaultValue => _defaultValue.Value;

    /// <summary>
    /// A variable declared as a class holds an object reference like one declared <c>As Object</c>: what makes it a
    /// reference to an instance of this class is the object, not the variable's value.
    /// </summary>
    public override VBTypedValue CreateValue(IBindingHandle handle) => new VBObjectValue(handle);

    ImmutableArray<VBDeferredTypeMemberSymbol> IVBMemberOwnerType.DeferredMembers { get; init; } = [];

    public IVBMemberOwnerType WithMembers(IEnumerable<VBTypeMemberSymbol> members) => this with { Members = [.. members] };
}

/// <summary>
/// A class that no class module declares, which is inferred from how the code uses its objects: the members the code accesses on them, and how
/// (<see cref="VBDeferredType"/>).
/// </summary>
/// <remarks>
/// A variable of it holds an object reference, as one declared as a class does (<see cref="VBClassType"/>), and is <c>Nothing</c> until it is set.
/// </remarks>
/// <param name="Name">The name the code uses for the class.</param>
/// <param name="Uri">The location of the class module the class would be declared in.</param>
public record class VBDeferredClassType(string Name, Uri Uri): VBDeferredType(Name, Uri)
{
    private static readonly Lazy<VBObjectValue> _defaultValue = new(() => VBNothingValue.Nothing, LazyThreadSafetyMode.PublicationOnly);

    /// <summary>
    /// <c>Nothing</c>.
    /// </summary>
    public override VBTypedValue DefaultValue => _defaultValue.Value;

    /// <inheritdoc cref="VBClassType.CreateValue"/>
    public override VBTypedValue CreateValue(IBindingHandle handle) => new VBObjectValue(handle);
}