using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Runtime.Abstract.Execution;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace RDCore.SDK.Model.Symbols;

/// <summary>
/// What is done to a public variable of an interface, which is implemented by property declarations
/// (<strong>MS-VBAL §5.3.1.9</strong>).
/// </summary>
public enum ImplementationAccess
{
    /// <summary>The variable is read, which invokes its <c>Property Get</c>.</summary>
    Get,

    /// <summary>The variable is assigned, which invokes its <c>Property Let</c>.</summary>
    Let,

    /// <summary>The variable is <c>Set</c>-assigned, which invokes its <c>Property Set</c>.</summary>
    Set,
}

/// <summary>
/// An unbound symbol representing a <em>class module</em>.
/// </summary>
public record class VBClassModuleSymbol : VBModuleSymbol
{
    /// <summary>
    /// Creates a new <em>class module</em> of the specified kind.
    /// </summary>
    /// <param name="workspaceRoot">A <c>Uri</c> representing the absolute path to the library or project workspace.</param>
    /// <param name="parentUri">The <c>Uri</c> of the parent symbol.</param>
    /// <param name="name">The name of the symbol.</param>
    public VBClassModuleSymbol(Uri workspaceRoot, Uri parentUri, string name)
        : base(workspaceRoot, parentUri, name, Abstract.ScopeKind.Instance, SymbolKindExt.Class) { }

    /// <summary>
    /// This class's default interface (MS-VBAL's own term): the members reachable through a
    /// member-access expression typed against this class, whether through <c>Me</c> or any other
    /// variable declared as this class. A pure function of <see cref="VBModuleSymbol.Members"/>
    /// (<see cref="Types.Complex.VBClassType.FromClassModule(VBClassModuleSymbol)"/> computes it), fixed the moment the
    /// class's own member list is known: populated exactly once, alongside <c>Members</c>, by
    /// <c>WorkspaceSymbolResolver.Compose</c>'s second pass. Consumers (<c>New</c>, <c>As</c>-type
    /// clauses, <c>Me</c>) read this directly rather than recomputing it at resolution time.
    /// </summary>
    public ImmutableArray<VBTypeMemberSymbol> DefaultInterfaceMembers { get; init; } = [];

    /// <summary>
    /// The interface names named by this class module's own <c>Implements</c> directives
    /// (<strong>MS-VBAL §5.2.4.2</strong>), exactly as written, a qualifier included (<c>Lib.IFoo</c>; see
    /// <see cref="VBProjectSymbol.SplitWrittenName"/>): unresolved, and not checked for
    /// validity (self-reference, duplicates, or a name that does not resolve to a class at all).
    /// Captured directly off the AST, alongside <see cref="VBModuleSymbol.Directives"/>,
    /// in <c>WorkspaceSymbolResolver.Compose</c>'s first pass: before any other module's symbol is
    /// known, so resolving these to real <see cref="VBClassModuleSymbol"/> references has to wait for
    /// <see cref="ImplementedInterfaces"/>.
    /// </summary>
    public ImmutableArray<string> ImplementedInterfaceNames { get; init; } = [];

    /// <summary>
    /// Where each of <see cref="ImplementedInterfaceNames"/> is written in the source: the file and the range of its <c>Implements</c> directive,
    /// one for each name and in the same order. Empty for a symbol that was not read from source, whose directives have no
    /// location; what is reported of one is then reported at the module.
    /// </summary>
    public ImmutableArray<SourceLocation> ImplementedInterfaceLocations { get; init; } = [];

    /// <summary>
    /// The names of this class module's <c>Implements</c> directives (<strong>MS-VBAL §5.2.4.2</strong>) that are in a branch of an <c>#If</c> block that is
    /// not live, and that no live directive writes (<see cref="AST.Declarations.ModuleNodeExtensions.GetExcludedImplementedInterfaceNames"/>). Empty when
    /// there is none, or the symbol was not read from source.
    /// </summary>
    /// <remarks>
    /// An excluded line is not part of the module (<strong>MS-VBAL §3.4</strong>): these are never part of what the class implements when it runs or is
    /// checked, and <see cref="ImplementedInterfaceNames"/> does not have them. They are for whoever reads the module as it is written, such as a rename
    /// or a navigation.
    /// </remarks>
    public ImmutableArray<string> ExcludedImplementedInterfaceNames { get; init; } = [];

