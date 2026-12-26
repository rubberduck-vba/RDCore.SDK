using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;
using LspRange = OmniSharp.Extensions.LanguageServer.Protocol.Models.Range;
using WorkspaceSymbol = RDCore.SDK.Model.Symbols.Abstract.WorkspaceSymbol;

namespace RDCore.SDK.Model.Symbols.Completion;

/// <summary>
/// One item of a completion list: a name that can be written where the list was asked for, and what it names.
/// </summary>
/// <param name="Label">The name, as it is written.</param>
/// <param name="Kind">What kind of thing it names, as a client shows it.</param>
/// <param name="Detail">What a client shows next to the name: the type of a variable, the signature of a procedure; <see langword="null"/> when there is nothing to say.</param>
/// <param name="Documentation">What the name is, in a sentence or two: the doc string of a library member, chiefly.</param>
/// <param name="Symbol">The symbol the name binds to; <see langword="null"/> for a keyword or an intrinsic type name.</param>
/// <param name="Rank">
/// Where the candidate ranks among the others, ahead of the alphabetical order of their names: what is declared nearer to where the list was asked for comes first,
/// and the keywords last.
/// </param>
public sealed record class CompletionCandidate(string Label, CompletionItemKind Kind, string? Detail = null, string? Documentation = null, Symbol? Symbol = null, int Rank = 0)
{
    /// <summary>
    /// What is inserted in place of the word when it is not the label: the name alone of a named argument whose <c>:=</c> is written already
    /// (<c>Send "a", Cop|:=2</c>), or the snippet of the block a keyword starts (<see cref="IsSnippet"/>); <see langword="null"/> for the label.
    /// </summary>
    public string? InsertText { get; init; }

    /// <summary>
    /// How many characters after the cursor the candidate replaces, with the word typed before it: the rest of the name the cursor is in the middle of, for a
    /// named argument (<c>Send "a", Co|pies:=2</c>), so that no part of the name is written twice; 0 for a candidate written at the cursor.
    /// </summary>
    public int ReplacedAfter { get; init; }

    /// <summary>
    /// Whether <see cref="InsertText"/> is a snippet (<strong>LSP 3.17</strong> §Snippet Syntax), with tab stops and placeholders, rather than plain text
    /// (<see cref="CompletionSnippets"/>).
    /// </summary>
    public bool IsSnippet { get; init; }

    /// <summary>
    /// How the client treats the whitespace of what the candidate inserts (<strong>LSP 3.17</strong> <c>InsertTextMode</c>):
    /// <see cref="InsertTextMode.AdjustIndentation"/> for a snippet whose lines are indented relative to its first; <see langword="null"/> for the client's
    /// default.
    /// </summary>
    public InsertTextMode? InsertTextMode { get; init; }

    /// <summary>
    /// Whether the candidate is offered because of what the name before the dot is inferred to be, from how the code uses it: a member of a class the code
    /// <c>Set</c>s an object declared <c>Object</c> or <c>Variant</c> to, which its declaration does not say.
    /// </summary>
    public bool IsInferred { get; init; }

    /// <summary>
    /// The candidate as an item of an LSP completion list (<strong>LSP 3.17</strong> §Completion Request).
    /// </summary>
    /// <remarks>
    /// <para>
    /// What is filtered by is the label, which is what a client takes when an item has no <c>filterText</c>, and so is what is inserted unless
    /// <see cref="InsertText"/> says otherwise: neither is written for an item that does not need it, since a list can have a thousand items, and each travels.
    /// </para>
    /// <para>
    /// The <c>sortText</c> orders a label the word starts before one whose humps it matches, and both before one it does not match; then by
    /// <see cref="Rank"/>, then by the label in any case: by the name it writes, so a name in brackets (<c>[My Field]</c>) sorts among the others by
    /// <c>My Field</c>.
    /// </para>
    /// <para>
    /// A snippet's item says <c>insertTextFormat</c> <c>Snippet</c>, and its <see cref="InsertTextMode"/> when it has one; a plain item says neither, as plain
    /// text is what a client inserts when nothing says otherwise.
    /// </para>
    /// <para>
    /// An item <see cref="IsInferred"/> says so in its <c>labelDetails.description</c> (<see cref="SymbolTexts.Inferred"/>), in the current UI culture: the
    /// slot a client shows after the label, apart from the <c>detail</c> that holds the type or the signature. Any other item has no <c>labelDetails</c>.
    /// </para>
    /// </remarks>
    /// <param name="match">How the label matches the word typed (<see cref="CompletionCandidates.MatchOf(string, string)"/>).</param>
    public CompletionItem ToCompletionItem(CompletionMatch match = CompletionMatch.Prefix)
    {
        var item = new CompletionItem
        {
            Label = Label,
            Kind = Kind,
            InsertText = InsertText,
            Detail = Detail,
            Documentation = Documentation is { Length: > 0 } documentation ? new StringOrMarkupContent(documentation) : null,
            SortText = $"{TierOf(match)}{Rank:D2}{CompletionCandidates.NameOf(Label).ToString().ToLowerInvariant()}",
        };

        if (IsSnippet)
        {
            item = item with { InsertTextFormat = InsertTextFormat.Snippet };
        }

        if (IsInferred)
        {
            item = item with { LabelDetails = new CompletionItemLabelDetails { Description = SymbolTexts.Inferred() } };
        }

        return InsertTextMode is { } mode ? item with { InsertTextMode = mode } : item;
    }

    internal static char TierOf(CompletionMatch match) => match switch
    {
        CompletionMatch.Prefix => '0',
        CompletionMatch.Humps => '1',
        _ => '2',
    };
}

/// <summary>
/// Candidates a completion list ranks as a tier of their own, before the others or after them (<see cref="CompletionCandidates.ListOf"/>).
/// </summary>
/// <param name="Candidates">The candidates, in the order they rank where the word matches them alike.</param>
/// <param name="IsSelectedWhenNothingIsTyped">
/// Whether the best of them is preselected where no part of the word is typed yet. The constants of the <c>Enum</c> an argument's parameter is declared as
/// are: one of them is what is most likely written there. The named arguments are not: a value is as likely as a name, and a name is selected once the
/// word typed matches it.
/// </param>
/// <param name="RanksAfterTheOthers">
/// Whether the group ranks after every candidate that is in no group, rather than before them. The named arguments do where the argument at the cursor would
/// be given to a parameter that is not <c>Optional</c>: a value is what is most likely written there (<see cref="CompletionCandidates.NamedArgumentGroup"/>).
/// </param>
public sealed record class CompletionGroup(IReadOnlyList<CompletionCandidate> Candidates, bool IsSelectedWhenNothingIsTyped = true, bool RanksAfterTheOthers = false);

/// <summary>
/// How a label matches the word being typed, which decides whether it is offered and where it ranks
/// (<see cref="CompletionCandidates.MatchOf(string, string)"/>).
/// </summary>
public enum CompletionMatch
{
    /// <summary>
    /// The label does not match: it is not offered.
    /// </summary>
    None,

    /// <summary>
    /// The word is the start of the label, in any case; an empty word is the start of every label.
    /// </summary>
    Prefix,

    /// <summary>
    /// The word is not the start of the label, and matches its humps: <c>MP</c> for <c>MultiPlayer</c>. It ranks after every <see cref="Prefix"/> match.
    /// </summary>
    Humps,
}

