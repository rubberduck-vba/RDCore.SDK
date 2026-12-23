using OmniSharp.Extensions.LanguageServer.Protocol;
using RDCore.SDK.Platform.Components;
using RDCore.SDK.Semantics;
using RDCore.SDK.Workspace;

namespace RDCore.SDK.Model.Symbols;

/// <summary>
/// The addresses of symbols: what a module, and what a member of anything, is identified by (<see cref="Abstract.Symbol.Uri"/>).
/// </summary>
/// <remarks>
/// <para>
/// A module is addressed under the root of the project it is part of, by its name, as the fragment: <c>file:///C:/Work/Battleship#GameBoard</c>. A member of
/// anything is addressed under it, its name appended to the fragment after a dot: <c>file:///C:/Work/Battleship#GameBoard.Reset</c>. The language server and
/// the environment host address the same symbol by the same <see cref="Uri"/>, and a symbol's address is its identity (<see cref="Abstract.Symbol.SemanticId"/>).
/// </para>
/// <para>
/// No two declarations of a module have one address. Where a module may declare a name twice, one of the two has a suffix after its name: a <c>]</c> that closes
/// no <c>[</c>, then the reserved word of what it declares. An identifier is letters, digits and underscores (<strong>MS-VBAL §3.3.5</strong>); a foreign name
/// (<strong>§3.3.5.3</strong>) may have brackets of its own, and each <c>]</c> of it closes a <c>[</c> before it (<c>[a[b]c]</c> is named <c>a[b]c</c>):
/// </para>
/// <list type="bullet">
/// <item>a <c>Property Let</c> and a <c>Property Set</c> are <c>Item]Let</c> and <c>Item]Set</c>, beside their <c>Property Get</c>, <c>Item</c>;</item>
/// <item>an Enum, a Type and an Event are <c>PlayerType]Enum</c>, <c>Point]Type</c> and <c>Changed]Event</c>, beside a variable, a constant or a procedure of
/// the name (<strong>MS-VBAL §5.2.3.1</strong> to <strong>§5.2.3.4</strong>, <strong>§5.2.4.3</strong>).</item>
/// </list>
/// <para>
/// What such a symbol declares is addressed under that: <c>GameBoard.PlayerType]Enum.HumanControlled</c>, <c>GameBoard.Item]Let.value</c>. A name is read off
/// an address with <see cref="NameOf"/>, and a symbol is shown with <see cref="QualifiedNameOf"/>, which leave the suffixes out. A name may be the suffix's word
/// itself (a field of a Type named <c>Type</c>, Excel's <c>Worksheet.Type</c>): only what follows the <c>]</c> that closes no <c>[</c> is a suffix.
/// </para>
/// <para>
/// This is the one place the rule is written: a symbol, the descriptors of symbols on the wire, and every component that names a module address them with it.
/// </para>
/// </remarks>
public static class SymbolUri
{
    /// <summary>
    /// The address of a module: the root of its project, with its name as the fragment.
    /// </summary>
    /// <param name="workspaceRoot">The root of the module's project.</param>
    /// <param name="moduleName">The module's name, as its <c>Attribute VB_Name</c> says.</param>
    public static Uri Module(Uri workspaceRoot, string moduleName)
    {
        ArgumentNullException.ThrowIfNull(workspaceRoot);
        return new UriBuilder(workspaceRoot) { Fragment = moduleName }.Uri;
    }

    /// <summary>
    /// The address of a module, under the root of its project given as a path or a URI (<see cref="Root"/>).
    /// </summary>
    /// <param name="workspaceRoot">The root of the module's project: an absolute path, or an absolute URI.</param>
    /// <param name="moduleName">The module's name, as its <c>Attribute VB_Name</c> says.</param>
    /// <exception cref="ArgumentException">The root is neither an absolute path nor an absolute URI.</exception>
    public static Uri Module(string workspaceRoot, string moduleName) => Module(Root(workspaceRoot), moduleName);

