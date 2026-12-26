using System.Collections.Immutable;

namespace RDCore.SDK.Runtime.Libraries;

/// <summary>
/// What a referenced library declares, as a file: the types a project that references the library can name, and the members of each.
/// </summary>
/// <remarks>
/// <para>
/// A library is known by its <see cref="Name"/>: a project references <c>Scripting</c>, and source code qualifies its types with that name, as if the library
/// were VBA code. <see cref="Origin"/> is the type library it was described from, with the identifier and version that the registry of that machine
/// gives it. When libraries of one name are several (<c>DAO</c>), a reference or a dependency that gives an identifier and a version
/// finds the description whose origin they are (<see cref="LibraryIdentity"/>); one that gives a name alone finds the library of the name.
/// </para>
/// <para>
/// The description is a file because what a library declares is needed where the library is not: a workspace is analyzed on a machine that does not have
/// Excel, and the symbols it needs are those of a description that ships with the platform. It is written by a tool that reads the library where it is,
/// or by hand for a library the platform defines itself, which no type library describes and which has no <see cref="Origin"/>; it is plain JSON
/// (<see cref="LibraryJson"/>) so that a change to one reads as a change in review.
/// </para>
/// <para>
/// What it holds is what a VBA project can name: enumerations, and classes with their members and events. A type is named in a description the way VBA source
/// names it (<see cref="ParameterDescription.Type"/>).
/// </para>
/// </remarks>
public sealed record class LibraryDescription
{
    /// <summary>
    /// The version of the format of the file, which a reader that does not know it refuses rather than misreads (<see cref="LibraryJson.CurrentFormatVersion"/>).
    /// </summary>
    public int FormatVersion { get; init; } = LibraryJson.CurrentFormatVersion;

    /// <summary>
    /// The name of the library: what a project references it by, and what qualifies the types it declares (<c>Excel.Worksheet</c>).
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// What the library says it is, in a sentence.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Where the description was made: the type library it was read from; <see langword="null"/> for a description written by hand, of a library the
    /// platform defines itself.
    /// </summary>
    public LibraryOrigin? Origin { get; init; }

    /// <summary>
    /// The libraries whose types this one's members are declared as, each by its name and, when the description says, the identifier and version of the type
    /// library it was built against. They are loaded with it, whether or not a project references them: a project that references Excel can use what Excel
    /// returns. A dependency whose name a project references is the library the project references (<strong>RD-VBAL §2.3.1.2</strong>).
    /// </summary>
    public ImmutableArray<LibraryIdentity> DependsOn { get; init; } = [];

    /// <summary>
    /// The enumerations the library declares.
    /// </summary>
    public ImmutableArray<EnumDescription> Enums { get; init; } = [];

    /// <summary>
    /// The classes the library declares.
    /// </summary>
    public ImmutableArray<ClassDescription> Classes { get; init; } = [];

    /// <summary>
    /// The modules the library declares: standard modules, whose members are procedures called on no object, and names of a project that references the
    /// library, as the standard library's are (<c>LoadPicture</c> of the OLE Automation library's <c>StdFunctions</c>). A module is not a type.
    /// </summary>
    /// <remarks>
    /// Stated from format version 3 of the file (<see cref="LibraryJson.CurrentFormatVersion"/>).
    /// </remarks>
    public ImmutableArray<ModuleDescription> Modules { get; init; } = [];