/// <summary>
/// The names a completion list offers, as the scope tree of a composed workspace has them: the names visible from where the list is asked for, the members of a
/// module, a project or a type, and the keywords of the language.
/// </summary>
/// <remarks>
/// <para>
/// The names are the ones the resolver would bind (<c>ScopeTreeSymbolResolver</c>): a name declared nearer shadows one of the same name declared farther, and
/// is the only one offered. A member RD-VBA adds to the library's class a form, a UserControl or a PropertyPage is built on
/// (<see cref="SymbolProperties.LibraryAddition"/>) is the exception: any other name in scope shadows it.
/// What a scope declares that is not a name in the binding context the list is for is not offered: a user-defined type is not a value, a local is not a type
/// (<strong>MS-VBAL §5.6.4</strong>). A member declared <c>Private</c> is offered only where it is accessible, which is in its own module
/// (<strong>MS-VBAL §5.2.3</strong>), and a member a library hides (<c>VB_MemberFlags</c>, <see cref="SymbolProperties.HiddenMemberFlag"/>) is not offered at all,
/// as the VBE's own lists leave it out.
/// </para>
/// <para>
/// A name is offered once whatever the number of its declarations: the <c>Get</c>, the <c>Let</c> and the <c>Set</c> of a property are one property.
/// </para>
/// </remarks>
public static class CompletionCandidates
{
    // the intrinsic types a declared type can name (MS-VBAL §5.6.13.3 <type-expression>); Decimal is a subtype of Variant, which nothing is declared as.
    private static readonly string[] IntrinsicTypeNames =
    [
        VBTypeNames.VBBoolean, VBTypeNames.VBByte, VBTypeNames.VBCurrency, VBTypeNames.VBDate, VBTypeNames.VBDouble, VBTypeNames.VBInteger, VBTypeNames.VBLong,
        VBTypeNames.VBLongLong, VBTypeNames.VBLongPtr, VBTypeNames.VBObject, VBTypeNames.VBSingle, VBTypeNames.VBString, VBTypeNames.VBVariant,
    ];

    // ranks: what the procedure declares before what its module does, before what the project does, before what the libraries and the language have.
    internal const int ProcedureRank = 0;
    private const int ModuleRank = 1;
    private const int ProjectRank = 2;
    private const int GlobalRank = 3;
    private const int KeywordRank = 4;