    /// <summary>
    /// Where each of <see cref="ExcludedImplementedInterfaceNames"/> is written in the source, one for each name and in the same order.
    /// </summary>
    public ImmutableArray<SourceLocation> ExcludedImplementedInterfaceLocations { get; init; } = [];

    /// <summary>
    /// <see cref="ExcludedImplementedInterfaceNames"/>, resolved as <see cref="ImplementedInterfaces"/> are: a name that does not resolve to a class,
    /// the class itself, a repeat, or one of <see cref="ImplementedInterfaces"/> is not among them.
    /// </summary>
    /// <remarks>
    /// These are never part of what the class implements when it runs or is checked (<strong>MS-VBAL §3.4</strong>):
    /// <see cref="ImplementedInterfaces"/> does not have them, and <see cref="Types.Complex.VBClassType.Supertypes"/> does not either.
    /// </remarks>
    public ImmutableArray<VBClassModuleSymbol> ExcludedImplementedInterfaces { get; init; } = [];

    /// <summary>
    /// The index of the first of <paramref name="written"/>, the names of <c>Implements</c> directives (<strong>MS-VBAL §5.2.4.2</strong>), that names this
    /// class, or <c>-1</c> when none does. A name names the class when its own name is the class's and its qualifier, if it has one, is the class's
    /// <see cref="SymbolProperties.Library"/>, or, for a class that has none, the name of the enclosing project (<see cref="VBProjectSymbol"/>), which
    /// <paramref name="resolver"/> binds; a name that is qualified like the class is preferred to a bare one, which a class of the implementing
    /// project and a class of a library may both be meant by.
    /// </summary>
    /// <param name="written">The names, as written (<see cref="ImplementedInterfaceNames"/> or <see cref="ExcludedImplementedInterfaceNames"/>).</param>
    /// <param name="resolver">
    /// Binds a qualifier to the project it names. <see langword="null"/> matches bare names and library qualifiers only: a class of the enclosing project
    /// is then named by a bare name alone.
    /// </param>
    public int IndexOfImplementedName(IReadOnlyList<string> written, ISymbolResolver? resolver)
    {
        ArgumentNullException.ThrowIfNull(written);

        var library = this.GetProperty(SymbolProperties.Library);
        var bare = -1;
        for (var index = 0; index < written.Count; index++)
        {
            var (qualifier, name) = VBProjectSymbol.SplitWrittenName(written[index]);
            if (!string.Equals(name, Name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (qualifier is null)
            {
                bare = bare < 0 ? index : bare;
            }
            else if (library is not null
                ? string.Equals(qualifier, library, StringComparison.OrdinalIgnoreCase)
                : resolver?.ResolveQualifier(qualifier, ScopeKind.Global, Uri).Symbol is VBProjectSymbol project
                    && project.GetProperty(SymbolProperties.Library) is null)
            {
                return index;
            }
        }

        return bare;
    }

    /// <summary>
    /// <see cref="ImplementedInterfaceNames"/>, resolved to the sibling <see cref="VBClassModuleSymbol"/>
    /// each name refers to: populated by a third pass in <c>WorkspaceSymbolResolver.Compose</c>, once
    /// every module in the composition has its own symbol built. A name that doesn't resolve to a
    /// class in this composition (or that resolves back to this same class) is silently dropped rather
    /// than reported: full MS-VBAL §5.2.4.2/§5.3.1.9 validity checking is not modeled yet.
    /// </summary>
    /// <remarks>
    /// <see cref="Types.Complex.VBClassType.FromClassModule(VBClassModuleSymbol)"/> reads this to populate
    /// <see cref="Types.Complex.VBClassType.Supertypes"/>: every consumer of that type gets a correct
    /// <c>Supertypes</c> array for free once this is resolved, with no other code to update.
    /// <para>
    /// What is assigned is what the source declares. What is read also has what the language implements for every
    /// class module, first: <see cref="ClassLifecycleInterface"/>, whose members are <c>Initialize</c> and
    /// <c>Terminate</c>. It is an interface of the module like any other, which is why whatever builds a list of the
    /// interfaces a module implements (an editor's dropdown among them) finds it there. Its members have an
    /// implementation of their own (<see cref="SymbolProperties.DefaultImplementation"/>), so a module that writes no
    /// handler still implements every one of them, as <strong>MS-VBAL §5.3.1.9</strong> requires. It is still not a
    /// name workspace code can refer to.
    /// </para>
    /// </remarks>
    public ImmutableArray<VBClassModuleSymbol> ImplementedInterfaces
    {
        get
        {
            if (!ImplementsLifecycle)
            {
                return _declaredInterfaces;
            }

            // read on every call made on an object (the member is looked up through the interface the object is declared as): the list is built once, and
            // not on the symbol, whose fields are its equality.
            if (_declaredInterfaces.IsDefaultOrEmpty)
            {
                return ClassLifecycleInterface.InterfacesOfAClassThatDeclaresNone;
            }

            var cached = WithLifecycle.GetValue(this, static symbol => new InterfaceList(symbol._declaredInterfaces, WithLifecycleFirst(symbol._declaredInterfaces)));
            return cached.Declared == _declaredInterfaces ? cached.All : WithLifecycleFirst(_declaredInterfaces);
        }
        init => _declaredInterfaces = value;
    }

    private ImmutableArray<VBClassModuleSymbol> _declaredInterfaces = [];

    // the interfaces a class declares, and the list they make with the lifecycle interface: built once per symbol (by reference, not by equality).
    private sealed record class InterfaceList(ImmutableArray<VBClassModuleSymbol> Declared, ImmutableArray<VBClassModuleSymbol> All);

    private static readonly ConditionalWeakTable<VBClassModuleSymbol, InterfaceList> WithLifecycle = new();

    private static ImmutableArray<VBClassModuleSymbol> WithLifecycleFirst(ImmutableArray<VBClassModuleSymbol> declared)
        => declared.Any(IsLifecycleInterface) ? declared : [ClassLifecycleInterface.Interface, .. declared];

    // a Uri's fragment is where a symbol's identity lives, and Uri equality ignores it.
    private static bool IsLifecycleInterface(VBClassModuleSymbol candidate)
        => candidate.Uri.AbsoluteUri == ClassLifecycleInterface.Interface.Uri.AbsoluteUri;

    /// <summary>
    /// Whether the language implements <see cref="ClassLifecycleInterface"/> for this module, which it does for every
    /// class module but that interface itself.
    /// </summary>
    public bool ImplementsLifecycle { get; init; } = true;

    /// <summary>
    /// The member of this class that implements <paramref name="interfaceMember"/> of <paramref name="implemented"/>
    /// (<strong>MS-VBAL §5.3.1.9</strong>): the declaration named <c>InterfaceName_MemberName</c>, whatever its access, of
    /// the kind the member calls for.
    /// </summary>
    /// <remarks>
    /// A subroutine is implemented by a subroutine, a function by a function, and each property accessor by the same
    /// accessor. A public variable is implemented by property declarations; the one this finds is its
    /// <c>Property Get</c>, which is what reading the variable through the interface invokes.
    /// </remarks>
    /// <param name="implemented">An interface this class implements, explicitly or implicitly.</param>
    /// <param name="interfaceMember">A member of <paramref name="implemented"/>.</param>
    /// <returns>The implementing declaration, or <see langword="null"/> when this class does not implement the member.</returns>
    public VBTypeMemberSymbol? FindImplementation(VBClassModuleSymbol implemented, VBTypeMemberSymbol interfaceMember)
        => FindImplementation(implemented, interfaceMember, ImplementationAccess.Get);

    /// <summary>
    /// <inheritdoc cref="FindImplementation(VBClassModuleSymbol, VBTypeMemberSymbol)" path="/summary"/>
    /// </summary>
    /// <remarks>
    /// A public variable of the interface is implemented by property declarations, and which of them is
    /// <paramref name="access"/>: reading the variable invokes the <c>Property Get</c>, assigning it the <c>Property Let</c>,
    /// and <c>Set</c>-assigning it the <c>Property Set</c>. Any other member is implemented by one declaration, and
    /// <paramref name="access"/> is not asked of it.
    /// </remarks>
    /// <param name="implemented">An interface this class implements, explicitly or implicitly.</param>
    /// <param name="interfaceMember">A member of <paramref name="implemented"/>.</param>
    /// <param name="access">What is done to <paramref name="interfaceMember"/>, when it is a variable.</param>
    public VBTypeMemberSymbol? FindImplementation(
        VBClassModuleSymbol implemented, VBTypeMemberSymbol interfaceMember, ImplementationAccess access)
    {
        foreach (var member in Members)
        {
            if (IsNamedFor(member.Name, implemented.Name, interfaceMember.Name) && ImplementsKindOf(interfaceMember, member, access))
            {
                return member;
            }
        }

        return null;
    }

    // whether a declaration's name is InterfaceName_MemberName, compared as VBA compares identifiers, without building that name.
    private static bool IsNamedFor(string name, string interfaceName, string memberName)
        => name.Length == interfaceName.Length + 1 + memberName.Length
            && name[interfaceName.Length] == '_'
            && name.AsSpan(0, interfaceName.Length).Equals(interfaceName, StringComparison.OrdinalIgnoreCase)
            && name.AsSpan(interfaceName.Length + 1).Equals(memberName, StringComparison.OrdinalIgnoreCase);

    // Property Get, Let and Set derive from the function's and the subroutine's symbols, and are not the kinds of
    // declaration they derive from.
    private static bool ImplementsKindOf(VBTypeMemberSymbol interfaceMember, VBTypeMemberSymbol candidate, ImplementationAccess access) => interfaceMember switch
    {
        VBPropertyGetMemberSymbol => candidate is VBPropertyGetMemberSymbol,
        VBPropertyLetMemberSymbol => candidate is VBPropertyLetMemberSymbol,
        VBPropertySetMemberSymbol => candidate is VBPropertySetMemberSymbol,
        VBFunctionMemberSymbol => candidate is VBFunctionMemberSymbol,
        VBProcedureMemberSymbol => candidate is VBProcedureMemberSymbol and not (VBPropertyLetMemberSymbol or VBPropertySetMemberSymbol),
        _ => access switch
        {
            ImplementationAccess.Let => candidate is VBPropertyLetMemberSymbol,
            ImplementationAccess.Set => candidate is VBPropertySetMemberSymbol,
            _ => candidate is VBPropertyGetMemberSymbol,
        },
    };

    /// <summary>
    /// Whether this class implements <paramref name="interfaceMember"/> of <paramref name="implemented"/>
    /// (<strong>MS-VBAL §5.3.1.9</strong>): it has the procedure for it (<see cref="FindImplementation(VBClassModuleSymbol, VBTypeMemberSymbol)"/>), or the
    /// member has an implementation of its own (<see cref="SymbolProperties.DefaultImplementation"/>). What a check that
    /// an <c>Implements</c> directive is complete asks, of each member of the interface.
    /// </summary>
    /// <param name="implemented">An interface this class implements, explicitly or implicitly.</param>
    /// <param name="interfaceMember">A member of <paramref name="implemented"/>.</param>
    public bool IsImplemented(VBClassModuleSymbol implemented, VBTypeMemberSymbol interfaceMember)
        => FindImplementation(implemented, interfaceMember) is not null || interfaceMember.GetProperty(SymbolProperties.DefaultImplementation);

    /// <summary>
    /// The events this class declares (<strong>MS-VBAL §5.2.4.3</strong>).
    /// </summary>
    public IEnumerable<VBEventMemberSymbol> Events => Members.OfType<VBEventMemberSymbol>();

    /// <summary>
    /// The event of this class named <paramref name="name"/>, or <see langword="null"/> when it declares none.
    /// </summary>
    /// <param name="name">The event name, compared without regard to case.</param>
    public VBEventMemberSymbol? FindEvent(string name)
        => Events.FirstOrDefault(declared => string.Equals(declared.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The WithEvents variables this class declares (<strong>MS-VBAL §5.2.3.1.2</strong>).
    /// </summary>
    public IEnumerable<VBTypeMemberSymbol> WithEventsVariables
        => Members.Where(member => member.GetProperty(SymbolProperties.WithEvents));

    /// <summary>
    /// The procedure of this class that handles <paramref name="handled"/> for <paramref name="variable"/>
    /// (<strong>MS-VBAL §5.3.1.8</strong>): the one named <c>VariableName_EventName</c>.
    /// </summary>
    /// <remarks>
    /// Whether it is a valid handler - a subroutine, with a parameter list compatible with the event's - is not
    /// decided here: this is only the procedure that is named like one.
    /// </remarks>
    /// <param name="variable">A WithEvents variable of this class.</param>
    /// <param name="handled">An event of the class that is the variable's declared type.</param>
    /// <returns>The handler, or <see langword="null"/> when this class does not handle the event.</returns>
    public VBProcedureMemberSymbol? FindEventHandler(VBTypeMemberSymbol variable, VBEventMemberSymbol handled)
    {
        var name = $"{variable.Name}_{handled.Name}";
        return Members.OfType<VBProcedureMemberSymbol>()
            .FirstOrDefault(member => string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The class of a referenced library whose object this module's document is, when this is a document module
    /// (<see cref="Workspace.ModuleKinds.HostClassOf"/>): <c>Excel.Worksheet</c> for a worksheet's. Its members are names of this module's code - an
    /// unqualified <c>Range</c> in a worksheet's is <c>Excel.Worksheet.Range</c> - after the module's own (<see cref="VBProjectSymbol.ResolveHostClass"/>).
    /// <see langword="null"/> for any other class, and for a document of a host RD-VBA does not know.
    /// </summary>
    /// <remarks>
    /// The members are found through the library's class, not declared again as this module's: RD-VBA hosts no document, and nothing makes one of this
    /// class's objects the host's. The code that names them is analyzed, and never runs.
    /// </remarks>
    public Workspace.DocumentHostClass? HostClass { get; init; }

    /// <summary>
    /// The base class of a library that this module's class is built on, when its designer has one (<see cref="Workspace.Forms.FormDescriptor.BaseClass"/>):
    /// <c>VB.UserControl</c> for a Visual Basic 6.0 UserControl's. Its members are names of this module's code, after the module's own: an unqualified
    /// <c>BackColor</c> in a UserControl's is <c>VB.UserControl.BackColor</c> (<see cref="VBProjectSymbol.ResolveBaseClass"/>). <see langword="null"/>
    /// for any other class.
    /// </summary>
    /// <remarks>
    /// Unlike a <see cref="HostClass"/>'s, the base class's members are not members of this class: <c>Me</c>, early- or late-bound, has only the members the
    /// module declares (<see cref="VBProjectSymbol.InterfaceMembersOf"/>). They are found through the library's class, not declared again as this module's.
    /// </remarks>
    public Workspace.Forms.FormControlClass? BaseClass { get; init; }

    /// <summary>
    /// Whether this is a document module: the code of a host's document, as the project says (<see cref="Workspace.ModuleKinds.Of(Workspace.RDCoreModule?, string?)"/>),
    /// whether or not RD-VBA knows the host (<see cref="HostClass"/>). Only the host makes its documents, so no program creates an object of this class: a
    /// <c>New</c> of it is <em>Invalid use of New keyword</em> (<c>VBC09368</c>), the error MS-VBA gives for <c>New</c> of a worksheet's class.
    /// </summary>
    public bool IsDocument { get; init; }

    /// <summary>
    /// Whether a live instance of this class is COM Automation-capable (<c>IDispatch</c>) or
    /// <c>IUnknown</c>-only. Defaults to <see cref="VBAutomationKind.Dispatch"/>: true of every
    /// RD-VBA class module today; <see cref="VBAutomationKind.Unknown"/> is groundwork for a future
    /// external/COM reference kind, not constructed anywhere yet.
    /// </summary>
    public VBAutomationKind AutomationKind { get; init; } = VBAutomationKind.Dispatch;
}