    /// <summary>
    /// This description, with what <paramref name="replaced"/> states that a type library cannot: each member of a class or a module that is design-time only
    /// there (<see cref="MemberDescription.IsDesignTimeOnly"/>) or gives controls by name (<see cref="MemberDescription.GivesControlsByName"/>), the members
    /// each hidden default member stands for (<see cref="MemberDescription.WrittenAs"/>) and each parameter that is given the name of a procedure
    /// (<see cref="ParameterDescription.IsProcedureName"/>), that is meant to be given a constant (<see cref="ParameterDescription.IsConstant"/>) or whose
    /// text names something of the program (<see cref="ParameterDescription.TextName"/>), taken from the member of <paramref name="replaced"/> of the same class or
    /// module, name and kind (and the same name, for a parameter), ignoring case; the name an object of a class reports
    /// (<see cref="ClassDescription.TypeName"/>) and the classes it is as well (<see cref="ClassDescription.Implements"/>), taken from the class of the same
    /// name; and what RD-VBA adds to the library (<see cref="MemberDescription.IsAddition"/>): a class, an enumeration, an enumeration member, a class or
    /// module member, an event or a constant that <paramref name="replaced"/> states is added and this description does not declare, and, of a module it does
    /// not declare, a module of the name with the members and constants that are added.
    /// </summary>
    /// <remarks>
    /// Call it on a description exported from a type library that replaces the file of an earlier export. The type library declares a property that is
    /// design-time only the same way as a read-only one, and cannot state the other facts at all, so the earlier file is the only place they are stated.
    /// What is added to an owner this description declares follows what the owner declares.
    /// </remarks>
    /// <param name="replaced">The description this one replaces; <see langword="null"/> for none, which leaves this one as it is.</param>
    /// <param name="lost">
    /// What <paramref name="replaced"/> states and this description has no owner to keep it in, as <c>Class</c> for a class that states its type name or the
    /// classes it is as well, and <c>Class.Member</c>, <c>Class.Member(Parameter)</c> or <c>Enum.Member</c> for the rest, sorted; empty when none.
    /// </param>
    /// <returns>The description, with the facts <paramref name="replaced"/> states about what it declares and what RD-VBA adds to it.</returns>
    public LibraryDescription KeepingWhatTypeLibrariesCannotState(LibraryDescription? replaced, out IReadOnlyList<string> lost)
    {
        if (replaced is null)
        {
            lost = [];
            return this;
        }

        var earlier = new Dictionary<string, MemberDescription>(StringComparer.OrdinalIgnoreCase);
        var stated = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var earlierParameters = new Dictionary<string, ParameterDescription>(StringComparer.OrdinalIgnoreCase);
        void Note(string kind, string owner, ImmutableArray<MemberDescription> members)
        {
            foreach (var member in members)
            {
                var key = KeyOf(kind, owner, member);
                earlier.TryAdd(key, member);
                if (member.IsDesignTimeOnly || member.GivesControlsByName || member.WrittenAs is not null)
                {
                    stated.TryAdd(key, $"{owner}.{member.Name}");
                }
                foreach (var parameter in member.Parameters.Where(parameter =>
                    parameter.IsProcedureName || parameter.IsConstant || parameter.TextName is not null))
                {
                    var parameterKey = $"{key}({parameter.Name})";
                    earlierParameters.TryAdd(parameterKey, parameter);
                    stated.TryAdd(parameterKey, $"{owner}.{member.Name}({parameter.Name})");
                }
            }
        }

        foreach (var owner in replaced.Classes)
        {
            Note("class", owner.Name, owner.Members);
        }
        foreach (var owner in replaced.Modules)
        {
            Note("module", owner.Name, owner.Members);
        }

        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ImmutableArray<MemberDescription> Carry(string kind, string owner, ImmutableArray<MemberDescription> members) =>
        [
            .. members.Select(member =>
            {
                var key = KeyOf(kind, owner, member);
                var carried = earlier.TryGetValue(key, out var was) && stated.ContainsKey(key) && kept.Add(key)
                    ? member with
                    {
                        IsDesignTimeOnly = member.IsDesignTimeOnly || was.IsDesignTimeOnly,
                        GivesControlsByName = member.GivesControlsByName || was.GivesControlsByName,
                        WrittenAs = was.WrittenAs ?? member.WrittenAs,
                    }
                    : member;
                return carried with
                {
                    Parameters =
                    [
                        .. carried.Parameters.Select(parameter =>
                            $"{key}({parameter.Name})" is var parameterKey && earlierParameters.TryGetValue(parameterKey, out var wasParameter)
                                && kept.Add(parameterKey)
                                ? parameter with
                                {
                                    IsProcedureName = parameter.IsProcedureName || wasParameter.IsProcedureName,
                                    IsConstant = parameter.IsConstant || wasParameter.IsConstant,
                                    TextName = wasParameter.TextName ?? parameter.TextName,
                                }
                                : parameter),
                    ],
                };
            }),
        ];

        var result = this with
        {
            Classes = [.. Classes.Select(owner => owner with { Members = Carry("class", owner.Name, owner.Members) })],
            Modules = [.. Modules.Select(owner => owner with { Members = Carry("module", owner.Name, owner.Members) })],
        };

        var unplaced = new List<string>();
        result = KeepingAdditions(result, replaced, unplaced, (kind, owner, member) =>
        {
            var key = KeyOf(kind, owner, member);
            kept.Add(key);
            foreach (var parameter in member.Parameters)
            {
                kept.Add($"{key}({parameter.Name})");
            }
        });

        lost =
        [
            .. stated.Where(entry => !kept.Contains(entry.Key)).Select(entry => entry.Value).Concat(unplaced).Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase),
        ];
        return result;
    }

    // what RD-VBA adds that the type library does not declare, and what a class states of its objects: kept in the owner of the name this description declares,
    // or carried with the owner when the owner is itself added. An owner that is not declared is listed as unplaced.
    private static LibraryDescription KeepingAdditions(LibraryDescription result, LibraryDescription replaced, List<string> unplaced,
        Action<string, string, MemberDescription> carried)
    {
        static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        static bool SameMember(MemberDescription left, MemberDescription right) => Same(left.Name, right.Name) && left.Kind == right.Kind;
        static ImmutableArray<T> Added<T>(ImmutableArray<T> declared, ImmutableArray<T> was, Func<T, bool> isAddition, Func<T, T, bool> same) =>
            declared.AddRange(was.Where(item => isAddition(item) && !declared.Any(now => same(now, item))));

        var classes = result.Classes.ToList();
        foreach (var was in replaced.Classes)
        {
            var at = classes.FindIndex(now => Same(now.Name, was.Name));
            if (at < 0)
            {
                if (was.IsAddition)
                {
                    classes.Add(was);
                    foreach (var member in was.Members)
                    {
                        carried("class", was.Name, member);
                    }
                    continue;
                }

                if (was.TypeName is not null || !was.Implements.IsEmpty)
                {
                    unplaced.Add(was.Name);
                }
                unplaced.AddRange(was.Members.Where(member => member.IsAddition).Select(member => $"{was.Name}.{member.Name}"));
                unplaced.AddRange(was.Events.Where(raised => raised.IsAddition).Select(raised => $"{was.Name}.{raised.Name}"));
                continue;
            }

            var declared = classes[at];
            var members = Added(declared.Members, was.Members, member => member.IsAddition, SameMember);
            foreach (var member in members.Skip(declared.Members.Length))
            {
                carried("class", was.Name, member);
            }
            classes[at] = declared with
            {
                TypeName = declared.TypeName ?? was.TypeName,
                Implements = [.. declared.Implements.Concat(was.Implements).Distinct(StringComparer.OrdinalIgnoreCase)],
                Members = members,
                Events = Added(declared.Events, was.Events, raised => raised.IsAddition, (left, right) => Same(left.Name, right.Name)),
            };
        }

        var enums = result.Enums.ToList();
        foreach (var was in replaced.Enums)
        {
            var at = enums.FindIndex(now => Same(now.Name, was.Name));
            if (at < 0)
            {
                if (was.IsAddition)
                {
                    enums.Add(was);
                }
                else
                {
                    unplaced.AddRange(was.Members.Where(member => member.IsAddition).Select(member => $"{was.Name}.{member.Name}"));
                }
                continue;
            }

            enums[at] = enums[at] with
            {
                Members = Added(enums[at].Members, was.Members, member => member.IsAddition, (left, right) => Same(left.Name, right.Name)),
            };
        }

        var modules = result.Modules.ToList();
        foreach (var was in replaced.Modules)
        {
            var at = modules.FindIndex(now => Same(now.Name, was.Name));
            var declared = at < 0 ? was with { Members = [], Constants = [] } : modules[at];
            var members = Added(declared.Members, was.Members, member => member.IsAddition, SameMember);
            foreach (var member in members.Skip(declared.Members.Length))
            {
                carried("module", was.Name, member);
            }
            var constants = Added(declared.Constants, was.Constants, constant => constant.IsAddition, (left, right) => Same(left.Name, right.Name));
            declared = declared with { Members = members, Constants = constants };
            if (at >= 0)
            {
                modules[at] = declared;
            }
            else if (members.Length + constants.Length > 0)
            {
                modules.Add(declared);
            }
        }

        return result with { Classes = [.. classes], Enums = [.. enums], Modules = [.. modules] };
    }

    // the accessors of a property share its name: the kind tells them apart.
    private static string KeyOf(string kind, string owner, MemberDescription member) => $"{kind}:{owner}.{member.Name}/{member.Kind}";
}

