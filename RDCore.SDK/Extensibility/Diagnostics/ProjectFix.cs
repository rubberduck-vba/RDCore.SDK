using System.Globalization;
using System.Resources;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using RDCore.SDK.Runtime.Libraries;
using RDCore.SDK.Workspace;

namespace RDCore.SDK.Extensibility.Diagnostics;

/// <summary>
/// A change of the project that fixes a finding: what the project file (<see cref="ProjectFile"/>) is to say of the module the finding is in, or of the
/// libraries the project references, which the language server writes in the project file of the workspace when the fix is taken.
/// </summary>
/// <remarks>
/// <para>
/// An analyzer is not given the project file, and does not edit its text: it says what is to change (<see cref="Changes"/>), and the platform changes the
/// project, writes its project file and loads the workspace the file then lists. The code action of such a fix is a command the language server runs
/// (<see cref="Semantics.Refactoring.ServerCommands.ChangeProject"/>), which is offered only when every change can be made (<see cref="ApplyTo"/>).
/// </para>
/// <para>
/// No change edits the text of a module: a module that is removed from the project keeps its file where it is, and is not loaded.
/// </para>
/// </remarks>
public sealed record class ProjectFix
{
    /// <summary>
    /// What the code action that changes the project is called, in the language of the analyzer's messages: what the project file is to say, as
    /// <c>Reference the Excel library</c>.
    /// </summary>
    [JsonProperty("title")]
    public string Title { get; init; } = string.Empty;

    /// <summary>
    /// The changes, made in this order.
    /// </summary>
    [JsonProperty("changes")]
    public IReadOnlyList<ProjectChange> Changes { get; init; } = [];

    /// <summary>
    /// Whether the changes change what the code does, as removing a module whose code runs does. Such a fix is never one a client may apply without
    /// showing it (<strong>LSP 3.17</strong> <c>CodeAction.isPreferred</c>).
    /// </summary>
    [JsonProperty("changesBehavior", DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool ChangesBehavior { get; init; }

    /// <summary>
    /// The project, with the changes made: each change of <see cref="Changes"/>, in order, to the project the one before it made.
    /// </summary>
    /// <param name="project">The project the finding was made of.</param>
    /// <param name="module">The URI of the document the finding is in: the module a change of a module changes.</param>
    /// <param name="libraries">The descriptions of the libraries a project can reference: what a reference that is added refers to.</param>
    /// <param name="refused">The first change that cannot be made; <see langword="null"/> when every one can.</param>
    /// <returns>
    /// The changed project, which is the project itself when no change changes it; <see langword="null"/> when a change cannot be made, and none of them is.
    /// </returns>
    public ProjectFile? ApplyTo(ProjectFile project, Uri module, ILibrarySource libraries, out ProjectChange? refused)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(libraries);

        var changed = project;
        foreach (var change in Changes)
        {
            if (change.ApplyTo(changed, module, libraries) is not { } next)
            {
                refused = change;
                return null;
            }

            changed = next;
        }

        refused = null;
        return changed;
    }
}

/// <summary>
/// What a change of the project (<see cref="ProjectChange"/>) changes.
/// </summary>
public enum ProjectChangeKind
{
    /// <summary>
    /// The project references a library (<see cref="ProjectChange.Library"/>), after the libraries it references already.
    /// </summary>
    AddReference,

    /// <summary>
    /// The module the finding is in is removed from the project: the project file does not list it. Its file is kept.
    /// </summary>
    RemoveModule,

    /// <summary>
    /// The module the finding is in is the code of a host document of a class (<see cref="ProjectChange.DocumentClass"/>), which the project file states as
    /// its <see cref="RDCoreModule.Super"/>.
    /// </summary>
    SetDocumentClass,

    /// <summary>
    /// The reference to the library or project named <see cref="ProjectChange.Library"/> is dropped from the project file's <c>References</c>.
    /// </summary>
    RemoveReference,