    /// <summary>
    /// The root of a project, given as a path or as a URI of any scheme: what the modules of the project are addressed under.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A path and a <c>file</c> URI of the same folder are the same root, however the URI escapes its path: <c>file:///c%3A/Work</c>, as a client may write
    /// it (<strong>LSP 3.17</strong> §URI), is the root <c>c:\Work</c> is.
    /// </para>
    /// <para>
    /// A URI of another scheme is the root as it is: a client's documents need not be files (<c>untitled:Untitled-1</c>).
    /// </para>
    /// <para>
    /// The root of a path is written as its <c>file</c> URI (<c>file:///tmp/Work</c>), never as the path: a root travels between the platform's components
    /// (<c>DefineSymbolsParams.WorkspaceRoot</c>) as the text it is written with, and the text of a path is read back as a relative URI where a path begins with
    /// <c>/</c>, which addresses nothing.
    /// </para>
    /// </remarks>
    /// <param name="workspaceRoot">An absolute path, or an absolute URI.</param>
    /// <exception cref="ArgumentException">The root is neither: a relative path addresses nothing until it is said what it is relative to.</exception>
    public static Uri Root(string workspaceRoot)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceRoot);
        if (Path.IsPathFullyQualified(workspaceRoot))
        {
            return FileRoot(workspaceRoot);
        }

        if (Uri.TryCreate(workspaceRoot, UriKind.Absolute, out var uri))
        {
            return uri.IsFile ? FileRoot(FileSystemPathOf(uri)) : uri;
        }

        throw new ArgumentException(string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "'{0}' is neither an absolute path nor an absolute URI: the modules of a project are addressed under a root that is.", workspaceRoot), nameof(workspaceRoot));
    }

    /// <summary>
    /// The folder a root names, as a path a file system reads: the path of a <c>file</c> root, however its URI escapes it, with the drive letter as the URI
    /// writes it, and the text of any other root as it was written.
    /// </summary>
    /// <remarks>
    /// The way back from <see cref="Root(string)"/> for the roots a client gives a component that has a file system to read: <c>file:///c%3A/Work</c> is
    /// <c>c:\Work</c> on Windows, however the URI escapes its path. A root that is not a file (<c>untitled:Untitled-1</c>) has no folder, and is given back as it
    /// was written, which a file system finds nothing at. A relative URI is given back as it was written too, never refused.
    /// </remarks>
    /// <param name="root">The root of a project, as a client wrote it.</param>
    /// <returns>The path of the folder, or the text of <paramref name="root"/>.</returns>
    public static string FolderOf(Uri root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return root.IsAbsoluteUri && root.IsFile ? FileSystemPathOf(root) : root.OriginalString;
    }

    // the root of a folder, written as its file URI: a Uri made of a path keeps the path as its text.
    private static Uri FileRoot(string path) => new(new Uri(path).AbsoluteUri);

    // the path a file URI is of, however it escapes it; DocumentUri writes a drive's letter in lowercase, and the root keeps it as the URI writes it.
    private static string FileSystemPathOf(Uri file)
    {
        var path = DocumentUri.From(file).GetFileSystemPath();
        return path is [_, ':', ..] && file.AbsolutePath.TrimStart('/') is [var drive, ..] ? drive + path[1..] : path;
    }

    /// <summary>
    /// The root the module of a document is addressed under: the root of the project it is part of, or the document's own address when it is part of none.
    /// </summary>
    /// <remarks>
    /// A file is part of the project it is given the root of, wherever it is: a file a project lists, and a program a shell loads, are modules of that
    /// project. A file that no project lists is part of none: a client that opens one from outside the workspace's folder passes no root for it, it is
    /// not compiled with the workspace's modules, and they do not bind its names. A document that is not a file (one the client holds and has not saved,
    /// <c>untitled:Untitled-1</c>) is part of no project either, and so is any document of a server that has no workspace: it is a project of its own,
    /// addressed under its own URI, which no module of a workspace is.
    /// </remarks>
    /// <param name="document">The address of the document, as the client gives it.</param>
    /// <param name="workspaceRoot">The root of the project the document is a module of, as a path or a URI; empty when it is a module of none.</param>
    public static Uri RootOf(Uri document, string? workspaceRoot)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.IsFile && !string.IsNullOrEmpty(workspaceRoot)
            ? Root(workspaceRoot)
            : new UriBuilder(document) { Fragment = string.Empty }.Uri;
    }

    /// <summary>
    /// The root a symbol is addressed under: its address without the fragment, which is the root of its project or library (<see cref="Module(Uri, string)"/>).
    /// </summary>
    /// <remarks>
    /// The root of a root is the root itself.
    /// </remarks>
    /// <param name="symbol">The address of a symbol, or the root of a project or a library.</param>
    /// <returns>The root.</returns>
    /// <exception cref="ArgumentException"><paramref name="symbol"/> is a relative URI.</exception>
    public static Uri ProjectRootOf(Uri symbol)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        if (!symbol.IsAbsoluteUri)
        {
            throw new ArgumentException(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "'{0}' is a relative URI: a symbol is addressed under the absolute root of its project or library.", symbol.OriginalString), nameof(symbol));
        }

        return symbol.Fragment.Length == 0 ? symbol : new UriBuilder(symbol) { Fragment = string.Empty }.Uri;
    }

    /// <summary>
    /// Whether two addresses are under the same root (<see cref="ProjectRootOf"/>): whether the symbols are of one project or library.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Two <c>file</c> roots compare as the paths of the platform do (<see cref="WorkspacePaths.Comparison"/>): on Windows, a client may write the drive or a folder of the
    /// same root in another case (<c>file:///c:/Work</c>, <c>file:///C:/Work</c>), and both name one folder. A root of any other scheme compares as it is written.
    /// </para>
    /// <para>
    /// <see cref="Uri.Equals(object?)"/> cannot say so: it ignores the fragment, so the addresses of two modules of a project are equal by it, and it compares the
    /// path as it is written.
    /// </para>
    /// </remarks>
    /// <param name="left">The address of a symbol, or a root.</param>
    /// <param name="right">The address of another symbol, or another root.</param>
    /// <returns>Whether the roots are the same.</returns>
    /// <exception cref="ArgumentException">Either is a relative URI.</exception>
    public static bool SameRoot(Uri left, Uri right)
    {
        var (leftRoot, rightRoot) = (ProjectRootOf(left), ProjectRootOf(right));
        return string.Equals(leftRoot.AbsoluteUri, rightRoot.AbsoluteUri, leftRoot.IsFile && rightRoot.IsFile ? WorkspacePaths.Comparison : StringComparison.Ordinal);
    }

    /// <summary>
    /// Compares addresses by their root, as <see cref="SameRoot"/> does: what keys a project by its root, whichever address of it is given.
    /// </summary>
    public static IEqualityComparer<Uri> RootComparer { get; } = new SameRootComparer();

    private sealed class SameRootComparer : IEqualityComparer<Uri>
    {
        public bool Equals(Uri? x, Uri? y) => x is null || y is null ? ReferenceEquals(x, y) : SameRoot(x, y);

        public int GetHashCode(Uri obj)
        {
            var root = ProjectRootOf(obj);
            return (root.IsFile ? WorkspacePaths.Comparer : StringComparer.Ordinal).GetHashCode(root.AbsoluteUri);
        }
    }

    /// <summary>
    /// Where a symbol is in its project or library, as its address has it: the names of the module and of each member down to the symbol, joined by dots
    /// (<c>GameBoard.Reset.Count</c>), as they were written, and not as an address escapes them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="Uri.Fragment"/> is escaped: the address of <c>Modèle</c> has the fragment <c>#Mod%C3%A8le</c>. A name read from it is unescaped, and a name
    /// compared with one, shown, or looked up is read with this, not from the fragment.
    /// </para>
    /// <para>
    /// A relative URI addresses no symbol: every symbol is addressed under the absolute root of its project or library (<see cref="Root"/>), and a relative
    /// one reaching this is a mistake of whatever made it, which is not covered up as an empty name.
    /// </para>
    /// </remarks>
    /// <param name="symbol">The address of a symbol, or the root of a project or a library.</param>
    /// <returns>The symbol's path, or an empty string for a root.</returns>
    /// <exception cref="ArgumentException"><paramref name="symbol"/> is a relative URI.</exception>
    public static string PathOf(Uri symbol)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        if (!symbol.IsAbsoluteUri)
        {
            throw new ArgumentException(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "'{0}' is a relative URI: a symbol is addressed under the absolute root of its project or library.", symbol.OriginalString), nameof(symbol));
        }

        return Uri.UnescapeDataString(symbol.Fragment.TrimStart('#'));
    }

    /// <summary>
    /// The name of the module a symbol is addressed under (<see cref="Module(Uri, string)"/>): the first name of its path (<see cref="PathOf"/>), as the
    /// module's name was written, and not as an address escapes it.
    /// </summary>
    /// <remarks>
    /// A module's name is an identifier (<strong>MS-VBAL §4.2</strong>), which has no dot (<strong>MS-VBAL §3.3.5</strong>): whatever follows the first one is
    /// the path of a member.
    /// </remarks>
    /// <param name="symbol">The address of a module, or of any symbol declared in one.</param>
    /// <returns>The module's name, or an empty string for the root of a project or a library.</returns>
    /// <exception cref="ArgumentException"><paramref name="symbol"/> is a relative URI.</exception>
    public static string ModuleNameOf(Uri symbol)
    {
        var path = PathOf(symbol);
        var dot = path.IndexOf('.', StringComparison.Ordinal);
        return dot < 0 ? path : path[..dot];
    }

    // what tells a name from the suffix after it: a ']' that closes no '['. An identifier has no bracket (MS-VBAL §3.3.5), and each ']' of a foreign name
    // closes a '[' of it (§3.3.5.3, as the grammar reads one). A field of a Type may be named Let or Type, and a library's member Type: the word alone tells
    // nothing.
    private const char SuffixDelimiter = ']';

    // the reserved words a symbol's address has after its name, when the name alone is a namesake's (Symbol.UriSuffix), and after the name of the default
    // instance of a referenced project's class (DefaultInstance).
    internal const string LetSuffix = "Let";
    internal const string SetSuffix = "Set";
    internal const string EnumSuffix = "Enum";
    internal const string TypeSuffix = "Type";
    internal const string EventSuffix = "Event";
    internal const string InstanceSuffix = "Instance";

    // a name of a path, without the suffix after it.
    private static string WithoutSuffix(string name) => SuffixDelimiterAt(name) is var at and >= 0 ? name[..at] : name;

    // where the suffix of a name of a path begins: the first ']' that closes no '['; -1 when the name has none.
    private static int SuffixDelimiterAt(string name)
    {
        var open = 0;
        for (var at = 0; at < name.Length; at++)
        {
            switch (name[at])
            {
                case '[':
                    open++;
                    break;
                case SuffixDelimiter when open == 0:
                    return at;
                case SuffixDelimiter:
                    open--;
                    break;
            }
        }

        return -1;
    }

    /// <summary>
    /// The name of the symbol an address is of: the last name of its path (<see cref="PathOf"/>), without the suffix that tells the symbol from a namesake of
    /// its module (<c>Item]Let</c> for a <c>Property Let</c>, <c>PlayerType]Enum</c> for an Enum), as the name was written.
    /// </summary>
    /// <remarks>
    /// A name read from an address is read with this, not by splitting the path: <c>GameBoard.PlayerType]Enum</c> is the address of <c>PlayerType</c>, and
    /// <c>GameBoard.PlayerType]Enum.Human</c> of <c>Human</c>.
    /// </remarks>
    /// <param name="symbol">The address of a symbol.</param>
    /// <returns>The symbol's name, or an empty string for the root of a project or a library.</returns>
    /// <exception cref="ArgumentException"><paramref name="symbol"/> is a relative URI.</exception>
    public static string NameOf(Uri symbol)
    {
        return WithoutSuffix(LastNameOf(PathOf(symbol)));
    }

    /// <summary>
    /// Which accessor of a property an address is of, as far as the address tells: <see cref="PropertyAccessors.Let"/> for a <c>Property Let</c>
    /// (<c>Item]Let</c>), <see cref="PropertyAccessors.Set"/> for a <c>Property Set</c> (<c>Item]Set</c>), and <see cref="PropertyAccessors.None"/> for
    /// any other address.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="PropertyAccessors.None"/> does not mean that the symbol is not a property: a <c>Property Get</c> has its bare name, as a method and a
    /// variable do, so its address does not tell it from them.
    /// </para>
    /// <para>
    /// Only the symbol's own name counts: what an accessor declares (<c>Item]Let.value</c>, a parameter) is not the accessor. The suffix is read in the
    /// letter case an address is written with.
    /// </para>
    /// </remarks>
    /// <param name="symbol">The address of a symbol, or the root of a project or a library.</param>
    /// <returns>The accessor, or <see cref="PropertyAccessors.None"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="symbol"/> is a relative URI.</exception>
    public static PropertyAccessors AccessorOf(Uri symbol)
    {
        var name = LastNameOf(PathOf(symbol));
        var at = SuffixDelimiterAt(name);
        return (at < 0 ? null : name[(at + 1)..]) switch
        {
            LetSuffix => PropertyAccessors.Let,
            SetSuffix => PropertyAccessors.Set,
            _ => PropertyAccessors.None,
        };
    }

    /// <summary>
    /// A symbol as code names it, from its module down: the names of its path (<see cref="PathOf"/>), without the suffixes that tell a symbol from a namesake
    /// (<see cref="NameOf"/>). <c>GameBoard.PlayerType]Enum.Human</c> is <c>GameBoard.PlayerType.Human</c>, and <c>Cls.Item]Let.value</c> is
    /// <c>Cls.Item.value</c>.
    /// </summary>
    /// <remarks>
    /// What is shown of a symbol is this; what identifies it is its address. Two namesakes of a module (an Enum and a Property Get of one name) have one
    /// qualified name and two addresses.
    /// </remarks>
    /// <param name="symbol">The address of a symbol.</param>
    /// <returns>The symbol's qualified name, or an empty string for the root of a project or a library.</returns>
    /// <exception cref="ArgumentException"><paramref name="symbol"/> is a relative URI.</exception>
    public static string QualifiedNameOf(Uri symbol) => string.Join('.', NamesOf(PathOf(symbol)).Select(WithoutSuffix));

    // where the name that begins at 'from' ends: the next dot that is not in brackets, or the end of the path. A foreign name may have brackets of its own,
    // and a dot in them is part of the name (MS-VBAL §3.3.5.3). A suffix's ']' closes no '['.
    private static int EndOfName(string path, int from)
    {
        var open = 0;
        for (var at = from; at < path.Length; at++)
        {
            switch (path[at])
            {
                case '[':
                    open++;
                    break;
                case SuffixDelimiter when open > 0:
                    open--;
                    break;
                case '.' when open == 0:
                    return at;
            }
        }

        return path.Length;
    }

    private static IEnumerable<string> NamesOf(string path)
    {
        var start = 0;
        for (var end = EndOfName(path, start); end < path.Length; end = EndOfName(path, start))
        {
            yield return path[start..end];
            start = end + 1;
        }

        yield return path[start..];
    }

    private static string LastNameOf(string path)
    {
        var start = 0;
        for (var end = EndOfName(path, start); end < path.Length; end = EndOfName(path, start))
        {
            start = end + 1;
        }

        return path[start..];
    }

    /// <summary>
    /// The address of a symbol that is a member of another - a procedure of a module, a variable of a procedure, a field of a type - or of a module, when the
    /// parent is the root of a project or a library.
    /// </summary>
    /// <param name="parent">The address of the symbol it is a member of, or the root of its project or library.</param>
    /// <param name="name">Its name.</param>
    public static Uri Member(Uri parent, string name) => Member(parent, name, suffix: null);

    /// <summary>
    /// The address of the default instance of a class of a project that another project of the workspace references (<strong>MS-VBAL §5.2.4.1.2</strong>):
    /// a member of the class module, after a suffix no name has (<c>Board.Board]Instance</c>).
    /// </summary>
    /// <remarks>
    /// The default instance of a class of the project itself is a name of the global scope, at an address that holds the class name only. A
    /// referenced project's class may share that name, and its instance is addressed under its own module instead, so the two never collide.
    /// </remarks>
    /// <param name="classModule">The address of the class module.</param>
    /// <returns>The address of the class's default instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="classModule"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="classModule"/> is a relative URI.</exception>
    public static Uri DefaultInstance(Uri classModule)
    {
        ArgumentNullException.ThrowIfNull(classModule);
        return Member(classModule, NameOf(classModule), InstanceSuffix);
    }

    // the address of a member whose name alone is a namesake's (Symbol.UriSuffix): its name, then the suffix after a delimiter no name has.
    internal static Uri Member(Uri parent, string name, string? suffix)
    {
        ArgumentNullException.ThrowIfNull(parent);
        var last = suffix is null ? name : $"{name}{SuffixDelimiter}{suffix}";
        return new UriBuilder(parent)
        {
            Fragment = PathOf(parent) is { Length: > 0 } path ? $"{path}.{last}" : last,
        }.Uri;
    }
}