/// <summary>
/// Where a library description was made: the type library it describes, which a reference that gives an identifier and a version finds it by
/// (<see cref="LibraryIdentity.Of"/>). Source code resolves no name by it.
/// </summary>
public sealed record class LibraryOrigin
{
    /// <summary>
    /// The identifier of the type library, when it has one.
    /// </summary>
    public string? Guid { get; init; }

    /// <summary>
    /// The version of the type library the description was made from, as <c>major.minor</c>.
    /// </summary>
    public string? Version { get; init; }

    /// <summary>The file the library was read from.</summary>
    public string? File { get; init; }

    /// <summary>What made the description.</summary>
    public string? ExportedBy { get; init; }
}

/// <summary>
/// An enumeration a library declares (<strong>MS-VBAL §5.2.3.4</strong>).
/// </summary>
public sealed record class EnumDescription
{
    /// <summary>The name of the enumeration.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>What the library says the enumeration is.</summary>
    public string? Description { get; init; }

    /// <summary>Whether the library leaves it out of what it shows.</summary>
    public bool IsHidden { get; init; }

    /// <summary>
    /// Whether RD-VBA adds the enumeration to the library (<see cref="MemberDescription.IsAddition"/>).
    /// </summary>
    public bool IsAddition { get; init; }

    /// <summary>The members of the enumeration, in declaration order.</summary>
    public ImmutableArray<EnumMemberDescription> Members { get; init; } = [];
}