    /// <summary>
    /// The project references the library <see cref="ProjectChange.Library"/> in place of the reference named <see cref="ProjectChange.Replaces"/>: the library
    /// takes the place of that reference in the list of references.
    /// </summary>
    ReplaceReference,
}

/// <summary>
/// One change of the project, which a <see cref="ProjectFix"/> makes: a library the project is to reference, or what it is to say of the module a finding is
/// in.
/// </summary>
public sealed record class ProjectChange
{
    /// <summary>
    /// What the change changes.
    /// </summary>
    [JsonProperty("kind")]
    [JsonConverter(typeof(StringEnumConverter))]
    public ProjectChangeKind Kind { get; init; }

    /// <summary>
    /// The name of the library the project is to reference (<see cref="ProjectChangeKind.AddReference"/>, <see cref="ProjectChangeKind.ReplaceReference"/>),
    /// as source code qualifies its types with it: <c>Excel</c>; or the name of the reference the project is to drop
    /// (<see cref="ProjectChangeKind.RemoveReference"/>), as the project file writes it. <see langword="null"/> for another change.
    /// </summary>
    [JsonProperty("library", NullValueHandling = NullValueHandling.Ignore)]
    public string? Library { get; init; }

    /// <summary>
    /// The name of the reference that <see cref="Library"/> takes the place of (<see cref="ProjectChangeKind.ReplaceReference"/>), as the project file writes
    /// it. <see langword="null"/> for another change.
    /// </summary>
    [JsonProperty("replaces", NullValueHandling = NullValueHandling.Ignore)]
    public string? Replaces { get; init; }

    /// <summary>
    /// The class of the host document the module is the code of (<see cref="ProjectChangeKind.SetDocumentClass"/>); <see langword="null"/> for another change.
    /// </summary>
    [JsonProperty("documentClass", NullValueHandling = NullValueHandling.Ignore)]
    [JsonConverter(typeof(StringEnumConverter))]
    public DocClassType? DocumentClass { get; init; }

    /// <summary>
    /// The project is to reference a library.
    /// </summary>
    /// <param name="library">The name of the library: <c>Excel</c>.</param>
    public static ProjectChange AddReference(string library) => new() { Kind = ProjectChangeKind.AddReference, Library = library };

    /// <summary>
    /// The module the finding is in is to be removed from the project.
    /// </summary>
    public static ProjectChange RemoveModule() => new() { Kind = ProjectChangeKind.RemoveModule };

    /// <summary>
    /// The module the finding is in is to be the code of a host's document of a class.
    /// </summary>
    /// <param name="documentClass">The class of the document.</param>
    public static ProjectChange SetDocumentClass(DocClassType documentClass) => new() { Kind = ProjectChangeKind.SetDocumentClass, DocumentClass = documentClass };

    /// <summary>
    /// The project is to drop its reference to a library, or to another project of the workspace.
    /// </summary>
    /// <param name="reference">The name of the reference, as the project file writes it.</param>
    /// <returns>The change of kind <see cref="ProjectChangeKind.RemoveReference"/>, whose <see cref="Library"/> is the name.</returns>
    public static ProjectChange RemoveReference(string reference) => new() { Kind = ProjectChangeKind.RemoveReference, Library = reference };

    /// <summary>
    /// The project is to reference a library in place of one of its references.
    /// </summary>
    /// <param name="replaced">The name of the reference that is replaced, as the project file writes it.</param>
    /// <param name="library">The name of the library the project is to reference: <c>Scripting</c>.</param>
    /// <returns>
    /// The change of kind <see cref="ProjectChangeKind.ReplaceReference"/>, whose <see cref="Library"/> is the library and whose <see cref="Replaces"/> is the
    /// replaced name.
    /// </returns>
    public static ProjectChange ReplaceReference(string replaced, string library)
        => new() { Kind = ProjectChangeKind.ReplaceReference, Library = library, Replaces = replaced };

