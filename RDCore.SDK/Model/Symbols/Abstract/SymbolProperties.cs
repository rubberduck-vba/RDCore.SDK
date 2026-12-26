namespace RDCore.SDK.Model.Symbols.Abstract;

/// <summary>
/// The key of a property of a symbol (<see cref="Symbol.GetProperty{T}"/>), of the type of its value: two keys of the same name and type are the same key.
/// </summary>
/// <param name="Name">The name of the property.</param>
public record class SymbolProperty<T>(string Name)
{
    // a property is read on every call of an external member, and a key is hashed each time it is looked up: its name is hashed once (IR lowering S1.9).
    private readonly int _hashCode = HashCode.Combine(typeof(SymbolProperty<T>), Name);

    /// <inheritdoc/>
    public override int GetHashCode() => _hashCode;
}

/// <summary>
/// Defines LSP-compliant extension properties for symbols. RDCore uses this to carry the <c>VB_Attribute</c> values associated with a symbol.
/// </summary>
public static class SymbolProperties
{
    /// <summary>
    /// The value of the <c>VB_PredeclaredId</c> attribute of a <see cref="VBClassModuleSymbol"/>.
    /// </summary>
    public static readonly SymbolProperty<bool> PredeclaredId = new(nameof(PredeclaredId));
    /// <summary>
    /// The value of the <c>VB_Extensible</c> attribute of a <see cref="VBClassModuleSymbol"/>: whether it is an extensible
    /// module (<strong>MS-VBAL §4.2.1</strong>), which a host extends with an extension module of the same name. Such a
    /// module cannot have an <c>Implements</c> directive (<strong>§5.2.4.2</strong>).
    /// </summary>
    public static readonly SymbolProperty<bool> Extensible = new(nameof(Extensible));
    /// <summary>
    /// The bounds a fixed-size array variable was declared with (<strong>MS-VBAL §5.2.3.1.3</strong>), one for each dimension and
    /// outermost first: constant expressions, which the type of the variable has no room for and whatever allocates its storage
    /// reduces. Unset for a variable that is not a fixed-size array.
    /// </summary>
    public static readonly SymbolProperty<System.Collections.Immutable.ImmutableArray<RDCore.SDK.Model.AST.Declarations.ArrayDimensionBound>> ArrayBounds = new(nameof(ArrayBounds));
    /// <summary>
    /// Whether a variable is an <em>automatic instantiation variable</em> (<strong>MS-VBAL §2.5.1</strong>): one
    /// declared with an <c>As New</c> clause (<strong>§5.2.3.1.1</strong>), or the default instance variable of a
    /// predeclared class (<strong>§5.2.4.1.2</strong>, declared "as if" <c>As New</c>). Each time its content is
    /// accessed while its value is <c>Nothing</c>, a new instance of its class is created and stored in it. For an
    /// array variable, it is each dependent variable — each element — that is one.
    /// </summary>
    public static readonly SymbolProperty<bool> AutoInstantiated = new(nameof(AutoInstantiated));
    /// <summary>
    /// Whether a variable exists because something referred to its name and no declaration of it was written
    /// (<strong>MS-VBAL §5.6.10</strong>), rather than because the source declares it.
    /// </summary>
    /// <remarks>
    /// An implicit local says so by its <c>DeclaredBy</c>; an implicit <em>module-level</em> variable, which is what
    /// <see cref="ImplicitDeclarationScope.Module"/> declares, is the same kind of symbol as an explicit one and says so
    /// here. A later declaration pass, whose resolver already holds this variable, needs to tell it from a variable the
    /// source declares, or it would take its own earlier output for the declaration it is about to make.
    /// </remarks>
    public static readonly SymbolProperty<bool> ImplicitlyDeclared = new(nameof(ImplicitlyDeclared));
    /// <summary>
    /// Where the declarations are whose name an implicit or a <c>ReDim</c> local would otherwise have, when each of them is written in a branch of a
    /// <c>#If</c> block (<strong>MS-VBAL §3.4</strong>, §5.6.10, §5.4.3.3): the local is declared only when every one of them is in a dead branch. Empty for a
    /// local that is declared whatever the constants are.
    /// </summary>
    /// <remarks>
    /// The language server reads every branch, and cannot tell which is live: a name that a module-level <c>#If</c> branch declares matches that declaration
    /// there. MS-VBA compiles the live branch only, so where that declaration is dead the name matches nothing, and the procedure declares it.
    /// Each is a location, its document and the start of its range: a module written in several files may declare the name in a file other than the local's.
    /// </remarks>
    public static readonly SymbolProperty<System.Collections.Immutable.ImmutableArray<Source.SourceLocation>> UnlessLive = new(nameof(UnlessLive));
    /// <summary>
    /// Whether a member of a form's class is one of the form's controls: declared by the form's designer, not by its code
    /// (<see cref="Workspace.Forms.FormDescriptor.DeclaredControls"/>).
    /// </summary>
    /// <remarks>
    /// A control is a <c>Public</c>, read-only property of the control's class: a <c>Property Get</c>, which the designer owns and the code does not assign, so
    /// <c>Set TextBox1 = …</c> is an invalid use of the property (<strong>MS-VBAL §5.4.3.9</strong>), and <c>TextBox1 = "a"</c> assigns its default member
    /// (§5.4.3.8). It is also <see cref="WithEvents"/>: the procedures named for it handle its events (<c>TextBox1_Change</c>).
    /// </remarks>
    public static readonly SymbolProperty<bool> DesignerControl = new(nameof(DesignerControl));
    /// <summary>
    /// The name of the library project a symbol belongs to — <c>VBA</c> for the standard library of a VBA
    /// environment — or unset for a symbol of the enclosing project.
    /// </summary>
    /// <remarks>
    /// The standard library's modules sit at the same tier of the scope tree as the workspace's own, which is what lets
    /// <c>Len</c> resolve unqualified. Which <em>project</em> a module is in is the one thing that tier cannot say, and
    /// the thing a project-qualified reference (<c>VBA.Strings.LenB</c>, <c>VBA.LenB</c>; <strong>MS-VBAL §5.6.12</strong>)
    /// needs to know. A library project's own <see cref="VBProjectSymbol"/> carries the same name, and a qualifier
    /// reaches the modules and members that carry it. The name is the environment's: a VB6 environment will call it
    /// something else.
    /// </remarks>
    public static readonly SymbolProperty<string> Library = new(nameof(Library));
    /// <summary>
    /// The reference precedence of the library a symbol is of among the libraries of a project: of two libraries that declare a name, the one with the lower number
    /// is the one the name means, as the earlier reference has the higher precedence (<strong>MS-VBAL §4.1</strong>). The standard library, which has none, comes
    /// before every reference; a library a project references is its position in the project's references, from <c>1</c>, a reference to the standard library, or a second
    /// one to the same library, not counted; one that is only loaded because another depends on it comes after every one the project references; and a symbol
    /// of any other library that carries none comes after all of them.
    /// </summary>
    public static readonly SymbolProperty<int> LibraryPriority = new(nameof(LibraryPriority));
    /// <summary>
    /// Whether a symbol of a <see cref="Library"/> is of a <em>source project</em> (<strong>MS-VBAL §4.1</strong>): a project of VBA modules that the
    /// enclosing project references, whose code is loaded and runs in the session as the enclosing project's own code does.
    /// <see langword="false"/> when unset.
    /// </summary>
    /// <remarks>
    /// A symbol that carries a <see cref="Library"/> and not this fact is of a <em>library project</em> (<strong>MS-VBAL §4.1</strong>): the standard
    /// library, or a type library, whose members are implemented outside the session and are not VBA source the session runs. A symbol of the enclosing
    /// project carries neither. This fact is unrelated to <see cref="Workspace.RDCoreProject.SourceProject"/>, which names the <c>.vbp</c> file a project
    /// was imported from.
    /// </remarks>
    public static readonly SymbolProperty<bool> OfSourceProject = new(nameof(OfSourceProject));
    /// <summary>
    /// Whether a symbol is of a <em>library project</em> (<strong>MS-VBAL §4.1</strong>): it carries a <see cref="Library"/>, and is not
    /// <see cref="OfSourceProject"/>. Its members are implemented outside the session.
    /// </summary>
    /// <param name="symbol">The symbol.</param>
    /// <returns><see langword="false"/> for a symbol of the enclosing project, and for one of a source project it references.</returns>
    public static bool IsOfALibraryProject(Symbol symbol) => symbol.GetProperty(Library) is not null && !symbol.GetProperty(OfSourceProject);
    /// <summary>
    /// Whether a symbol is defined in the project whose root is <paramref name="projectRoot"/> (<strong>MS-VBAL §5.2.3.1.4</strong>): the instancing mode
    /// of the class a <c>New</c> creates matters "unless that type is defined in the same project": one that is not creatable is created there all the same.
    /// A project is identified by its root, the <see cref="Symbol.WorkspaceRoot"/> of its modules, which is also the
    /// <see cref="RDCore.SDK.Model.Symbols.LexicalScope.Uri"/> of its project scope. A symbol of a library project (<see cref="IsOfALibraryProject"/>) is
    /// defined in none.
    /// </summary>
    /// <param name="symbol">The symbol, such as the class a <c>New</c> creates.</param>
    /// <param name="projectRoot">The root of the project of the code that names the symbol.</param>
    /// <returns><see langword="true"/> when <paramref name="symbol"/> is of that project's own modules.</returns>
    public static bool IsDefinedInProject(Symbol symbol, Uri projectRoot)
        => !IsOfALibraryProject(symbol) && string.Equals(symbol.WorkspaceRoot.AbsoluteUri, projectRoot.AbsoluteUri, StringComparison.Ordinal);
    /// <summary>
    /// The value of the <c>VB_Creatable</c> attribute of a <see cref="VBClassModuleSymbol"/>: whether code of another project can create the class with
    /// <c>New</c> (<strong>MS-VBAL §4.2</strong>, <strong>§5.2.3.1.4</strong>). Code of the class's own project can create it either way
    /// (<see cref="IsDefinedInProject"/>). A class that writes no <c>VB_Creatable</c> line is not creatable, which is also what
    /// <see cref="Symbol.GetProperty{T}"/> returns when the property is unset.
    /// </summary>
    public static readonly SymbolProperty<bool> Creatable = new(nameof(Creatable));
    /// <summary>
    /// Whether a <see cref="VBClassModuleSymbol"/> of a library has nothing that creates its objects, though it is <see cref="Creatable"/>: nothing is
    /// registered for the class, as nothing is for <c>ErrObject</c>, whose one object the library provides. <c>false</c> when unset.
    /// </summary>
    public static readonly SymbolProperty<bool> Unregistered = new(nameof(Unregistered));
    /// <summary>
    /// The description of the symbol: a short documentation string, which hover, completion and signature help show
    /// (<see cref="Completion.CompletionCandidates"/>, <see cref="Completion.SignatureDescription"/>). Unset for a symbol that has none.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>A module of a workspace, its members and its module variables: what the module writes (<see cref="AST.DocStrings"/>). The
    /// <c>VB_Description</c> or <c>VB_VarDescription</c> attribute when it writes one, else the <c>'@ModuleDescription</c>, <c>'@Description</c> or
    /// <c>'@VariableDescription</c> annotation.</item>
    /// <item>A library, and its classes, modules, enumerations, constants, members and events: the help string of its description
    /// (<see cref="Runtime.Libraries.LibrarySymbolReader"/>).</item>
    /// <item>The standard library's members and their parameters: its own texts, in the current UI culture.</item>
    /// </list>
    /// </remarks>
    public static readonly SymbolProperty<string> DocString = new(nameof(DocString));
    /// <summary>
    /// A metadata flag that is used for controlling the member behavior.
    /// </summary>
    /// <remarks>
    /// Provided via <c>VB_UserMemId</c> attributes, and <c>VB_VarUserMemId</c> for a variable; unique for each member of a given module, with value 0
    /// denoting the default member.
    /// </remarks>
    public static readonly SymbolProperty<int> UserMemId = new(nameof(UserMemId));
    /// <summary>
    /// A metadata flag that is used for controlling the member behavior.
    /// </summary>
    /// <remarks>
    /// Provided via <c>VB_MemberFlags</c> attributes, with a handful of useful "magic" values.
    /// </remarks>
    public static readonly SymbolProperty<int> MemberFlags = new(nameof(MemberFlags));
    /// <summary>
    /// The <see cref="MemberFlags"/> bit that hides a member: it resolves like any other, and is left out of a completion list.
    /// </summary>
    public const int HiddenMemberFlag = 0x40;
    /// <summary>
    /// 🎯 The key identifying the <em>external</em> implementation a member dispatches to: a member whose
    /// code is not the workspace's, so no instruction list exists for it and
    /// <c>IExternalDispatcher</c> runs it instead.
    /// </summary>
    /// <remarks>
    /// Set by whatever contributed the symbol, because only that knows what the symbol stands for - the
    /// standard library's reader knows the declaration it read the member off, and nothing downstream could
    /// reconstruct it from a name. Absent on every symbol a workspace declares, which is what tells the two
    /// apart at the point of invocation.
    /// </remarks>
    public static readonly SymbolProperty<string> ExternalTarget = new(nameof(ExternalTarget));
    /// <summary>
    /// The constant a fixed-length <c>String * n</c> variable or field is declared with the length of, as written (<strong>MS-VBAL §5.2.3.1.4</strong>,
    /// <c>&lt;constant-name&gt;</c>): its type has the length the constant had when it was declared. Absent when the length is written as a number.
    /// </summary>
    /// <remarks>
    /// What says that a variable's storage is sized by the constant, when the constant is given another value while the variable holds one.
    /// </remarks>
    public static readonly SymbolProperty<string> FixedLengthName = new(nameof(FixedLengthName));
    /// <summary>
    /// Whether an optional <c>Compare</c> parameter that a call omits takes the <c>Option Compare</c> of the calling module rather than
    /// its declared default (<strong>MS-VBAL §6.1.2.11</strong>: "if omitted, it uses the &lt;option-compare-directive&gt; of the calling
    /// module").
    /// </summary>
    /// <remarks>
    /// Set by whatever contributed the symbol - the standard library's reader, off <c>StdLibOptionCompareAttribute</c> - because a
    /// declaration's <c>= vbBinaryCompare</c> says nothing of it. Absent on every parameter a workspace declares: a workspace procedure's
    /// omitted argument takes its declared default.
    /// </remarks>
    public static readonly SymbolProperty<bool> DefaultsToOptionCompare = new(nameof(DefaultsToOptionCompare));
    /// <summary>
    /// For a function of a library that returns a <c>Variant</c>, the name of the member of its module that is functionally identical to it, except that it
    /// returns a <c>String</c>: <c>Left$</c> for <c>Left</c>, <c>Hex$</c> for <c>Hex</c> (<strong>MS-VBAL §6.1.2</strong>).
    /// </summary>
    /// <remarks>
    /// Set by whatever contributed the symbol: the standard library's reader, for each pair whose <c>$</c> form has the same runtime semantics and returns a
    /// <c>String</c>. Absent on a member with no such form, and on one whose <c>$</c> form does something else: <c>Date</c> returns a <c>Variant</c> that
    /// holds a <c>Date</c>, and <c>Date$</c> a <c>String</c> of a fixed form (<strong>MS-VBAL §6.1.2.4.2.2</strong>).
    /// </remarks>
    public static readonly SymbolProperty<string> StringForm = new(nameof(StringForm));
    /// <summary>
    /// Whether the <c>VBA</c> type library declares a library parameter by reference - a <c>VARIANT*</c> for every <c>Variant</c> parameter, and a few others
    /// (<c>StdLibTypeLibraryByRefAttribute</c>) - where the platform passes it by value: a call-site <c>ByVal</c> written for it is a compile error, as it is
    /// for any parameter that is <c>ByRef</c> (<strong>MS-VBA</strong>, recorded in Excel; RD-VBAL §5.6.13.1).
    /// </summary>
    /// <remarks>
    /// Set by the standard library's reader. It says nothing of how the argument is passed, which is the parameter's <see cref="VBProject.VBParameterSymbol.ParameterKind"/>.
    /// </remarks>
    public static readonly SymbolProperty<bool> TypeLibraryByRef = new(nameof(TypeLibraryByRef));
    /// <summary>
    /// Whether a library parameter declared with a type of its own is given the address of what it is passed - a variable of its type, or a <c>Variant</c>
    /// holding a value of it - rather than the value (<c>StdLibByAddressAttribute</c>): <c>StrPtr</c>'s, which is the address of the very <c>String</c>.
    /// </summary>
    /// <remarks>
    /// Set by the standard library's reader. The parameter is <c>ByVal</c> to the language: it takes what any argument of its type is.
    /// </remarks>
    public static readonly SymbolProperty<bool> PassedByAddress = new(nameof(PassedByAddress));
    /// <summary>
    /// What a parameter declared <c>Variant</c> expects of an object given to it, when it reads the value of its argument as MS-VBA compiles it: <c>CInt</c>'s
    /// does, <c>Round</c>'s does not (<see cref="Model.Symbols.ValueDestination"/>).
    /// </summary>
    /// <remarks>
    /// Set by the standard library's reader, off <c>StdLibValueAttribute</c>. Absent on every other parameter: one declared
    /// with a value type expects a value of that type, which its declared type says, and a <c>Variant</c> one a workspace declares takes an object as it is.
    /// </remarks>
    public static readonly SymbolProperty<Model.Symbols.ValueDestination> ValueDestination = new(nameof(ValueDestination));
    /// <summary>
    /// Whether a parameter of a library's member is given, as a string, the name of a procedure: one the member calls by that name (Excel's
    /// <c>Application.Run</c> in <c>Macro</c>, Word's in <c>MacroName</c>, <c>CallByName</c> in <c>ProcName</c>), or one it reads or sets the options of
    /// (<c>CodeModule.ProcBodyLine</c> in <c>ProcName</c>). A rename of the procedure renames it in a string given to the parameter.
    /// </summary>
    /// <remarks>
    /// Set by whatever contributed the symbol: the library's reader, off <see cref="RDCore.SDK.Runtime.Libraries.ParameterDescription.IsProcedureName"/>, and
    /// the standard library's. Absent on every parameter a workspace declares.
    /// </remarks>
    public static readonly SymbolProperty<bool> ProcedureName = new(nameof(ProcedureName));
    /// <summary>
    /// Whether the argument given to a parameter of a library's member is meant to be a constant expression (<strong>MS-VBAL §5.6.16</strong>): text the
    /// member runs as a command, such as the SQL of a database library's <c>Execute</c>. The static pass states it of each argument a call binds to the
    /// parameter (<see cref="Semantics.ArgumentFact.IsConstantOnly"/>).
    /// </summary>
    /// <remarks>
    /// Set by the library's reader, off <see cref="RDCore.SDK.Runtime.Libraries.ParameterDescription.IsConstant"/>. Absent on every parameter a workspace
    /// declares.
    /// </remarks>
    public static readonly SymbolProperty<bool> ConstantOnly = new(nameof(ConstantOnly));