/// <summary>
/// A member of an enumeration a library declares.
/// </summary>
public sealed record class EnumMemberDescription
{
    /// <summary>The name of the member.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Its value.</summary>
    public long Value { get; init; }

    /// <summary>What the library says it is.</summary>
    public string? Description { get; init; }

    /// <summary>Whether the library leaves it out of what it shows.</summary>
    public bool IsHidden { get; init; }

    /// <summary>
    /// Whether RD-VBA adds the member to the enumeration (<see cref="MemberDescription.IsAddition"/>).
    /// </summary>
    public bool IsAddition { get; init; }
}

/// <summary>
/// A class a library declares.
/// </summary>
public sealed record class ClassDescription
{
    /// <summary>The name of the class.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>What the library says the class is.</summary>
    public string? Description { get; init; }

    /// <summary>
    /// The name an object of the class is created by from a string - <c>CreateObject("Scripting.Dictionary")</c> - when it can be.
    /// </summary>
    public string? ProgId { get; init; }

    /// <summary>
    /// Whether the class can be created: with <c>New</c>, or by its <see cref="ProgId"/>. A class that is not is only ever obtained from another object.
    /// </summary>
    public bool IsCreatable { get; init; }

    /// <summary>Whether the library leaves it out of what it shows.</summary>
    public bool IsHidden { get; init; }

    /// <summary>
    /// Whether RD-VBA adds the class to the library (<see cref="MemberDescription.IsAddition"/>).
    /// </summary>
    public bool IsAddition { get; init; }

    /// <summary>
    /// Whether the class is the one the library's host is, which a host makes members of implicitly available (<c>Excel.Application</c>). Its members are never
    /// names of a project that references the library: a project says which object it is talking to.
    /// </summary>
    /// <remarks>
    /// The Visual Basic 6.0 library's <c>Global</c> is the exception: <see cref="LibrarySymbolReader"/> reads it as a standard module of the library, like
    /// VBA's own global module, so that its members are names of the project (<c>Forms</c>, <c>VB.Forms</c>, <c>VB.Global.Forms</c>).
    /// </remarks>
    public bool IsApplication { get; init; }