    /// <summary>
    /// The project, with the change made.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A library is referenced after every library the project references already: a reference that occurs earlier in the list has the higher precedence
    /// (<strong>MS-VBAL §4.1</strong>), so a name that one of them declares too keeps meaning theirs. The reference is to the type library the library's
    /// description was made from, by its identifier and version (<see cref="LibraryIdentity.Of"/>). A project that references a library of the name already is
    /// not changed. When no library description has the name, the change cannot be made.
    /// </para>
    /// <para>
    /// A reference is dropped by its name, whatever its case, as the project file writes it (<see cref="ProjectChangeKind.RemoveReference"/>). A name is one
    /// reference of a project, whatever its case: every entry of the name is dropped. A project that does not reference it is not changed, and a reference
    /// the project cannot do without (<see cref="RDCoreReference.IsUnremovable"/>) cannot be dropped. The change cannot be made when the name is blank.
    /// </para>
    /// <para>
    /// A reference is replaced where it is in the list (<see cref="ProjectChangeKind.ReplaceReference"/>), so that the library has the precedence the
    /// reference had (<strong>MS-VBAL §4.1</strong>). The new reference is made as an added one is: to the type library the library's description was made
    /// from, named as the description names it, so that replacing <c>scripting</c> by <c>Scripting</c> rewrites the name in the case of the description. The
    /// entries of the replaced name are one reference, as for a dropped one: the library is referenced once, where the first of the entries was, and the
    /// other entries are dropped. A project that references the library already, in an entry of another name, needs no description of it: every entry of
    /// the replaced name is dropped, and the library keeps its own place. A project that does not reference the replaced name is not changed. The change
    /// cannot be made when the replaced reference cannot be dropped
    /// (<see cref="RDCoreReference.IsUnremovable"/>), when a name is blank, or when the project does not reference the library and no library description
    /// has its name.
    /// </para>
    /// <para>
    /// The module is the one the project lists at the path of the document, relative to the project's folder (<see cref="ProjectFile.Uri"/>), whichever
    /// separators the project file writes it with. A module the project does not list cannot be changed.
    /// </para>
    /// </remarks>
    /// <param name="project">The project.</param>
    /// <param name="module">The URI of the document the finding is in.</param>
    /// <param name="libraries">The descriptions of the libraries a project can reference.</param>
    /// <returns>The changed project, which is the project itself when it says so already; <see langword="null"/> when the change cannot be made.</returns>
    public ProjectFile? ApplyTo(ProjectFile project, Uri module, ILibrarySource libraries)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(libraries);

        switch (Kind)
        {
            case ProjectChangeKind.AddReference:
                if (string.IsNullOrWhiteSpace(Library))
                {
                    return null;
                }

                if (project.ProjectInfo.References.Any(reference => string.Equals(reference.Name, Library, StringComparison.OrdinalIgnoreCase)))
                {
                    return project;
                }

                if (!libraries.TryGet(Library, out var description))
                {
                    return null;
                }

                var identity = LibraryIdentity.Of(description);
                return project.WithReference(new RDCoreReference { Name = identity.Name, Guid = identity.Guid, Major = identity.Major, Minor = identity.Minor });

            case ProjectChangeKind.RemoveModule:
                return ListedModule(project, module) is { } removed ? project.WithoutModule(removed) : null;

            case ProjectChangeKind.RemoveReference:
                if (string.IsNullOrWhiteSpace(Library))
                {
                    return null;
                }

                return ReferenceNamed(project, Library) is not { } dropped ? project : dropped.IsUnremovable ? null : project.WithoutReference(dropped);

            case ProjectChangeKind.ReplaceReference:
                if (string.IsNullOrWhiteSpace(Library) || string.IsNullOrWhiteSpace(Replaces))
                {
                    return null;
                }

                if (ReferenceNamed(project, Replaces) is not { } replaced)
                {
                    return project;
                }

                if (replaced.IsUnremovable)
                {
                    return null;
                }

                if (project.ProjectInfo.References.Any(reference => !reference.Equals(replaced) && string.Equals(reference.Name, Library, StringComparison.OrdinalIgnoreCase)))
                {
                    return project.WithoutReference(replaced);
                }

                if (!libraries.TryGet(Library, out var replacement))
                {
                    return null;
                }

                var replacementIdentity = LibraryIdentity.Of(replacement);
                var taken = new RDCoreReference { Name = replacementIdentity.Name, Guid = replacementIdentity.Guid, Major = replacementIdentity.Major, Minor = replacementIdentity.Minor };
                return project with
                {
                    ProjectInfo = project.ProjectInfo with { References = ReplacedAtFirst(project.ProjectInfo.References, replaced, taken) },
                    IsDirty = true,
                };

            case ProjectChangeKind.SetDocumentClass:
                if (DocumentClass is not { } documentClass || ListedModule(project, module) is not { } listed)
                {
                    return null;
                }

                return listed.Super == documentClass
                    ? project
                    : project with
                    {
                        ProjectInfo = project.ProjectInfo with
                        {
                            Modules = [.. project.ProjectInfo.Modules.Select(entry => ReferenceEquals(entry, listed) ? entry with { Super = documentClass } : entry)],
                        },
                        IsDirty = true,
                    };

            default:
                return null;
        }
    }

