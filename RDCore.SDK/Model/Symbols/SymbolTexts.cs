using System.Globalization;
using System.Resources;

namespace RDCore.SDK.Model.Symbols;

/// <summary>
/// What the platform says of a symbol where an editor shows it to the reader (a hover, the documentation of a completion item, or the answer to a request for
/// its references), in the language of the reader. Each text is formatted with the reader's culture; a culture the platform has no texts for gets the
/// English texts.
/// </summary>
public static class SymbolTexts
{
    private static readonly ResourceManager Messages = new("RDCore.SDK.Semantics.Refactoring.RefactoringMessages", typeof(SymbolTexts).Assembly);

    /// <summary>
    /// What a hover says declares a symbol: its module, procedure, <c>Enum</c> or <c>Type</c>, as in <c>Member of VBA.Interaction</c>.
    /// </summary>
    /// <param name="container">The name of the module, procedure, <c>Enum</c> or <c>Type</c> that declares the symbol, as the hover shows it.</param>
    /// <param name="culture">The language of the reader; the current UI culture by default.</param>
    /// <returns>The text, formatted with <paramref name="culture"/>.</returns>
    public static string MemberOf(string container, CultureInfo? culture = null) => Say("Hover_MemberOf", culture, container);

    /// <summary>
    /// What a hover says a Visual Basic 6.0 control array is (several controls of a form that share one name and are told apart by their <c>Index</c>):
    /// <c>Control array of VB.CommandButton</c>.
    /// </summary>
    /// <param name="controlClass">The qualified name of the class of its controls.</param>
    /// <param name="culture">The language of the reader; the current UI culture by default.</param>
    /// <returns>The text, formatted with <paramref name="culture"/>.</returns>
    public static string ControlArrayOf(string controlClass, CultureInfo? culture = null) => Say("Hover_ControlArrayOf", culture, controlClass);

    /// <summary>
    /// What a hover says the default instance variable of a class is (MS-VBAL §5.2.4.1.2), which no statement declares: <c>Class1 (default instance)</c>.
    /// </summary>
    /// <param name="className">The name of the class, as the hover writes it: <c>Class1</c> in plain text, <c>`Class1`</c> in Markdown.</param>
    /// <param name="culture">The language of the reader; the current UI culture by default.</param>
    /// <returns>The text, formatted with <paramref name="culture"/>.</returns>
    public static string DefaultInstance(string className, CultureInfo? culture = null) => Say("Hover_DefaultInstance", culture, className);

    /// <summary>
    /// What a hover says a name may hold a value of, where its declaration does not say: <c>v: Integer or String</c>; <c>v: at least Integer or String</c>
    /// when the code also gives it values of types it does not know; <c>d: Scripting.Dictionary (inferred)</c> when the types are inferred from how the code
    /// creates or uses the value.
    /// </summary>
    /// <param name="name">The name, as the hover writes it.</param>
    /// <param name="candidates">The types, in order: the last two are joined by "or", any others by commas.</param>
    /// <param name="isComplete">Whether the types are every type the name may hold; when <see langword="false"/>, the text says "at least".</param>
    /// <param name="isInferred">Whether the types are inferred from how the code creates or uses the value, which its declaration does not say.</param>
    /// <param name="culture">The language of the reader; the current UI culture by default.</param>
    /// <returns>The text, formatted with <paramref name="culture"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="candidates"/> is empty.</exception>
    public static string Candidates(string name, IReadOnlyList<string> candidates, bool isComplete, bool isInferred, CultureInfo? culture = null)
    {
        if (candidates.Count == 0)
        {
            throw new ArgumentException("A hover says at least one type.", nameof(candidates));
        }

        var types = candidates.Count == 1
            ? candidates[0]
            : Say("Hover_CandidatesOr", culture, string.Join(", ", candidates.Take(candidates.Count - 1)), candidates[^1]);
        if (isInferred)
        {
            types = Say("Hover_CandidatesInferred", culture, types);
        }

        return Say(isComplete ? "Hover_Candidates" : "Hover_CandidatesOpen", culture, name, types);
    }

    /// <summary>
    /// What a completion item says of a member offered because of what the name before the dot is inferred to be
    /// (<see cref="Completion.CompletionCandidate.IsInferred"/>): <c>inferred</c>.
    /// </summary>
    /// <param name="culture">The language of the reader; the current UI culture by default.</param>
    /// <returns>The text, in the language of the reader.</returns>
    public static string Inferred(CultureInfo? culture = null) => Say("Completion_Inferred", culture);

    /// <summary>
    /// What a hover or a completion item (ahead of its documentation) says of a member RD-VBA adds to a library
    /// (<see cref="Abstract.SymbolProperties.LibraryAddition"/>): <c>RD-VBA addition: the type library of VB does not declare it.</c>
    /// </summary>
    /// <param name="library">The name of the library the member is added to.</param>
    /// <param name="culture">The language of the reader; the current UI culture by default.</param>
    /// <returns>The text, formatted with <paramref name="culture"/>.</returns>
    public static string LibraryAddition(string library, CultureInfo? culture = null) => Say("Symbol_LibraryAddition", culture, library);

    /// <summary>
    /// What a client is told of the references of a symbol where a name is written whose binding cannot be told, which may be the symbol:
    /// <c>The references of 'Foo' may be incomplete: what 'Foo' refers to at Module1 4:12 is not known.</c>
    /// </summary>
    /// <param name="name">The name the symbol is declared with.</param>
    /// <param name="where">Where the first such name is written, as the client names a position.</param>
    /// <param name="culture">The language of the reader; the current UI culture by default.</param>
    /// <returns>The text, formatted with <paramref name="culture"/>.</returns>
    public static string ReferencesIncomplete(string name, string where, CultureInfo? culture = null) => Say("References_Incomplete", culture, name, where);

    private static string Say(string key, CultureInfo? culture, params object[] arguments)
    {
        culture ??= CultureInfo.CurrentUICulture;
        return string.Format(culture, Messages.GetString(key, culture) ?? key, arguments);
    }
}