    /// <summary>
    /// The name of the interface the class's <see cref="Members"/> are declared by, when it is not the class's own: <c>IReturnBoolean</c> of Microsoft Forms'
    /// <c>ReturnBoolean</c>, <c>_Worksheet</c> of Excel's <c>Worksheet</c>. It is a type name of the library too, which a program can declare a variable as
    /// (<c>As MSForms.IReturnBoolean</c>), and which an object of the class is; <see langword="null"/> for a class whose interface is not described.
    /// </summary>
    public string? DefaultInterface { get; init; }

    /// <summary>Whether the library leaves the <see cref="DefaultInterface"/> out of what it shows.</summary>
    public bool IsDefaultInterfaceHidden { get; init; }

    /// <summary>
    /// What <c>TypeName</c> (MS-VBAL §6.1.2.7.1.12) says of an object of the class, when it is not the class's name: <c>Picture</c>, for the OLE Automation
    /// library's <c>StdPicture</c>, whose objects report the name of their dispatch interface. <see langword="null"/> for a class whose objects report its name.
    /// </summary>
    /// <remarks>
    /// MS-VBA asks the object for the name, and a type library does not say which one an object gives: <c>Scripting.Dictionary</c> reports its class and
    /// <c>StdPicture</c> its interface, though both have a <see cref="DefaultInterface"/>. So this is stated from what was observed and never derived, and a
    /// description exported from a type library leaves it out, and keeps it again through <see cref="LibraryDescription.KeepingWhatTypeLibrariesCannotState"/>.
    /// A file states it from format version 4 (<see cref="LibraryJson.CurrentFormatVersion"/>).
    /// </remarks>
    public string? TypeName { get; init; }

    /// <summary>
    /// The classes, of this library or of one it depends on (<see cref="LibraryDescription.DependsOn"/>), that an object of the class is as well: an object
    /// of RDForms' <c>Font</c> is an OLE Automation <c>StdFont</c> too, so <c>TypeOf f Is stdole.StdFont</c> and <c>TypeOf f Is RDForms.Font</c> both
    /// hold, and a variable of either type takes the object. A class of another library is qualified with that library's name
    /// (<c>stdole.StdFont</c>), and one of this library is not (<c>Font</c>). Empty for a class whose objects are of no other class.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="LibrarySymbolReader"/> reads each as one of the class symbol's <see cref="Model.Symbols.VBClassModuleSymbol.ImplementedInterfaces"/>,
    /// after its <see cref="DefaultInterface"/>, and the class's type has the type of each among its
    /// <see cref="Model.Types.Complex.VBClassType.Supertypes"/>, whatever the order of the libraries it is given. A name
    /// that names none of the classes read, or names the class itself, is left out, and a class named twice is there once.
    /// </para>
    /// <para>
    /// A type library states the interfaces a class implements, not the classes its objects are, so a description exported from one has none, and keeps
    /// them again through <see cref="LibraryDescription.KeepingWhatTypeLibrariesCannotState"/>. A file states it from format version 6
    /// (<see cref="LibraryJson.CurrentFormatVersion"/>).
    /// </para>
    /// </remarks>
    public ImmutableArray<string> Implements { get; init; } = [];

    /// <summary>The members of the class, in declaration order.</summary>
    public ImmutableArray<MemberDescription> Members { get; init; } = [];

    /// <summary>The events the class raises, in declaration order.</summary>
    public ImmutableArray<EventDescription> Events { get; init; } = [];
}

/// <summary>
/// A module a library declares: a type library's module, whose functions a project that references the library calls by name, or qualified by the library and
/// the module (<c>stdole.StdFunctions.LoadPicture</c>).
/// </summary>
public sealed record class ModuleDescription
{
    /// <summary>
    /// The name of the module.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// What the library says the module is.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Whether the library leaves it out of what it shows.
    /// </summary>
    public bool IsHidden { get; init; }

    /// <summary>
    /// The procedures of the module, in declaration order: each is a <see cref="MemberKind.Method"/>, a <c>Function</c> when it has a
    /// <see cref="MemberDescription.Type"/>.
    /// </summary>
    public ImmutableArray<MemberDescription> Members { get; init; } = [];

    /// <summary>
    /// The constants of the module, in declaration order: names of a project that references the library, as a standard module's <c>Public Const</c> are
    /// (<c>dbLangGeneral</c> of DAO's <c>LanguageConstants</c>).
    /// </summary>
    public ImmutableArray<ConstantDescription> Constants { get; init; } = [];
}