    // the first reference of the project of a name, whatever its case.
    private static RDCoreReference? ReferenceNamed(ProjectFile project, string name)
        => project.ProjectInfo.References.FirstOrDefault(reference => string.Equals(reference.Name, name, StringComparison.OrdinalIgnoreCase));

    // a name is one reference of a project (RDCoreReference.Equals): the entries of the replaced name become the one new reference, where the first was.
    private static RDCoreReference[] ReplacedAtFirst(RDCoreReference[] references, RDCoreReference replaced, RDCoreReference taken)
    {
        var first = Array.FindIndex(references, reference => reference.Equals(replaced));
        return [.. references.Where((reference, index) => index == first || !reference.Equals(replaced)).Select(reference => reference.Equals(replaced) ? taken : reference)];
    }

    // the module the project lists at the document's path: a project file written on one platform is read on another, so either separator is a separator.
    private static RDCoreModule? ListedModule(ProjectFile project, Uri module)
    {
        if (!module.IsFile || string.IsNullOrEmpty(project.Uri))
        {
            return null;
        }

        var path = Normalized(Path.GetRelativePath(project.Uri, module.LocalPath));
        return project.ProjectInfo.Modules.FirstOrDefault(entry => string.Equals(Normalized(entry.RelativeUri), path, StringComparison.OrdinalIgnoreCase));
    }

    private static string Normalized(string path)
    {
        var normalized = path.Replace('\\', '/');
        return normalized.StartsWith("./", StringComparison.Ordinal) ? normalized[2..] : normalized;
    }
}

/// <summary>
/// Why a change of the project that fixes a finding (<see cref="ProjectChange"/>) is not made, in the language of the reader, the current UI culture by
/// default: what a language server answers a client whose project changed since the fix was offered.
/// </summary>
public static class ProjectFixText
{
    private static readonly ResourceManager Messages = new("RDCore.SDK.Extensibility.Diagnostics.ProjectFixMessages", typeof(ProjectFixText).Assembly);

    /// <summary>
    /// Why a change cannot be made (<see cref="ProjectChange.ApplyTo"/>).
    /// </summary>
    /// <remarks>
    /// The text names the library of an added, dropped or replacing reference (and the reference a library replaces), or the module for any other change.
    /// </remarks>
    /// <param name="change">The change.</param>
    /// <param name="module">The module the finding is in, as the user knows it: the path of its file. Used for a change of the module only.</param>
    /// <param name="culture">The language of the reader; the current UI culture by default.</param>
    /// <returns>The reason, in the language of the reader, which falls back to the English text when the culture has none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="change"/> is <see langword="null"/>.</exception>
    public static string Refused(ProjectChange change, string module, CultureInfo? culture = null)
    {
        ArgumentNullException.ThrowIfNull(change);
        culture ??= CultureInfo.CurrentUICulture;
        var (key, subject, other) = change.Kind switch
        {
            ProjectChangeKind.AddReference => ("ProjectFix_Refused_AddReference", change.Library, null),
            ProjectChangeKind.RemoveReference => ("ProjectFix_Refused_RemoveReference", change.Library, null),
            ProjectChangeKind.ReplaceReference => ("ProjectFix_Refused_ReplaceReference", change.Library, change.Replaces),
            _ => ("ProjectFix_Refused_Module", module, null),
        };
        return string.Format(culture, Messages.GetString(key, culture) ?? key, subject ?? string.Empty, other ?? string.Empty);
    }
}