    /// <summary>
    /// What the text given to a library's parameter names (<see cref="RDCore.SDK.Runtime.Libraries.ParameterDescription.TextName"/>). Unset for any other
    /// parameter.
    /// </summary>
    /// <remarks>
    /// Set by the library's reader.
    /// </remarks>
    public static readonly SymbolProperty<RDCore.SDK.Runtime.Libraries.ParameterTextName> TextName = new(nameof(TextName));
    /// <summary>
    /// The value of a member of an enumeration that something other than the workspace's source declares: the library that stated it, or the standard library.
    /// </summary>
    /// <remarks>
    /// Such a member has no declaration to evaluate (<strong>MS-VBAL §5.2.3.4</strong>) and is allocated no storage, so the value travels with the symbol.
    /// Absent on a member a workspace declares.
    /// </remarks>
    public static readonly SymbolProperty<long> EnumValue = new(nameof(EnumValue));
    /// <summary>
    /// The name an object of a class of a referenced library is created by from a string - <c>CreateObject("Scripting.Dictionary")</c> - on a class
    /// that can be created, and on each of its members, so that a call of one is decided by an execution policy's rule for the name
    /// (<see cref="Runtime.ExecutionTarget.Of(Runtime.Abstract.Execution.ExternalCallRequest, out Runtime.ExecutionTarget?)"/>).
    /// </summary>
    public static readonly SymbolProperty<string> ProgId = new(nameof(ProgId));
    /// <summary>
    /// Whether RD-VBA adds a class, member, event, enumeration or constant to a referenced library: the type library it was exported from does not declare it
    /// (<see cref="RDCore.SDK.Runtime.Libraries.MemberDescription.IsAddition"/>). Hover and completion can show it as such. <see langword="false"/> when unset.
    /// </summary>
    public static readonly SymbolProperty<bool> LibraryAddition = new(nameof(LibraryAddition));
    /// <summary>
    /// The members of its class that a hidden default member of a library's class stands for (<see cref="RDCore.SDK.Semantics.DefaultMemberNames"/>,
    /// <see cref="RDCore.SDK.Runtime.Libraries.MemberDescription.WrittenAs"/>): what the code names when it writes an access of it out in full. Unset for any
    /// other member.
    /// </summary>
    public static readonly SymbolProperty<RDCore.SDK.Semantics.DefaultMemberNames> WrittenAs = new(nameof(WrittenAs));
    /// <summary>
    /// Whether a member of a library's class gives a collection that finds the controls of the member's object by their names
    /// (<see cref="RDCore.SDK.Runtime.Libraries.MemberDescription.GivesControlsByName"/>): <c>Controls</c> of a form, so that the name in
    /// <c>Controls("Text1")</c> is a use of the control <c>Text1</c>. Unset for any other member.
    /// </summary>
    public static readonly SymbolProperty<bool> GivesControlsByName = new(nameof(GivesControlsByName));