/// <summary>
/// A constant of a module a library declares (<strong>MS-VBAL §5.2.3.2</strong>).
/// </summary>
public sealed record class ConstantDescription
{
    /// <summary>
    /// The name of the constant.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// The declared type of the constant, written as VBA source writes it (<see cref="ParameterDescription.Type"/>): an intrinsic type other than an object.
    /// </summary>
    public string Type { get; init; } = "Variant";

    /// <summary>
    /// The value of the constant, written as a VBA literal: <c>True</c> or <c>False</c>, a number, or a string in double quotes. A constant whose value is not
    /// one of these is not read as a symbol.
    /// </summary>
    public string? Value { get; init; }

    /// <summary>
    /// What the library says the constant is.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Whether the library leaves it out of what it shows.
    /// </summary>
    public bool IsHidden { get; init; }

    /// <summary>
    /// Whether RD-VBA adds the constant to the library (<see cref="MemberDescription.IsAddition"/>).
    /// </summary>
    public bool IsAddition { get; init; }
}

/// <summary>
/// What a member of a class is.
/// </summary>
public enum MemberKind
{
    /// <summary>A <c>Sub</c>, or a <c>Function</c> when it has a <see cref="MemberDescription.Type"/>.</summary>
    Method = 0,

    /// <summary>A <c>Property Get</c>.</summary>
    PropertyGet = 1,

    /// <summary>A <c>Property Let</c>.</summary>
    PropertyLet = 2,

    /// <summary>A <c>Property Set</c>.</summary>
    PropertySet = 3,
}

/// <summary>
/// A member of a class a library declares.
/// </summary>
public sealed record class MemberDescription
{
    /// <summary>The name of the member.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>What the member is.</summary>
    public MemberKind Kind { get; init; }

    /// <summary>
    /// The type the member returns, or <see langword="null"/> for one that returns none: a <c>Sub</c>, a <c>Property Let</c>, a <c>Property Set</c>.
    /// </summary>
    public string? Type { get; init; }

    /// <summary>
    /// The dispatch identifier the library gives the member, when it gives one. <c>0</c> marks the default member of a class and <c>-4</c> its enumerator.
    /// </summary>
    public int? DispId { get; init; }

    /// <summary>What the library says the member is.</summary>
    public string? Description { get; init; }

    /// <summary>Whether the library leaves it out of what it shows.</summary>
    public bool IsHidden { get; init; }

    /// <summary>
    /// Whether the member is a property that a form's designer sets and that a program can only read: assigned while the program runs, late-bound, it raises
    /// run-time error 382, "'<em>name</em>' property cannot be set at run time". Stated on the <see cref="MemberKind.PropertyGet"/> of a property the library declares
    /// with no <see cref="MemberKind.PropertyLet"/> or <see cref="MemberKind.PropertySet"/>. Such a property that is not design-time only is read-only, and
    /// the same assignment raises run-time error 383, "'<em>name</em>' property is read-only".
    /// </summary>
    /// <remarks>
    /// A type library does not say which of the two a property is: both are a property get alone, with the same flags. So the fact is measured and stated in
    /// the library's file (<c>"isDesignTimeOnly": true</c>), which a description exported again keeps through
    /// <see cref="LibraryDescription.KeepingWhatTypeLibrariesCannotState"/>. The Visual Basic 6.0 library's is measured with VB6, by assigning each such
    /// property of its controls and its form while a program runs, through an <c>Object</c>, a
    /// <c>Control</c>, the form's <c>Controls</c> and a <c>Variant</c>: every one refuses the assignment, after the value is coerced to the property's type.
    /// </remarks>
    public bool IsDesignTimeOnly { get; init; }

    /// <summary>
    /// Whether the member gives a collection that finds the controls of the member's object by their names: <c>Controls</c> of a form or of a frame, so that
    /// <c>Controls("Text1")</c> is the control named <c>Text1</c>. State it on each member of a class that gives such a collection, its hidden default member
    /// included when that is how <c>Form1!Text1</c> finds the control.
    /// </summary>
    /// <remarks>
    /// It tells an editor that a name given to the collection, as a string or after <c>!</c>, is a use of the control of that name. It changes nothing in how a
    /// program runs. A type library cannot state it, so the file states it (<c>"givesControlsByName": true</c>, written only where it is
    /// <see langword="true"/>), and a description exported again keeps it through <see cref="LibraryDescription.KeepingWhatTypeLibrariesCannotState"/>.
    /// A file states it from format version 10 (<see cref="LibraryJson.CurrentFormatVersion"/>).
    /// </remarks>
    public bool GivesControlsByName { get; init; }