    /// <summary>
    /// How <paramref name="word"/> matches <paramref name="label"/>: as its start, as its humps (the way Visual Studio matches PascalCase names), or not at all.
    /// Case does not tell one name from another in VBA (<strong>MS-VBAL §3.3.5</strong>), and every comparison here ignores it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A label is cut into humps, and the underscores between them belong to none:
    /// </para>
    /// <list type="bullet">
    /// <item><description>the first letter starts a hump, and so does the first character after an underscore;</description></item>
    /// <item><description>a capital after a lowercase letter or a digit starts one: <c>vbKeyEscape</c> is <c>vb</c>, <c>Key</c>, <c>Escape</c>, so a lowercase
    /// prefix is a hump of its own;</description></item>
    /// <item><description>a run of capitals is one hump, and its last capital starts the next when a lowercase letter follows it: <c>CLngPtr</c> is <c>C</c>,
    /// <c>Lng</c>, <c>Ptr</c>, <c>IOError</c> is <c>IO</c>, <c>Error</c>, and <c>VBA</c> is one hump;</description></item>
    /// <item><description>a run of digits is one hump, and a letter after it starts the next: <c>Win32Api</c> is <c>Win</c>, <c>32</c>, <c>Api</c>;</description></item>
    /// <item><description><c>Class_Initialize</c> is <c>Class</c>, <c>Initialize</c>, and <c>_NewEnum</c> is <c>New</c>, <c>Enum</c>.</description></item>
    /// <item><description>a letter after a character that is neither a letter nor a digit starts one: <c>[My Field]</c> is <c>My</c>, <c>Field</c>, so
    /// <c>MF</c> matches it.</description></item>
    /// </list>
    /// <para>
    /// A name written in brackets (<strong>MS-VBAL §3.3.5.3</strong> <c>foreign-name</c>) is matched by the name between them, and a word that starts with
    /// an opening bracket matches as the rest of it does: <c>My</c> and <c>[My</c> both match <c>[My Field]</c>, and <c>[To</c> matches <c>Total</c>.
    /// </para>
    /// <para>
    /// The word matches the humps when it can be cut into as many parts as there are humps from the first, each part the start of its hump, in order: no hump
    /// is skipped, and the humps after the last part are not needed. <c>MP</c> and <c>MuPl</c> match <c>MultiPlayer</c>, <c>LoPi</c> matches
    /// <c>LoadPicture</c>, <c>vbKEs</c> matches <c>vbKeyEscape</c>, <c>CLP</c> matches <c>CLngPtr</c>. <c>Pr</c> does not match <c>CLngPtr</c>,
    /// <c>Player</c> does not match <c>MultiPlayer</c>, and <c>WA</c> does not match <c>Win32Api</c>.
    /// </para>
    /// <para>
    /// An underscore typed ends a part and matches nothing itself: what follows it is the start of the next hump, as after an underscore in a label, and
    /// underscores typed in a row are one. <c>C_I</c> and <c>C_</c> match <c>Class_Initialize</c>; <c>Cl_ass</c> does not. A word that starts with an
    /// underscore matches the humps of a label that starts with one: <c>_NEn</c> matches <c>_NewEnum</c>, <c>__</c> matches <c>_private</c>, and <c>_x</c>
    /// does not match <c>xyz</c>.
    /// </para>
    /// <para>
    /// A label that a word matches is matched by the word without its last character as well, so a client narrows the list of a word by this rule as the
    /// word grows. The match allocates nothing for a word of up to 128 characters.
    /// </para>
    /// </remarks>
    /// <param name="label">The label of a candidate: a name, as it is written.</param>
    /// <param name="word">What is typed of the name.</param>
    /// <returns><see cref="CompletionMatch.Prefix"/> when the word is the start of the label, else <see cref="CompletionMatch.Humps"/> when it matches its
    /// humps, else <see cref="CompletionMatch.None"/>.</returns>
    public static CompletionMatch MatchOf(string label, string word)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(word);
        return MatchOf(NameOf(label), NameOf(word));
    }

    // the name a label writes, or a word starts: what is between the brackets of a name written in them (MS-VBAL §3.3.5.3 <foreign-name>), and what follows
    // the opening bracket of one that is still being typed.
    internal static ReadOnlySpan<char> NameOf(string text) => text switch
    {
        ['[', .., ']'] => text.AsSpan(1, text.Length - 2),
        ['[', ..] => text.AsSpan(1),
        _ => text,
    };

    private static CompletionMatch MatchOf(ReadOnlySpan<char> label, ReadOnlySpan<char> word)
    {
        if (label.StartsWith(word, StringComparison.OrdinalIgnoreCase))
        {
            return CompletionMatch.Prefix;
        }

        // the underscores a word starts with are of a label that starts with one, and start no part: a word of underscores alone matches every such label.
        var first = PastUnderscores(word, 0);
        if (first > 0 && label is not ['_', ..])
        {
            return CompletionMatch.None;
        }

        if (first == word.Length)
        {
            return CompletionMatch.Humps;
        }

        // where a part of the word that is still to match a hump can start, after the humps walked so far; a part ends at the end of the word, or at an
        // underscore. Walked from the end, a start is taken before the starts it leads to are marked, which the next hump takes.
        Span<bool> starts = word.Length <= 128 ? stackalloc bool[word.Length] : new bool[word.Length];
        starts[first] = true;
        var position = 0;
        while (NextHump(label, ref position) is var (hump, length) && length > 0)
        {
            var live = false;
            for (var start = word.Length - 1; start >= 0; start--)
            {
                if (!starts[start])
                {
                    continue;
                }

                starts[start] = false;
                for (var taken = 1; taken <= length && start + taken <= word.Length; taken++)
                {
                    var character = word[start + taken - 1];
                    if (character == '_' || char.ToUpperInvariant(character) != char.ToUpperInvariant(label[hump + taken - 1]))
                    {
                        break;
                    }

                    var next = PastUnderscores(word, start + taken);
                    if (next == word.Length)
                    {
                        return CompletionMatch.Humps;
                    }

                    starts[next] = true;
                    live = true;
                }
            }

            if (!live)
            {
                return CompletionMatch.None;
            }
        }

        return CompletionMatch.None;
    }

    // the index of the first character at or after `index` that is no underscore.
    private static int PastUnderscores(ReadOnlySpan<char> text, int index)
    {
        while (index < text.Length && text[index] == '_')
        {
            index++;
        }

        return index;
    }

    // the next hump of a label from `position`, as (start, length), `position` moved past it; a length of 0 when there is none.
    private static (int Start, int Length) NextHump(ReadOnlySpan<char> label, ref int position)
    {
        position = PastUnderscores(label, position);
        var start = position;
        if (start == label.Length)
        {
            return (start, 0);
        }

        position++;
        while (position < label.Length && label[position] != '_' && !StartsHump(label, position))
        {
            position++;
        }

        return (start, position - start);
    }

    // whether the character at index starts a hump, the one before it being of the same hump or of the one before.
    private static bool StartsHump(ReadOnlySpan<char> label, int index)
    {
        var character = label[index];
        var before = label[index - 1];
        if (char.IsDigit(character))
        {
            return !char.IsDigit(before);
        }

        // a name in brackets can hold a space, or any other character but a letter or a digit: what follows one starts a hump.
        if (char.IsDigit(before) || !char.IsLetter(before) && char.IsLetter(character))
        {
            return true;
        }

        return char.IsUpper(character)
            && (char.IsLower(before) || char.IsUpper(before) && index + 1 < label.Length && char.IsLower(label[index + 1]));
    }

    /// <summary>
    /// The parameters of the call being written that can be named where the cursor is, each as the named argument that starts with it (<c>Title:=</c>): what
    /// a client inserts is the label, or the name alone where the <c>:=</c> after it is written already (<c>Send "a", Cop|:=2</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A name is offered wherever an argument starts (<see cref="SignatureSite.IsWhereAnArgumentStarts"/>), the first one included, whether or not the parameter
    /// that argument would be given to by position is <c>Optional</c>: any argument can be named (<strong>MS-VBAL §5.6.13.1</strong>
    /// <c>positional-or-named-argument-list</c>), and after a named one, every argument is. <see cref="NamedArgumentGroup"/> says where the
    /// names rank. No name is offered where a positional argument is written after the cursor, an omitted one included
    /// (<see cref="SignatureSite.IsFollowedByAPositionalArgument"/>): it would follow a named one.
    /// </para>
    /// <para>
    /// A parameter that has an argument already is not offered (<strong>MS-VBAL §5.3.1.11</strong>: two arguments mapped to one parameter make the argument
    /// list incompatible): one given by position, an omitted one counted, and one named before or after the cursor, its name in any case. A <c>ParamArray</c>
    /// is not offered either: it takes the positional arguments left over, and there is no one argument to name.
    /// </para>
    /// <para>
    /// An external procedure (<c>Declare</c>) takes named arguments as a procedure of the language does (<strong>MS-VBAL §5.2.3.5</strong>). A procedure whose
    /// parameter names are placeholders (<see cref="SignatureDescription.NamesArePlaceholders"/>) is offered no names.
    /// </para>
    /// </remarks>
    /// <param name="signature">The signature of what is called.</param>
    /// <param name="site">The call being written.</param>
    /// <param name="word">What is typed of the name at the cursor.</param>
    /// <param name="after">The text of the logical line from the cursor on, where named arguments can be written already.</param>
    /// <returns>The named arguments, in the order the parameters are declared; none where a name cannot be written.</returns>
    public static IReadOnlyList<CompletionCandidate> NamedArguments(SignatureDescription signature, SignatureSite site, string word, string after)
    {
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(site);
        ArgumentNullException.ThrowIfNull(after);
        if (signature.NamesArePlaceholders || site.ArgumentName is not null || !site.IsWhereAnArgumentStarts(word) || site.IsFollowedByAPositionalArgument(after))
        {
            return [];
        }

        var namedBefore = site.NamesBefore;

        // the rest of the word, then the `:=` that makes it a name.
        var restOfWord = RestOfWordIn(after);
        var isNamed = after.AsSpan(restOfWord).TrimStart(" \t").StartsWith(":=", StringComparison.Ordinal);
        var given = namedBefore.Concat(site.NamesAfter(after)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. signature.Parameters
            .Where((parameter, index) => index >= site.PositionalBefore && !parameter.IsParamArray && !given.Contains(parameter.Name))
            .Select(parameter => new CompletionCandidate($"{parameter.Name}:=", CompletionItemKind.Variable,
                parameter.TextIn(signature), parameter.Documentation) { InsertText = isNamed ? parameter.Name : null, ReplacedAfter = restOfWord })];
    }

    /// <summary>
    /// The named arguments of the call being written (<see cref="NamedArguments"/>), as the group of a completion list (<see cref="ListOf"/>), ranked where
    /// they are most likely to be written.
    /// </summary>
    /// <remarks>
    /// The names rank before the other candidates where the argument at the cursor would be given to an <c>Optional</c> parameter by position, which is often
    /// skipped by naming the one after it, and where a named argument is written before the cursor: after one, nothing but a name can be written. Elsewhere a
    /// value is what is most likely written, and the names rank after every other candidate (<see cref="CompletionGroup.RanksAfterTheOthers"/>). None of them
    /// is preselected before a word is typed (<see cref="CompletionGroup.IsSelectedWhenNothingIsTyped"/>).
    /// </remarks>
    /// <param name="signature">The signature of what is called.</param>
    /// <param name="site">The call being written.</param>
    /// <param name="word">What is typed of the name at the cursor.</param>
    /// <param name="after">The text of the logical line from the cursor on, where named arguments can be written already.</param>
    /// <returns>The group of the named arguments; it has no candidates where a name cannot be written.</returns>
    public static CompletionGroup NamedArgumentGroup(SignatureDescription signature, SignatureSite site, string word, string after)
    {
        var names = NamedArguments(signature, site, word, after);
        var isLikely = site.NamesBefore.Count > 0
            || signature.ActiveParameterOf(site.ArgumentIndex) is { } active && signature.Parameters[active].IsOptional;
        return new CompletionGroup(names, IsSelectedWhenNothingIsTyped: false, RanksAfterTheOthers: !isLikely);
    }

    /// <summary>
    /// The completion list for the word being typed (<strong>LSP 3.17</strong> §Completion Request): the candidates <paramref name="word"/> matches
    /// (<see cref="MatchOf(string, string)"/>), each label once, the best of them preselected.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The groups of <paramref name="first"/> are tiers of their own, in their order, before every other candidate: <c>Paint DR</c> ranks and preselects the
    /// constant <c>DeepRed</c>, whose humps the word matches, before a function <c>Drum</c> the word starts. A group that ranks after the others
    /// (<see cref="CompletionGroup.RanksAfterTheOthers"/>) is a tier after every other candidate instead, in the same order. In each tier the labels the word starts rank
    /// before the ones whose humps it matches; then the candidates of a group keep their order, and the others rank by
    /// <see cref="CompletionCandidate.Rank"/>, then by label in any case. The item that ranks first is the one <c>preselect</c> marks, unless nothing is typed
    /// and its group is not selected then (<see cref="CompletionGroup.IsSelectedWhenNothingIsTyped"/>): the first item that can be is marked instead.
    /// </para>
    /// <para>
    /// A label that is the word typed, in any case, is what the word is meant to be, and its item is the one marked, wherever it ranks: <c>Send "a", heading</c>
    /// selects a variable <c>heading</c>, and the named argument <c>Heading:=</c> still ranks first.
    /// </para>
    /// <para>
    /// The list is incomplete (<c>isIncomplete</c>): it is the list of this word, and a client asks again as the word grows. Every label a longer word
    /// matches is in it, so a client that narrows it by <see cref="MatchOf(string, string)"/> itself narrows it to the same list.
    /// </para>
    /// </remarks>
    /// <param name="word">What is typed of the name; an empty word matches every candidate.</param>
    /// <param name="first">
    /// The groups of candidates ranked apart from the others, in the order they rank: the constants of the <c>Enum</c> an argument's parameter is declared as,
    /// then the named arguments (<see cref="NamedArgumentGroup"/>).
    /// </param>
    /// <param name="candidates">The other candidates; a label of <paramref name="first"/> is not offered again.</param>
    /// <param name="cursor">
    /// Where the cursor is in the client's document, as the completion request gives it. For a document that is part of a module, such as a program that is
    /// the body of one, this is the position in the document and not in the module. The item of a candidate that also replaces text after the cursor
    /// (<see cref="CompletionCandidate.ReplacedAfter"/>) carries a <c>textEdit</c> over the word typed and that text, in the client's document; so does every
    /// item of a word typed from the opening bracket of a name in brackets, which a client does not take as part of the word. <see langword="null"/> when no position is known; every item
    /// then replaces the word typed only.
    /// </param>
    /// <param name="after">
    /// What follows the cursor on its line, for a client that takes an item's edit as two ranges (<strong>LSP 3.17</strong> <c>InsertReplaceEdit</c>, which a
    /// client says it does with <c>insertReplaceSupport</c>); <see langword="null"/> for one that does not. Every item of such a client, with
    /// <paramref name="cursor"/> known, carries both: the one that inserts, over the word typed and what the candidate replaces after the cursor, and the one that
    /// replaces, which also takes in the rest of the word the cursor is in (<see cref="RestOfWordIn"/>). The client chooses between them, as its user asks.
    /// </param>
    public static CompletionList ListOf(string word, IReadOnlyList<CompletionGroup> first, IReadOnlyList<CompletionCandidate> candidates, Position? cursor = null,
        string? after = null)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(candidates);
        var offered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new List<(CompletionItem Item, bool IsSelectable)>();
        foreach (var (group, rank) in first.Select((group, rank) => (group, rank)))
        {
            var isSelectable = word.Length > 0 || group.IsSelectedWhenNothingIsTyped;
            foreach (var (candidate, index) in group.Candidates.Select((candidate, index) => (candidate, index)))
            {
                if (MatchOf(candidate.Label, word) is var match and not CompletionMatch.None && offered.Add(candidate.Label))
                {
                    // a `!` sorts before the digit every other item's sort text starts with, and a `~` after it; the index is as wide as a group of every name
                    // in scope.
                    var tier = group.RanksAfterTheOthers ? '~' : '!';
                    items.Add((Placed(candidate.ToCompletionItem(match), candidate, word, cursor, after) with { SortText = $"{tier}{rank}{CompletionCandidate.TierOf(match)}{index:D6}" },
                        isSelectable));
                }
            }
        }

        foreach (var candidate in candidates)
        {
            if (MatchOf(candidate.Label, word) is var match and not CompletionMatch.None && offered.Add(candidate.Label))
            {
                items.Add((Placed(candidate.ToCompletionItem(match), candidate, word, cursor, after), true));
            }
        }

        items.Sort((left, right) => string.CompareOrdinal(left.Item.SortText, right.Item.SortText));
        var selected = word.Length > 0 ? items.FindIndex(item => NameOf(item.Item.Label).Equals(NameOf(word), StringComparison.OrdinalIgnoreCase)) : -1;
        if (selected < 0)
        {
            selected = items.FindIndex(item => item.IsSelectable);
        }

        if (selected >= 0)
        {
            items[selected] = (items[selected].Item with { Preselect = true }, true);
        }

        return new CompletionList(items.Select(item => item.Item), isIncomplete: true);
    }

    // an item that replaces more than the word typed says what it replaces, from the start of the word to the end of what it replaces after the cursor: a
    // client replaces the word typed otherwise, and keeps the rest. A client's word has no `[`, so the item of a word typed from one replaces it too, and the
    // client narrows the list by the text it replaces: an item whose label has no bracket is narrowed by the label after one. A client that takes two ranges is
    // given both for every item: what it inserts over, and what it replaces, the rest of the word after the cursor with it.
    private static CompletionItem Placed(CompletionItem item, CompletionCandidate candidate, string word, Position? cursor, string? after)
    {
        if (cursor is not { } at || at.Character < word.Length || (after is null && candidate.ReplacedAfter == 0 && word is not ['[', ..]))
        {
            return item;
        }

        var start = at.Character - word.Length;
        var newText = candidate.InsertText ?? candidate.Label;
        var inserted = new LspRange(at.Line, start, at.Line, at.Character + candidate.ReplacedAfter);
        return item with
        {
            TextEdit = after is null
                ? new TextEdit { Range = inserted, NewText = newText }
                : new InsertReplaceEdit
                {
                    Insert = inserted,
                    Replace = new LspRange(at.Line, start, at.Line, at.Character + Math.Max(candidate.ReplacedAfter, RestOfWordIn(after))),
                    NewText = newText,
                },
            FilterText = word is ['[', ..] && candidate.Label is not ['[', ..] ? $"[{candidate.Label}" : item.FilterText,
        };
    }

    /// <summary>
    /// The length of the rest of the word the cursor is in: the letters, digits and underscores right after it, as a name has them.
    /// </summary>
    /// <param name="after">What follows the cursor on its line.</param>
    /// <returns>The number of characters of <paramref name="after"/> the word goes on for; 0 when the cursor is at its end.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="after"/> is <see langword="null"/>.</exception>
    public static int RestOfWordIn(string after)
    {
        ArgumentNullException.ThrowIfNull(after);
        var length = 0;
        while (length < after.Length && (char.IsLetterOrDigit(after[length]) || after[length] == '_'))
        {
            length++;
        }

        return length;
    }

    /// <summary>
    /// Where a name written at <paramref name="position"/> of a module is looked up from: the procedure the position is in, or the module itself when it is in
    /// none - in the declarations section, say.
    /// </summary>
    /// <param name="tree">The scope tree of the composed workspace.</param>
    /// <param name="moduleUri">The module's own URI.</param>
    /// <param name="position">The position, in the module's source.</param>
    /// <returns>The URI of the symbol the lookup originates from.</returns>
    /// <remarks>
    /// Every procedure of the module is looked at, whatever document it is written in. For a module written in several documents, whose procedures can be on
    /// the same lines of different documents, use <see cref="OriginAt(ScopeTree, Uri, SourcePosition, Uri)"/>, with the document the position is in.
    /// </remarks>
    public static Uri OriginAt(ScopeTree tree, Uri moduleUri, SourcePosition position) => OriginAt(tree, moduleUri, position, document: null);

    /// <summary>
    /// Where a name written at <paramref name="position"/> of <paramref name="document"/> is looked up from, in a module that may be written in several
    /// documents (<strong>RD-VBAL §5.1</strong>): the procedure of that document the position is in, or the module itself when it is in none.
    /// </summary>
    /// <param name="tree">The scope tree of the composed workspace.</param>
    /// <param name="moduleUri">The module's own URI.</param>
    /// <param name="position">The position, in the source of <paramref name="document"/>.</param>
    /// <param name="document">
    /// The document the position is in, as the <see cref="SourceLocation.Uri"/> of its nodes names it: only the procedures written there
    /// (<see cref="WorkspaceSymbol.DocumentUri"/>) and those read from no document are looked at. <see langword="null"/> looks at every procedure of the
    /// module.
    /// </param>
    /// <returns>The URI of the symbol the lookup originates from.</returns>
    public static Uri OriginAt(ScopeTree tree, Uri moduleUri, SourcePosition position, Uri? document)
    {
        if (!tree.TryGetScope(moduleUri, out var module) || module.Kind != LexicalScopeKind.Module)
        {
            return moduleUri;
        }

        // the innermost procedure that contains the position, the one whose definition there starts last: a procedure a branch of a #If block writes whole is
        // within the lines of the procedure whose header that block splits (MemberDeclarationNode.HeaderAlternatives), and is the one the position is in.
        Uri? origin = null;
        SourcePosition latest = default;
        foreach (var declaration in module.Declarations.OfType<WorkspaceSymbol>())
        {
            if (!tree.TryGetScope(declaration.Uri, out var scope) || scope.Kind != LexicalScopeKind.Procedure || scope.Uri.AbsoluteUri != declaration.Uri.AbsoluteUri)
            {
                continue;
            }

            // a procedure of another document of the module: its lines are that document's, not the position's.
            if (document is not null && declaration.DocumentUri is { } written && written.AbsoluteUri != document.AbsoluteUri)
            {
                continue;
            }

            foreach (var definition in declaration.AllDefinitions.Where(definition => Contains(definition.Range, position)))
            {
                if (origin is null || definition.Range.Start.CompareTo(latest) > 0)
                {
                    (origin, latest) = (declaration.Uri, definition.Range.Start);
                }
            }
        }

        return origin ?? moduleUri;
    }

    private static bool Contains(SourceRange range, SourcePosition position)
        => range.Start.CompareTo(position) <= 0 && position.CompareTo(range.End) <= 0;

    /// <summary>
    /// The names that can be written as a simple name expression where <paramref name="origin"/> is: what the procedure, the module, the project, the projects
    /// it references, the libraries and the language declare, nearest first. A class module's names are followed by the members of the library's class it
    /// names as its own: a document module's host class (<see cref="VBClassModuleSymbol.HostClass"/>), and the base class a designed root's class is built on
    /// (<see cref="VBClassModuleSymbol.BaseClass"/>). The name of the base class is one too, a qualifier of its members (<c>UserControl.BackColor</c>, RD-VBA's
    /// addition to <strong>MS-VBAL §5.6.12</strong>), when <paramref name="resolver"/> binds it to a class. The keywords are not names; which of them can be
    /// written where is <see cref="CompletionRules"/>' to say.
    /// </summary>
    /// <param name="tree">The scope tree of the composed workspace.</param>
    /// <param name="resolver">
    /// What a name binds to from <paramref name="origin"/>: which names of the projects it references it sees, and whether it sees its base class's.
    /// </param>
    /// <param name="origin">Where the lookup originates (<see cref="OriginAt(ScopeTree, Uri, SourcePosition, Uri)"/>).</param>
    public static IReadOnlyList<CompletionCandidate> Names(ScopeTree tree, ISymbolResolver resolver, Uri origin)
    {
        var candidates = new Candidates();
        var scopes = tree.ScopeFor(origin).SelfAndAncestors().ToList();
        var additions = new List<Symbol>();
        foreach (var scope in scopes)
        {
            var rank = RankOf(scope.Kind);
            var declared = scope.Declarations.Where(symbol => IsValueName(symbol, scope.Kind));
            if (scope.Kind == LexicalScopeKind.Module)
            {
                declared = declared.Concat(LibraryClassMembersOf(scopes, scope).Where(member => IsValueName(member, scope.Kind)));
            }

            foreach (var symbol in declared)
            {
                if (scope.Kind == LexicalScopeKind.Module && symbol.GetProperty(SymbolProperties.LibraryAddition))
                {
                    additions.Add(symbol);
                    continue;
                }

                candidates.Add(Describe(symbol), rank);
            }

            // offered only where the resolver binds it: a nearer declaration of the name hides it, and a resolver that binds no class would refuse it.
            if (scope.Kind == LexicalScopeKind.Module && ClassModuleOf(scopes, scope)?.BaseClass?.Name is { } baseClass
                && resolver.ResolveValue(baseClass, ScopeKind.Global, origin).Symbol is VBClassModuleSymbol named)
            {
                candidates.Add(Describe(named), rank);
            }
        }

        foreach (var symbol in ReferencedProjectsNames(tree, scopes, symbol => IsValueName(symbol, LexicalScopeKind.Project),
            name => resolver.ResolveValue(name, ScopeKind.Global, origin)))
        {
            candidates.Add(Describe(symbol), GlobalRank);
        }

        // last, so that a name the project or a library declares is the one offered; ranked as the members of the module they are.
        foreach (var addition in additions)
        {
            candidates.Add(Describe(addition), RankOf(LexicalScopeKind.Module));
        }

        return candidates.ToList();
    }

    // MS-VBAL §4.1, §5.6.10: a project that the origin's project references gives it its public names, which the tree keeps in that project's own scope,
    // beside the origin's and not above it. Which of them the origin sees (a project it references, a member that is not Friend, a module that is not
    // private) is the resolver's to say: a name is offered where it binds to that very declaration from the origin.
    private static IEnumerable<Symbol> ReferencedProjectsNames(ScopeTree tree, IReadOnlyCollection<LexicalScope> scopes, Func<Symbol, bool> offered,
        Func<string, SymbolResolutionResult> resolve)
        => tree.Projects.Where(project => !scopes.Contains(project))
            .SelectMany(project => project.Declarations)
            .Where(symbol => offered(symbol)
                && resolve(symbol.Name) is { IsResolved: true, Symbol: { } bound } && bound.Uri.AbsoluteUri == symbol.Uri.AbsoluteUri);

    // the class module a module scope is of; null for a procedural module's.
    private static VBClassModuleSymbol? ClassModuleOf(IReadOnlyList<LexicalScope> scopes, LexicalScope moduleScope)
        => scopes.SelectMany(scope => scope.DeclaredAs(SymbolUri.ModuleNameOf(moduleScope.Uri))).OfType<VBClassModuleSymbol>()
            .FirstOrDefault(candidate => candidate.Uri.AbsoluteUri == moduleScope.Uri.AbsoluteUri);

    // the members of the library classes a class module names as its own (its host class, its base class), found among the classes the scopes declare by
    // their library's name and their own; events are left out, as an event names no value.
    private static IEnumerable<VBTypeMemberSymbol> LibraryClassMembersOf(IReadOnlyList<LexicalScope> scopes, LexicalScope moduleScope)
    {
        var module = ClassModuleOf(scopes, moduleScope);
        (string? Library, string? Name)[] named = module is null
            ? []
            : [(module.HostClass?.Library, module.HostClass?.ClassName), (module.BaseClass?.Library, module.BaseClass?.Name)];
        foreach (var (library, name) in named)
        {
            if (library is null || name is null)
            {
                continue;
            }

            var found = scopes.SelectMany(scope => scope.DeclaredAs(name)).OfType<VBClassModuleSymbol>()
                .FirstOrDefault(candidate => string.Equals(candidate.GetProperty(SymbolProperties.Library), library, StringComparison.OrdinalIgnoreCase));
            foreach (var member in found?.DefaultInterfaceMembers.Where(member => member is not VBEventMemberSymbol) ?? [])
            {
                yield return member;
            }
        }
    }

    /// <summary>
    /// The names that can be written as a declared type where <paramref name="origin"/> is (<see cref="CompletionSiteKind.Type"/>), or as the class of a
    /// <c>New</c> (<see cref="CompletionSiteKind.NewType"/>). After <c>As</c>: the intrinsic types; the classes, user-defined types and Enums the project and the
    /// libraries declare; the projects and the libraries, which qualify a type name; and <c>New</c>. After <c>New</c>: the classes that can be created, and the
    /// projects and the libraries. Nothing that is no type is offered - not a procedural module, not a local, not a keyword but <c>New</c>.
    /// </summary>
    /// <param name="tree">The scope tree of the composed workspace.</param>
    /// <param name="resolver">What a name binds to from <paramref name="origin"/>: which names of the projects it references it sees.</param>
    /// <param name="origin">Where the lookup originates (<see cref="OriginAt(ScopeTree, Uri, SourcePosition, Uri)"/>).</param>
    /// <param name="creatable">Whether only the classes that <c>New</c> can create are offered.</param>
    public static IReadOnlyList<CompletionCandidate> Types(ScopeTree tree, ISymbolResolver resolver, Uri origin, bool creatable)
    {
        var candidates = new Candidates();
        var scopes = tree.ScopeFor(origin).SelfAndAncestors().ToList();
        var project = ProjectRootOf(scopes);
        foreach (var scope in scopes)
        {
            var rank = RankOf(scope.Kind);
            foreach (var symbol in scope.Declarations.Where(symbol => IsTypeName(symbol, creatable, project) || IsQualifier(symbol)))
            {
                candidates.Add(Describe(symbol), rank);
            }
        }

        foreach (var symbol in ReferencedProjectsNames(tree, scopes, symbol => IsTypeName(symbol, creatable, project),
            name => resolver.ResolveType(name, ScopeKind.Global, origin)))
        {
            candidates.Add(Describe(symbol), GlobalRank);
        }

        if (!creatable)
        {
            // an intrinsic type is the language's own, and ranks before the types of the libraries.
            foreach (var name in IntrinsicTypeNames)
            {
                candidates.Add(new CompletionCandidate(name, CompletionItemKind.TypeParameter), ProjectRank);
            }

            // `As New` declares a variable that is auto-instantiated (MS-VBAL §5.2.3.1.1).
            candidates.Add(new CompletionCandidate("New", CompletionItemKind.Keyword), KeywordRank);
        }

        return candidates.ToList();
    }

    /// <summary>
    /// The classes that can be named where <paramref name="origin"/> is, as the interface of an <c>Implements</c> (<strong>MS-VBAL §5.2.4.2</strong>) or the type
    /// of a <c>TypeOf ... Is</c> (<strong>§5.6.9.8.1</strong>): the class modules of the project, and the classes of the libraries.
    /// </summary>
    /// <param name="tree">The scope tree of the composed workspace.</param>
    /// <param name="resolver">What a name binds to from <paramref name="origin"/>: which names of the projects it references it sees.</param>
    /// <param name="origin">Where the lookup originates (<see cref="OriginAt(ScopeTree, Uri, SourcePosition, Uri)"/>).</param>
    public static IReadOnlyList<CompletionCandidate> Classes(ScopeTree tree, ISymbolResolver resolver, Uri origin)
        => [.. Types(tree, resolver, origin, creatable: false)
            .Where(candidate => candidate.Kind is CompletionItemKind.Class or CompletionItemKind.Interface or CompletionItemKind.Folder)];

    /// <summary>
    /// The events the class module that <paramref name="origin"/> is in declares: what a <c>RaiseEvent</c> raises (<strong>MS-VBAL §5.4.2.20</strong>).
    /// </summary>
    /// <param name="tree">The scope tree of the composed workspace.</param>
    /// <param name="origin">Where the lookup originates (<see cref="OriginAt(ScopeTree, Uri, SourcePosition, Uri)"/>).</param>
    public static IReadOnlyList<CompletionCandidate> EventsOf(ScopeTree tree, Uri origin)
    {
        var candidates = new Candidates();
        var module = tree.ScopeFor(origin).SelfAndAncestors().FirstOrDefault(scope => scope.Kind == LexicalScopeKind.Module);
        foreach (var symbol in module?.Declarations.Where(symbol => symbol.Kind == SymbolKindExt.Event && IsWritable(symbol)) ?? [])
        {
            candidates.Add(Describe(symbol), ModuleRank);
        }

        return candidates.ToList();
    }

    /// <summary>
    /// The types a project or a module declares, as the last part of a qualified type name (<c>VBA.Collection</c>, <c>Module1.Point</c>; <strong>MS-VBAL
    /// §5.6.12</strong>).
    /// </summary>
    /// <param name="tree">The scope tree of the composed workspace.</param>
    /// <param name="owner">The qualifier, as <see cref="ISymbolResolver.ResolveQualifier"/> bound it.</param>
    /// <param name="origin">Where the lookup originates (<see cref="OriginAt(ScopeTree, Uri, SourcePosition, Uri)"/>), whose project is the code's.</param>
    /// <param name="creatable">Whether only the classes that <c>New</c> can create are offered.</param>
    public static IReadOnlyList<CompletionCandidate> TypesOf(ScopeTree tree, Symbol owner, Uri origin, bool creatable)
    {
        var candidates = new Candidates();
        var originProject = ProjectRootOf(tree.ScopeFor(origin).SelfAndAncestors());
        IEnumerable<Symbol> declared = owner switch
        {
            // each project's declared types are in its own project's scope.
            VBProjectSymbol project
                => tree.Global.Declarations.Concat(tree.Projects.SelectMany(scope => scope.Declarations)).Where(symbol => IsOfProject(symbol, project)),
            VBModuleSymbol module when tree.TryGetScope(module.Uri, out var scope) && scope.Kind == LexicalScopeKind.Module => scope.Declarations,
            _ => [],
        };

        foreach (var symbol in declared.Where(symbol => IsTypeName(symbol, creatable, originProject) && !IsPrivate(symbol)))
        {
            candidates.Add(Describe(symbol), ModuleRank);
        }

        return candidates.ToList();
    }

    /// <summary>
    /// The members of a namespace (a project, a procedural module or the base class of the module that names it) as the right-hand side of a member access on
    /// it (<strong>MS-VBAL §5.6.12</strong>): the modules of a project and the members of its procedural modules; the members of a module, its
    /// <c>Private</c> ones only where they are accessible; or the members of the default interface of a class (<see cref="MembersOf(VBType)"/>).
    /// </summary>
    /// <param name="tree">The scope tree of the composed workspace.</param>
    /// <param name="owner">The project, the module or the class.</param>
    /// <param name="origin">
    /// Where the lookup originates (<see cref="OriginAt(ScopeTree, Uri, SourcePosition, Uri)"/>), which decides what is accessible.
    /// </param>
    public static IReadOnlyList<CompletionCandidate> MembersOf(ScopeTree tree, Symbol owner, Uri origin)
    {
        var candidates = new Candidates();
        switch (owner)
        {
            case VBProjectSymbol project:
                var modules = tree.Global.Declarations.OfType<VBModuleSymbol>().Where(module => IsOfProject(module, project)).ToList();
                foreach (var module in modules)
                {
                    candidates.Add(Describe(module), ModuleRank);
                }

                foreach (var module in modules.OfType<VBStandardModuleSymbol>())
                {
                    foreach (var member in DeclaredBy(tree, module).Where(member => !IsPrivate(member) && IsMemberName(member)))
                    {
                        candidates.Add(Describe(member), ProjectRank);
                    }
                }

                break;

            // a library's class holds its members itself, and its scope in the tree declares none: they are those of a value of the class.
            case VBClassModuleSymbol classModule:
                return MembersOf(VBClassType.Of(classModule));

            case VBModuleSymbol module:
                var inside = tree.ScopeFor(origin).SelfAndAncestors().Any(scope => scope.Uri.AbsoluteUri == module.Uri.AbsoluteUri);
                foreach (var member in DeclaredBy(tree, module).Where(member => (inside || !IsPrivate(member)) && IsMemberName(member)))
                {
                    candidates.Add(Describe(member), ModuleRank);
                }

                break;
        }

        return candidates.ToList();
    }

    /// <summary>
    /// The members of a value of the type <paramref name="type"/>, as the right-hand side of a member access on it (<strong>MS-VBAL §5.6.12</strong>): the members
    /// of the default interface of a class, the fields of a user-defined type, the constants of an Enum. None for a type that has no members known when the code is
    /// written - a <c>Variant</c>, an <c>Object</c> - whose members are bound when it runs.
    /// </summary>
    /// <param name="type">The declared type of the expression the member is accessed on.</param>
    public static IReadOnlyList<CompletionCandidate> MembersOf(VBType type)
    {
        var candidates = new Candidates();
        if (type is IVBMemberOwnerType owner && !owner.Members.IsDefault)
        {
            foreach (var member in owner.Members.Where(member => !IsPrivate(member) && IsMemberName(member)))
            {
                candidates.Add(Describe(member), ModuleRank);
            }
        }

        return candidates.ToList();
    }

    /// <summary>
    /// The constants of an <c>Enum</c>, by name: what an argument given to a parameter declared as it is most likely to be (<c>MsgBox "Hello", vbYesNo</c>).
    /// </summary>
    /// <remarks>
    /// A library's <c>Enum</c> carries its constants (<see cref="MembersOf(VBType)"/>). One the workspace declares does not: its constants are declarations of
    /// the module that declares it, each of them of the <c>Enum</c> (<see cref="RDCore.SDK.Model.Symbols.Abstract.Symbol.ParentUri"/>), and are found there.
    /// </remarks>
    /// <param name="tree">The scope tree of the composed workspace.</param>
    /// <param name="type">The <c>Enum</c>.</param>
    public static IReadOnlyList<CompletionCandidate> ConstantsOf(ScopeTree tree, VBEnumType type)
    {
        IEnumerable<CompletionCandidate> constants = MembersOf(type);
        if (!constants.Any() && type.Symbol is VBEnumMemberSymbol enumeration && tree.TryGetScope(enumeration.ParentUri, out var module))
        {
            constants = module.Declarations.OfType<VBEnumConstMemberSymbol>()
                .Where(constant => constant.ParentUri.AbsoluteUri == enumeration.Uri.AbsoluteUri && IsMemberName(constant))
                .Select(constant => Describe(constant) with { Rank = ModuleRank });
        }

        return [.. constants.DistinctBy(constant => constant.Label, StringComparer.OrdinalIgnoreCase).OrderBy(constant => constant.Label, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// The conditional-compilation constants a directive of a module can name (<see cref="CompletionSiteKind.ConditionalConstant"/>): the module's own
    /// <c>#Const</c>s, then the project's, then the predefined constants (<see cref="Runtime.PredefinedConditionalConstants.Names"/>), each by name.
    /// </summary>
    /// <remarks>
    /// <strong>MS-VBAL §3.4.1</strong>: every <c>#Const</c> of the module, those of an excluded block too, declares a constant that every directive of the
    /// module can name, wherever it is written. A name is offered once, as the nearest tier declares it.
    /// </remarks>
    /// <param name="lines">The lines of the module.</param>
    /// <param name="project">The names of the constants the project defines; none unless said otherwise.</param>
    public static IReadOnlyList<CompletionCandidate> ConditionalConstants(IEnumerable<string> lines, IEnumerable<string>? project = null)
    {
        var module = lines.Select(ConditionalConstantDeclaredBy).OfType<string>()
            .Select(name => new CompletionCandidate(name, CompletionItemKind.Constant, Rank: ModuleRank));
        var projects = (project ?? []).Select(name => new CompletionCandidate(name, CompletionItemKind.Constant, Rank: ProjectRank));
        var predefined = Runtime.PredefinedConditionalConstants.Names
            .Select(name => new CompletionCandidate(name, CompletionItemKind.Constant, Rank: GlobalRank));
        return [.. module.Concat(projects).Concat(predefined).DistinctBy(candidate => candidate.Label, StringComparer.OrdinalIgnoreCase)
            .OrderBy(candidate => candidate.Rank).ThenBy(candidate => candidate.Label, StringComparer.OrdinalIgnoreCase)];
    }

    // the name a #Const line declares, without its type character (MS-VBAL §3.4.1: it is ignored); null for any other line.
    private static string? ConditionalConstantDeclaredBy(string line)
    {
        var text = line.TrimStart();
        if (!text.StartsWith('#'))
        {
            return null;
        }

        var directive = text[1..].TrimStart();
        if (!directive.StartsWith("Const", StringComparison.OrdinalIgnoreCase) || directive.Length == 5 || !char.IsWhiteSpace(directive[5]))
        {
            return null;
        }

        var name = new string([.. directive[5..].TrimStart().TakeWhile(character => char.IsLetterOrDigit(character) || character == '_')]);
        return name.Length > 0 && char.IsLetter(name[0]) ? name : null;
    }

    /// <summary>
    /// The project or the module a qualifier names, when it names one: <c>VBA</c>, <c>VBA.Strings</c>, <c>Module1</c> - what a member access is written on that
    /// is a namespace and not a value, and whose members are its declarations (<see cref="MembersOf(ScopeTree, Symbol, Uri)"/>).
    /// </summary>
    /// <remarks>
    /// The first name can also be the base class of the module the lookup originates in: <c>UserControl</c> in a UserControl's code, as RD-VBA adds to
    /// <strong>MS-VBAL §5.6.12</strong> (<see cref="RDCore.SDK.Semantics.NamespaceExpressions"/>). A class named after a <c>.</c> qualifies in a type name only.
    /// </remarks>
    /// <param name="resolver">The resolver of the composed workspace.</param>
    /// <param name="origin">Where the lookup originates (<see cref="OriginAt(ScopeTree, Uri, SourcePosition, Uri)"/>).</param>
    /// <param name="qualifier">The qualifier, as it is written: names separated by <c>.</c>.</param>
    /// <param name="typeContext">
    /// Whether the qualifier is the one of a qualified type name, which is bound in the type binding context (<see cref="ISymbolResolver.ResolveQualifier"/>);
    /// otherwise it is bound as a simple name expression is.
    /// </param>
    /// <returns>The project, the module or the base class; <see langword="null"/> when the qualifier names anything else, or nothing.</returns>
    public static Symbol? NamespaceOf(ISymbolResolver resolver, Uri origin, string qualifier, bool typeContext)
    {
        var parts = qualifier.Split('.');
        if (parts.Any(part => !VBIdentifier.IsIdentifier(part)))
        {
            return null;
        }

        var found = (typeContext
            ? resolver.ResolveQualifier(parts[0], ScopeKind.Global, origin)
            : resolver.ResolveValue(parts[0], ScopeKind.Global, origin)).Symbol;

        // a class the first name binds to as a value is the base class of the module (ISymbolResolver.ResolveValue).
        var qualifies = IsNamespace(found, typeContext) || found is VBClassModuleSymbol;
        foreach (var part in parts.Skip(1))
        {
            if (!qualifies)
            {
                return null;
            }

            found = resolver.ResolveMember(found!, part, origin).Symbol;
            qualifies = IsNamespace(found, typeContext);
        }

        return qualifies ? found : null;
    }

    // a class module qualifies a type name (MS-VBAL §5.6.4), and is no namespace for a member access: its members belong to an instance of it.
    private static bool IsNamespace(Symbol? symbol, bool typeContext)
        => symbol is VBProjectSymbol or VBStandardModuleSymbol || typeContext && symbol is VBClassModuleSymbol;

    // what a module scope of the tree declares: its members - for a module of a library too, whose members the tree places in the module's own scope.
    private static IEnumerable<Symbol> DeclaredBy(ScopeTree tree, VBModuleSymbol module)
        => tree.TryGetScope(module.Uri, out var scope) && scope.Kind == LexicalScopeKind.Module && scope.Uri.AbsoluteUri == module.Uri.AbsoluteUri
            ? scope.Declarations
            : module.Members;

    private static bool IsOfProject(Symbol symbol, VBProjectSymbol project)
        => string.Equals(symbol.GetProperty(SymbolProperties.Library) ?? string.Empty, project.GetProperty(SymbolProperties.Library) ?? string.Empty, StringComparison.Ordinal);

    private static int RankOf(LexicalScopeKind kind) => kind switch
    {
        LexicalScopeKind.Procedure => ProcedureRank,
        LexicalScopeKind.Module => ModuleRank,
        LexicalScopeKind.Project => ProjectRank,
        _ => GlobalRank,
    };

    // a name in the default binding context (MS-VBAL §5.6.10): never a user-defined type or a class, which are names only as types - a class is a value only as its
    // predeclared instance, which is a variable of its own.
    private static bool IsValueName(Symbol symbol, LexicalScopeKind scope)
        => IsWritable(symbol)
            && !IsHidden(symbol)
            && symbol is not (VBClassModuleSymbol or VBUserDefinedTypeMemberSymbol or PrecompilerConstantSymbol)
            && symbol.Kind is not (SymbolKindExt.Class or SymbolKindExt.Interface or SymbolKindExt.UserDefinedType or SymbolKindExt.Event or SymbolKindExt.LineLabel
                or SymbolKindExt.Attribute or SymbolKindExt.Directive or SymbolKindExt.Operator or SymbolKindExt.Ignored)
            // a module's Private members are its own, and the tree places them in its scope alone; what the global scope has of a library is its public face.
            && (scope is not LexicalScopeKind.Global || !IsPrivate(symbol));

    // the root of the project the scopes are of: the project of the code that names a type.
    private static Uri? ProjectRootOf(IEnumerable<LexicalScope> scopes) => scopes.FirstOrDefault(scope => scope.Kind == LexicalScopeKind.Project)?.Uri;

    // a name in the type binding context (MS-VBAL §5.6.4): a class, a user-defined type or an Enum; for New, a class that can be created, which a class of
    // the project of the code that names it is, whatever its instancing mode (§5.2.3.1.4).
    private static bool IsTypeName(Symbol symbol, bool creatable, Uri? project)
    {
        if (!IsWritable(symbol) || IsHidden(symbol))
        {
            return false;
        }

        var isClass = symbol is VBClassModuleSymbol || symbol.Kind is SymbolKindExt.Class or SymbolKindExt.Interface;
        if (creatable)
        {
            return isClass && (!symbol.TryGetProperty(SymbolProperties.Creatable, out var canCreate) || canCreate
                || project is not null && SymbolProperties.IsDefinedInProject(symbol, project));
        }

        return isClass || symbol is VBUserDefinedTypeMemberSymbol or VBEnumMemberSymbol
            || symbol.Kind is SymbolKindExt.UserDefinedType or SymbolKindExt.Enum;
    }

    // what qualifies a type name in a list of types: a project, or a library. A procedural module can qualify one too (MS-VBAL §5.6.4), but the type it declares
    // is offered by its own name, and a module is no type: it is not offered where a type is written.
    private static bool IsQualifier(Symbol symbol) => IsWritable(symbol) && symbol is VBProjectSymbol;

    // what a member access can name: anything a module or a type declares but its events, which are raised and handled and never accessed (MS-VBAL §5.3.1.13).
    private static bool IsMemberName(Symbol symbol)
        => IsWritable(symbol)
            && !IsHidden(symbol)
            && symbol.Kind is not (SymbolKindExt.Event or SymbolKindExt.LineLabel or SymbolKindExt.Attribute or SymbolKindExt.Directive or SymbolKindExt.Operator
                or SymbolKindExt.Ignored);

    // a name that can be written: as it is, or in brackets (MS-VBAL §3.3.5.3 <foreign-name>), which hold any character of a line but a `]`. The platform names
    // some of its symbols in ways the language cannot (an operator, a synthetic member), and the synthetic names and the hidden names of a library start with
    // an underscore: none of them is offered.
    private static bool IsWritable(Symbol symbol) => VBIdentifier.IsIdentifier(symbol.Name) || IsForeignName(symbol.Name);

    private static bool IsForeignName(string name)
        => name.Length > 0 && name[0] != '_' && name.Any(char.IsLetterOrDigit) && name.AsSpan().IndexOfAny("]\r\n") < 0;

    private static bool IsHidden(Symbol symbol)
        => (symbol.GetProperty(SymbolProperties.MemberFlags) & SymbolProperties.HiddenMemberFlag) != 0
            || symbol is ITypedSymbol { ResolvedType: VBClassType { IsHidden: true } } && symbol is VBClassModuleSymbol;

    private static bool IsPrivate(Symbol symbol) => symbol is AccessibleTypedSymbol { AccessModifier: AccessModifier.Private };

    // the candidate a symbol is: its name as it is written, in brackets when it is no identifier; its kind, and what is said of it.
    private static CompletionCandidate Describe(Symbol symbol)
        => new(VBIdentifier.IsIdentifier(symbol.Name) ? symbol.Name : $"[{symbol.Name}]", KindOf(symbol), DetailOf(symbol), DocumentationOf(symbol), symbol);

    // what is said of a symbol: its doc string, after the mark of what RD-VBA adds to a library that its type library does not declare.
    private static string? DocumentationOf(Symbol symbol)
    {
        var documentation = symbol.GetProperty(SymbolProperties.DocString);
        if (!symbol.GetProperty(SymbolProperties.LibraryAddition) || symbol.GetProperty(SymbolProperties.Library) is not { Length: > 0 } library)
        {
            return documentation;
        }

        var addition = SymbolTexts.LibraryAddition(library);
        return documentation is { Length: > 0 } ? $"{addition}\n\n{documentation}" : addition;
    }

    private static CompletionItemKind KindOf(Symbol symbol) => symbol switch
    {
        VBProjectSymbol => CompletionItemKind.Folder,
        VBClassModuleSymbol => CompletionItemKind.Class,
        VBModuleSymbol => CompletionItemKind.Module,
        VBPredeclaredInstanceSymbol => CompletionItemKind.Variable,
        VBParameterSymbol => CompletionItemKind.Variable,
        _ => symbol.Kind switch
        {
            SymbolKindExt.Module => CompletionItemKind.Module,
            SymbolKindExt.Project => CompletionItemKind.Folder,
            SymbolKindExt.Class => CompletionItemKind.Class,
            SymbolKindExt.Interface => CompletionItemKind.Interface,
            SymbolKindExt.Procedure => CompletionItemKind.Method,
            SymbolKindExt.Function => CompletionItemKind.Function,
            SymbolKindExt.Property => CompletionItemKind.Property,
            SymbolKindExt.Field => CompletionItemKind.Field,
            SymbolKindExt.Enum => CompletionItemKind.Enum,
            SymbolKindExt.EnumMember => CompletionItemKind.EnumMember,
            SymbolKindExt.Constant => CompletionItemKind.Constant,
            SymbolKindExt.UserDefinedType => CompletionItemKind.Struct,
            SymbolKindExt.Event => CompletionItemKind.Event,
            _ => CompletionItemKind.Variable,
        },
    };

    // the type of what has one, and the signature of what is called: `Function Mid(String As Variant, Start As Long, Optional Length As Variant) As Variant`.
    private static string? DetailOf(Symbol symbol)
    {
        if (SignatureDescription.Of(symbol) is { } signature)
        {
            return signature.Label;
        }

        var type = symbol is ITypedSymbol typed && typed.ResolvedType is not VBUnknownType ? typed.ResolvedType : null;
        return type is null || symbol is VBModuleSymbol or VBProjectSymbol || symbol.Kind is SymbolKindExt.Enum or SymbolKindExt.UserDefinedType or SymbolKindExt.Class
            ? null
            : $"{symbol.Name}{AsClauses.Of(symbol)}";
    }

    // one candidate per name, the first one added - which is the one nearest to where the list was asked for - ranked by where it was found.
    private sealed class Candidates
    {
        private readonly Dictionary<string, CompletionCandidate> _byName = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _order = [];

        public void Add(CompletionCandidate candidate, int rank)
        {
            if (_byName.TryAdd(candidate.Label, candidate with { Rank = rank }))
            {
                _order.Add(candidate.Label);
            }
        }

        public IReadOnlyList<CompletionCandidate> ToList() => [.. _order.Select(name => _byName[name])];
    }
}