    /// <summary>
    /// What <c>TypeName</c> says of an object of a class of the standard library or of a referenced library, when it is not the class's name (<c>Object</c>,
    /// for the <c>UserForms</c> collection's; <c>Picture</c>, for a <c>StdPicture</c>, from <see cref="Runtime.Libraries.ClassDescription.TypeName"/>). Absent on
    /// every other class.
    /// </summary>
    public static readonly SymbolProperty<string> ReportedTypeName = new(nameof(ReportedTypeName));

    /// <summary>
    /// The class of a referenced library whose default interface a class of that library is (<c>ReturnBoolean</c>, on <c>MSForms.IReturnBoolean</c>): a type
    /// name of its own, with the class's members, which an object of the class is - and whose objects are of the class. Absent on every other class.
    /// </summary>
    public static readonly SymbolProperty<string> DefaultInterfaceOf = new(nameof(DefaultInterfaceOf));

    /// <summary>
    /// Whether a variable is declared with the <c>WithEvents</c> modifier (<strong>MS-VBAL §5.2.3.1.2</strong>): its
    /// declared type is a class with events, and the procedures of the module that are named for the variable and an
    /// event of the class handle that event of whatever object the variable currently holds.
    /// </summary>
    public static readonly SymbolProperty<bool> WithEvents = new(nameof(WithEvents));
    /// <summary>
    /// Whether a member of an interface has an implementation of its own, which is empty: a class that implements the
    /// interface and has no procedure for the member implements it with that one, and dispatching the member to such a
    /// class does nothing.
    /// </summary>
    /// <remarks>
    /// This is what lets <strong>MS-VBAL §5.3.1.9</strong> stand as it is written - a class module that implements an
    /// interface implements every one of its members - for an interface every class implements and few handle:
    /// <see cref="ClassLifecycleInterface"/>. A member with a default is implemented by every class, so no class is in
    /// breach and no rule has an exception. Only the language sets it; there is no source syntax for an interface
    /// member that implements itself. A host's own optional events, such as those of a document or a form, are the same
    /// thing.
    /// </remarks>
    public static readonly SymbolProperty<bool> DefaultImplementation = new(nameof(DefaultImplementation));
}