    /// <summary>
    /// Whether RD-VBA adds the member to the library's class: the type library the description was exported from does not declare it, and RD-VBA provides it
    /// (a control's <c>Opacity</c> in the Visual Basic 6.0 library). Hover and completion can show it as such.
    /// </summary>
    /// <remarks>
    /// A type library cannot state it, so a description exported from one has none. It is stated in the file (<c>"isAddition": true</c>) by whoever describes
    /// the library with what RD-VBA adds to it, and is left out where it is <see langword="false"/>; a description exported again keeps what is added through
    /// <see cref="LibraryDescription.KeepingWhatTypeLibrariesCannotState"/>. A file states it from format version 5
    /// (<see cref="LibraryJson.CurrentFormatVersion"/>).
    /// </remarks>
    public bool IsAddition { get; init; }

    /// <summary>
    /// The members of the class that the member stands for, when it is a hidden default member (<see cref="DispId"/> <c>0</c>) whose name the code does not
    /// write: Excel's <c>Range._Default</c> is <c>Item</c> given arguments and <c>Value</c> given none. A code fix that writes a default member access out
    /// in full names them (<see cref="RDCore.SDK.Semantics.DefaultMemberFact.WrittenAs"/>). <see langword="null"/> when the file states none.
    /// </summary>
    /// <remarks>
    /// A type library cannot state it, so it is stated in the file (<c>"writtenAs": { "withArguments": "Item", "withoutArguments": "Value" }</c>), which a
    /// description exported again keeps through <see cref="LibraryDescription.KeepingWhatTypeLibrariesCannotState"/>. A file states it from format version 7
    /// (<see cref="LibraryJson.CurrentFormatVersion"/>).
    /// </remarks>
    public RDCore.SDK.Semantics.DefaultMemberNames? WrittenAs { get; init; }

    /// <summary>The parameters of the member, in declaration order.</summary>
    public ImmutableArray<ParameterDescription> Parameters { get; init; } = [];
}

/// <summary>
/// What a text given to a parameter of a library's member can name, of the program that calls it.
/// </summary>
public enum TextNameKind
{
    /// <summary>
    /// Nothing: the text is only text.
    /// </summary>
    None,

    /// <summary>
    /// A class module, by its name: <c>"SystemClock"</c>. Before a dot, the name of its project: <c>"Shop.IPrices"</c>.
    /// </summary>
    Class,

    /// <summary>
    /// A public <c>Function</c> of a standard module, as exactly its module and its name: <c>"Factories.Clock"</c>.
    /// </summary>
    Function,

    /// <summary>
    /// Either: a text with a dot is a <see cref="Function"/>, and one without is a <see cref="Class"/>.
    /// </summary>
    ClassOrFunction,
}

/// <summary>
/// What the text given to a parameter names, and what it is for.
/// </summary>
/// <remarks>
/// For a parameter whose text is exactly one name of the calling program, which the library looks up as written. An editor treats it as a use of what it
/// names: a rename edits it without a question. A parameter by which a host may find a procedure in other ways states
/// <see cref="ParameterDescription.IsProcedureName"/> instead. Where a parameter states both, this one is read.
/// </remarks>
public sealed record class ParameterTextName
{
    /// <summary>
    /// What the text can name.
    /// </summary>
    public TextNameKind Names { get; init; }

    /// <summary>
    /// The parameter of the same member whose text names the type this one provides: <c>"Name"</c> for a factory. The class named here, or the type the
    /// function named here returns, is that class or implements it. <see langword="null"/> when it provides none. Where it names no parameter of the
    /// member, whether the type fits is not known, and nothing is said of it.
    /// </summary>
    public string? GivesTypeOf { get; init; }
}

/// <summary>
/// A parameter of a member or of an event.
/// </summary>
public sealed record class ParameterDescription
{
    /// <summary>The name of the parameter.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// The type of the parameter, written as VBA source writes it: an intrinsic type (<c>Long</c>, <c>Variant</c>), a type of the library (<c>Worksheet</c>),
    /// a type of another library (<c>Office.CommandBar</c>), or any of them as an array (<c>String()</c>).
    /// </summary>
    public string Type { get; init; } = "Variant";

    /// <summary>Whether it is passed by value. A parameter is passed by reference unless it says otherwise.</summary>
    public bool IsByVal { get; init; }

    /// <summary>Whether the argument may be left out.</summary>
    public bool IsOptional { get; init; }

    /// <summary>
    /// The value an optional parameter takes when its argument is left out, written as a VBA literal, when the library states one. One stated of a parameter
    /// of type <c>Object</c> or of a class is not read: the parameter is <c>Nothing</c> when its argument is left out.
    /// </summary>
    public string? DefaultValue { get; init; }

    /// <summary>Whether it is a <c>ParamArray</c>.</summary>
    public bool IsParamArray { get; init; }

    /// <summary>
    /// Whether the parameter is given, as a string, the name of a procedure: one the member calls by that name (Excel's <c>Application.Run</c> in
    /// <c>Macro</c>, Word's in <c>MacroName</c>, an <c>OnAction</c> property's <c>Property Let</c> in <c>Value</c>), or one it reads or sets the options
    /// of (<c>CodeModule.ProcBodyLine</c> in <c>ProcName</c>, <c>Application.MacroOptions</c> in <c>Macro</c>). A rename of the procedure renames it in a
    /// string given to the parameter.
    /// </summary>
    /// <remarks>
    /// A type library cannot state it, so the file states it (<c>"isProcedureName": true</c>, written only where it is <see langword="true"/>), and a
    /// description exported again keeps it through <see cref="LibraryDescription.KeepingWhatTypeLibrariesCannotState"/>. A file states it from format
    /// version 8 (<see cref="LibraryJson.CurrentFormatVersion"/>).
    /// </remarks>
    public bool IsProcedureName { get; init; }

    /// <summary>
    /// Whether the argument given to the parameter is meant to be a constant expression (<strong>MS-VBAL §5.6.16</strong>): text the member runs as a
    /// command, such as the SQL of a database library's <c>Execute</c>, whose values a call gives apart, as other arguments. The static pass states it of
    /// each argument a call binds to the parameter (<see cref="Semantics.ArgumentFact.IsConstantOnly"/>), so that an analyzer can report an argument that is
    /// not one. Nothing refuses a call for it.
    /// </summary>
    /// <remarks>
    /// A type library cannot state it, so the file states it (<c>"isConstant": true</c>, written only where it is <see langword="true"/>), and a description
    /// exported again keeps it through <see cref="LibraryDescription.KeepingWhatTypeLibrariesCannotState"/>. A file states it from format version 9
    /// (<see cref="LibraryJson.CurrentFormatVersion"/>).
    /// </remarks>
    public bool IsConstant { get; init; }

    /// <summary>
    /// What the text given to the parameter names, of the calling program; <see langword="null"/> when it is only text.
    /// </summary>
    /// <remarks>
    /// A type library cannot state it, so the file states it (<c>"textName": { "names": "classOrFunction", "givesTypeOf": "Name" }</c>), and a description
    /// exported again keeps it through <see cref="LibraryDescription.KeepingWhatTypeLibrariesCannotState"/>. A file states it from format version 11
    /// (<see cref="LibraryJson.CurrentFormatVersion"/>). It is ignored on a <c>ParamArray</c>.
    /// </remarks>
    public ParameterTextName? TextName { get; init; }
}

/// <summary>
/// An event a class raises.
/// </summary>
public sealed record class EventDescription
{
    /// <summary>The name of the event.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>What the library says the event is.</summary>
    public string? Description { get; init; }

    /// <summary>
    /// Whether RD-VBA adds the event to the library's class (<see cref="MemberDescription.IsAddition"/>).
    /// </summary>
    public bool IsAddition { get; init; }

    /// <summary>The parameters a handler of the event receives, in declaration order.</summary>
    public ImmutableArray<ParameterDescription> Parameters { get; init; } = [];
}
