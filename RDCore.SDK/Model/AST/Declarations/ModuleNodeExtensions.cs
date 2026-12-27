using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Directives;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.AST.Statements;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Semantics.Flags;
using RDCore.SDK.Model.Values.Intrinsic;
using System.Collections.Immutable;

namespace RDCore.SDK.Model.AST.Declarations;

/// <summary>
/// Helpers over a parsed <see cref="ModuleNode"/>.
/// </summary>
public static class ModuleNodeExtensions
{
    /// <summary>
    /// The module name declared by the module-level <c>Attribute VB_Name</c> directive, or
    /// <c>null</c> when the module declares none.
    /// </summary>
    /// <param name="module">The module.</param>
    /// <remarks>
    /// This is the authoritative programmatic name of a module; callers that also need the file-name
    /// fallback should route through <c>ModuleName.Resolve</c>. The name is the value of the directive
    /// <see cref="GetDeclaredNameDirective"/> gives, unquoted as a string literal.
    /// </remarks>
    public static string? GetDeclaredName(this ModuleNode module)
        => module.GetDeclaredNameDirective() is { } attribute ? Unquote(attribute.Value) : null;

    /// <summary>
    /// The module-level <c>Attribute VB_Name</c> directive that declares the module's name (<strong>MS-VBAL §4.2</strong>), or <see langword="null"/>
    /// when the module declares none: the first such directive the module writes.
    /// </summary>
    /// <param name="module">The module.</param>
    /// <remarks>
    /// Its location is where the module says its name, which is where a diagnostic about that name is reported. A member-qualified attribute
    /// (<c>Attribute Foo.VB_Description</c>) carries a <see cref="AttributeDirectiveNode.Binding"/> and does not declare a module name.
    /// </remarks>
    public static AttributeDirectiveNode? GetDeclaredNameDirective(this ModuleNode module)
    {
        foreach (var child in module.Children)
        {
            if (child is AttributeDirectiveNode { Binding: null } attribute
                && string.Equals(attribute.Name, Tokens.VB_Name, StringComparison.OrdinalIgnoreCase))
            {
                return attribute;
            }
        }

        return null;
    }

    /// <summary>
    /// The object expression of the innermost <c>With</c> block whose body holds <paramref name="location"/>: what a member access written there with nothing
    /// before its <c>.</c> or <c>!</c> is made on (<strong>MS-VBAL §5.4.2.21</strong>, <strong>§5.6.15</strong>).
    /// </summary>
    /// <param name="module">The module.</param>
    /// <param name="location">The place, as a document and a range. Only the blocks written in that document are considered.</param>
    /// <returns>The block's <see cref="WithStatementNode.WithExpression"/>, as written, or <see langword="null"/> when no block's body holds the place.</returns>
    /// <remarks>
    /// A block's body starts where its object expression ends: in <c>With .Child</c>, <c>.Child</c> is a member of the object of the enclosing block, which
    /// this method gives for the location of <c>.Child</c>. Blocks written inside other statements, such as an <c>If</c>, a loop or a <c>Case</c>, are
    /// found too. Each call walks the module's tree once.
    /// </remarks>
    public static ExpressionNode? WithExpressionAround(this ModuleNode module, SourceLocation location)
    {
        ArgumentNullException.ThrowIfNull(module);

        // the blocks that hold the location are nested in each other, and the walk reaches an outer one first.
        return module.Descendants().OfType<WithStatementNode>().LastOrDefault(with
            => with.SourceLocation.Uri == location.Uri
                && with.WithExpression.SourceLocation.Range.End <= location.Range.Start
                && location.Range.End <= with.SourceLocation.Range.End)?.WithExpression;
    }

    /// <summary>
    /// The <see cref="ModuleDirectives"/> a module declares, read from its <c>Option</c> directives and its <c>Attribute VB_PredeclaredId</c>,
    /// <c>VB_Creatable</c>, <c>VB_Exposed</c> and <c>VB_Extensible</c> declarations.
    /// </summary>
    /// <param name="module">The module, or <c>null</c> for a module that did not parse.</param>
    /// <returns>
    /// The module's directives, or <see cref="ModuleDirectives.None"/> when <paramref name="module"/> is
    /// <c>null</c>: a module nobody could read declares nothing, which is also what every default says.
    /// </returns>
    /// <remarks>
    /// Every consumer that needs the whole set reads it here rather than assembling its own, so a
    /// directive added to <see cref="ModuleDirectives"/> reaches all of them at once. <c>Strict</c> is
    /// not among them: it comes from an RD-VBA annotation rather than an <c>Option</c> directive. An <c>Option</c> directive that is
    /// <see cref="DirectiveNode.IsExcluded"/> states nothing (<strong>MS-VBAL §3.4</strong>).
    /// </remarks>
    public static ModuleDirectives GetModuleDirectives(this ModuleNode? module) => module is null
        ? ModuleDirectives.None
        : new ModuleDirectives(
            Explicit: module.HasOptionExplicit(),
            Compare: module.GetOptionCompare(),
            Base: module.GetOptionBase(),
            PrivateModule: module.HasOptionPrivateModule(),
            PredeclaredId: module.IsPredeclared(),
            Creatable: module.IsCreatable(),
            Extensible: module.IsExtensible(),
            Exposed: module.IsExposed());

    /// <summary>
    /// The module with <see cref="DirectiveNode.IsExcluded"/> saying, of each directive that is a direct child of it, whether it is written in one of the
    /// dead branches (<strong>MS-VBAL §3.4</strong>).
    /// </summary>
    /// <param name="module">The module, as it is written.</param>
    /// <param name="dead">Where the branches that are not live are, each in the file it is written in: a directive is in one when the start of its range
    /// is, both ends of the branch included. Empty when every branch is live.</param>
    /// <returns>A copy of the module with the directives marked; <paramref name="module"/> itself when every directive already says what
    /// <paramref name="dead"/> says.</returns>
    /// <remarks>
    /// A directive outside every dead branch is marked as not excluded, so the module can be marked again when the conditional compilation constants
    /// change.
    /// </remarks>
    public static ModuleNode WithExcludedDirectives(this ModuleNode module, IReadOnlyCollection<SourceLocation> dead)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(dead);

        ImmutableArray<SyntaxNode>.Builder? marked = null;
        for (var index = 0; index < module.Children.Length; index++)
        {
            if (module.Children[index] is not DirectiveNode directive)
            {
                continue;
            }

            var excluded = IsDead(dead, directive.SourceLocation);
            if (excluded != directive.IsExcluded)
            {
                marked ??= module.Children.ToBuilder();
                marked[index] = directive with { IsExcluded = excluded };
            }
        }

        return marked is null ? module : module with { Children = marked.ToImmutable() };
    }

    /// <summary>
    /// The module with the live header of each procedure whose header is written once in each branch of a <c>#If</c> block as the procedure's own, and the
    /// others as its <see cref="MemberDeclarationNode.HeaderAlternatives"/> (<strong>MS-VBAL §3.4</strong>).
    /// </summary>
    /// <param name="module">The module, as it is written.</param>
    /// <param name="dead">Where the branches that are not live are, each in the file it is written in: a header is in one when the start of its range is,
    /// both ends of the branch included. Empty when every branch is live.</param>
    /// <returns>A copy of the module with the live headers in place; <paramref name="module"/> itself when no procedure takes another header.</returns>
    /// <remarks>
    /// <para>
    /// A procedure takes another header when its own is in a dead branch: the first of its alternatives that is in none, and that the same statement closes,
    /// <c>End Sub</c>, <c>End Function</c> or <c>End Property</c>. When there is none, the procedure is left as it is.
    /// </para>
    /// <para>
    /// The procedure is then the header's node, its range from the start of that header to the end of the procedure, with the body and the
    /// <see cref="MemberDeclarationNode.EndRange"/> it had. The header it had is an alternative like the others, whose range ends where its dead branch does.
    /// The procedure stays in the order its file is written in: a declaration that a branch writes before its header comes before the procedure when that
    /// header is the live one.
    /// </para>
    /// <para>
    /// No header is lost, so this can be asked again of the module it returns when the conditional compilation constants change.
    /// </para>
    /// </remarks>
    public static ModuleNode WithLiveHeaders(this ModuleNode module, IReadOnlyCollection<SourceLocation> dead)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(dead);

        ImmutableArray<SyntaxNode>.Builder? children = null;
        foreach (var child in module.Children)
        {
            if (child is MemberDeclarationNode { HeaderAlternatives.IsDefaultOrEmpty: false } procedure && LiveAlternativeOf(procedure, dead) is { } live)
            {
                children ??= module.Children.ToBuilder();
                Replace(children, procedure, procedure.WithOwnHeader(live, EndOfBranch(dead, procedure.SourceLocation)));
            }
        }

        return children is null ? module : module with { Children = children.ToImmutable() };
    }

    // the header the procedure takes in place of its own; null when its own is live, or when no live one is closed by the statement that closes the procedure.
    private static MemberDeclarationNode? LiveAlternativeOf(MemberDeclarationNode procedure, IReadOnlyCollection<SourceLocation> dead)
        => IsDead(dead, procedure.SourceLocation)
            ? procedure.HeaderAlternatives.FirstOrDefault(header
                => !IsDead(dead, header.SourceLocation) && IsClosedAlike(header.MemberKind, procedure.MemberKind))
            : null;

    // End Property closes a Get, a Let and a Set.
    private static bool IsClosedAlike(MemberKind one, MemberKind other) => one == other || (one.IsProperty() && other.IsProperty());

    // puts a procedure in the place of the one it is made of, then past the neighbours that its new start comes after or before. Only neighbours of the same
    // file: the children of a module written in several files are not in the order of their positions.
    private static void Replace(ImmutableArray<SyntaxNode>.Builder children, MemberDeclarationNode written, MemberDeclarationNode procedure)
    {
        var at = 0;
        while (!ReferenceEquals(children[at], written))
        {
            at++;
        }

        for (; at + 1 < children.Count && IsBefore(children[at + 1], procedure); at++)
        {
            children[at] = children[at + 1];
        }

        for (; at > 0 && IsBefore(procedure, children[at - 1]); at--)
        {
            children[at] = children[at - 1];
        }

        children[at] = procedure;
    }

    // whether one node starts before another of the same file.
    private static bool IsBefore(SyntaxNode one, SyntaxNode other)
        => one.SourceLocation.Uri == other.SourceLocation.Uri && one.SourceLocation.Range.Start < other.SourceLocation.Range.Start;

    // where the innermost dead branch that holds a location ends: the branches that hold it are nested, and the innermost is the first to end.
    private static SourcePosition EndOfBranch(IReadOnlyCollection<SourceLocation> dead, SourceLocation location)
        => dead.Where(branch => Holds(branch, location)).Min(branch => branch.Range.End);

    private static bool IsDead(IReadOnlyCollection<SourceLocation> dead, SourceLocation location) => dead.Any(branch => Holds(branch, location));

    // whether the branch holds where something starts: the range of a branch is inclusive of both its ends, and one of another file holds nothing.
    internal static bool Holds(SourceLocation branch, SourceLocation location)
        => branch.Uri == location.Uri && location.Range.Start >= branch.Range.Start && location.Range.Start <= branch.Range.End;

    // the module's Option directives that are part of it: not those of a dead branch (MS-VBAL §3.4).
    private static IEnumerable<ModuleOptionDirectiveNode> OptionsOf(ModuleNode module)
        => module.Children.OfType<ModuleOptionDirectiveNode>().Where(directive => !directive.IsExcluded);

    /// <summary>
    /// Whether the module declares <c>Option Private Module</c> (<strong>MS-VBAL §5.2.1.4</strong>); <see langword="false"/> when it does not. A
    /// directive that is <see cref="DirectiveNode.IsExcluded"/> declares nothing.
    /// </summary>
    /// <param name="module">The module.</param>
    public static bool HasOptionPrivateModule(this ModuleNode module)
        => OptionsOf(module).Any(directive => directive.ModuleOption == ModuleOptions.OptionPrivateModule);

    /// <summary>
    /// Whether the module declares <c>Option Explicit</c> (<strong>MS-VBAL §5.2.1.3</strong>); <see langword="false"/> when it does not. A directive that is
    /// <see cref="DirectiveNode.IsExcluded"/> declares nothing.
    /// </summary>
    /// <param name="module">The module.</param>
    public static bool HasOptionExplicit(this ModuleNode module)
        => OptionsOf(module).Any(directive => directive.ModuleOption == ModuleOptions.OptionExplicit);

    /// <summary>
    /// The comparison mode the module declares with an <c>Option Compare</c> directive (<strong>MS-VBAL §5.2.1.1</strong>),
    /// <see cref="OptionCompare.Binary"/> when it declares none. A directive that is <see cref="DirectiveNode.IsExcluded"/> declares nothing.
    /// </summary>
    /// <param name="module">The module.</param>
    public static OptionCompare GetOptionCompare(this ModuleNode module)
    {
        foreach (var child in OptionsOf(module))
        {
            switch (child.ModuleOption)
            {
                case ModuleOptions.OptionCompareText:
                    return OptionCompare.Text;
                case ModuleOptions.OptionCompareDatabase:
                    return OptionCompare.Database;
                case ModuleOptions.OptionCompareBinary:
                    return OptionCompare.Binary;
            }
        }

        return OptionCompare.Binary;
    }

    /// <summary>
    /// The lower bound an array dimension declared without one takes in this module
    /// (<strong>MS-VBAL §5.2.1.2</strong>): <c>1</c> when the module declares <c>Option Base 1</c>,
    /// and <c>0</c> when it declares <c>Option Base 0</c> or no <c>Option Base</c> at all. A directive that is <see cref="DirectiveNode.IsExcluded"/>
    /// declares nothing.
    /// </summary>
    /// <param name="module">The module.</param>
    public static int GetOptionBase(this ModuleNode module)
    {
        foreach (var child in OptionsOf(module))
        {
            switch (child.ModuleOption)
            {
                case ModuleOptions.OptionBase1:
                    return 1;
                case ModuleOptions.OptionBase0:
                    return 0;
            }
        }

        return 0;
    }

    /// <summary>
    /// Whether a class module is instantiable via <c>New</c> from another project, per its <c>Attribute VB_Creatable</c>
    /// directive (<strong>MS-VBAL §4.2</strong>). Defaults to <see langword="false"/> for a module that declares no such attribute: vb6.exe builds
    /// that class as a coclass without <c>TYPEFLAG_FCANCREATE</c>, as it does <c>VB_Creatable = False</c>.
    /// </summary>
    /// <param name="module">The module, of any kind: a module that is not a class declares no such attribute.</param>
    public static bool IsCreatable(this ModuleNode module)
        => AttributeSaysTrue(module, Tokens.VB_Creatable);

    /// <summary>
    /// Whether a class module is accessible within the projects that reference its project, per its <c>Attribute VB_Exposed</c> directive
    /// (<strong>MS-VBAL §5.2.4.1.1</strong>). Defaults to <see langword="false"/>, the <em>Private</em> instancing mode, for a module that declares no
    /// such attribute.
    /// </summary>
    /// <param name="module">The module.</param>
    public static bool IsExposed(this ModuleNode module)
        => AttributeSaysTrue(module, Tokens.VB_Exposed);

    /// <summary>
    /// Whether a class module has a predeclared default instance, per its
    /// <c>Attribute VB_PredeclaredId</c> directive (<strong>MS-VBAL §5.2.4.1.2</strong>). Defaults to
    /// <see langword="false"/> for a module that declares no such attribute, as the VBE has it.
    /// </summary>
    /// <param name="module">The module.</param>
    public static bool IsPredeclared(this ModuleNode module)
        => AttributeSaysTrue(module, Tokens.VB_PredeclaredId);

    /// <summary>
    /// Whether an object of a class module can keep a value from one call of its members to the next: the module declares a variable
    /// (<strong>MS-VBAL §5.2.3.1</strong>), or one of its procedures declares a <c>Static</c> variable (<strong>§5.4.3.1</strong>) or is itself declared
    /// <c>Static</c> (<strong>§5.3.1.2</strong>).
    /// </summary>
    /// <param name="module">The module. The controls of a form are not in its tree, and do not count.</param>
    /// <returns><see langword="true"/> when an object of the class can hold a value of its own.</returns>
    /// <remarks>
    /// This is the answer the syntax tree gives, before the class is loaded; <see cref="ClassModuleSemanticFlags.Stateful"/> is the answer of its symbols.
    /// They differ in two cases, where this one is <see langword="true"/>:
    /// <list type="bullet">
    /// <item><description>a <c>Static</c> procedure that has no variable at all: the flag sees implicit variables and the tree does not declare them, so
    /// here every <c>Static</c> procedure counts;</description></item>
    /// <item><description>a variable declared only in a branch of an <c>#If</c> block that is not compiled, unless that branch was taken out of the
    /// tree.</description></item>
    /// </list>
    /// </remarks>
    public static bool IsStateful(this ModuleNode module)
        => module.Children.Any(declared => declared is VariableDeclarationNode)
            || module.Descendants().Any(declared => declared is VariableDeclarationNode { IsStatic: true } or MemberDeclarationNode { IsStatic: true });

    /// <summary>
    /// Whether a module is an extensible module (<strong>MS-VBAL §4.2.1</strong>) - what a host's document modules are -
    /// per its <c>Attribute VB_Extensible</c> directive. Defaults to <c>false</c>: a module that declares no such
    /// attribute is an ordinary one.
    /// </summary>
    /// <param name="module">The module.</param>
    public static bool IsExtensible(this ModuleNode module)
        => AttributeSaysTrue(module, Tokens.VB_Extensible);

    /// <summary>
    /// Whether the value of an <c>Attribute</c> directive is true: the word <c>True</c>, or an integer literal that a <c>Long</c> holds and
    /// that is not <c>0</c> (<c>Attribute VB_PredeclaredId = -1</c>).
    /// </summary>
    /// <param name="attribute">The directive, module-level or member-level.</param>
    public static bool SaysTrue(this AttributeDirectiveNode attribute)
    {
        ArgumentNullException.ThrowIfNull(attribute);
        return string.Equals(attribute.Value.Trim(), Tokens.True, StringComparison.OrdinalIgnoreCase)
            || IntegerOf(attribute.Value) is { } number && number != 0;
    }

    // whether the module's own Attribute <name> directive says true; false when the module declares none.
    private static bool AttributeSaysTrue(ModuleNode module, string name)
        => module.Children.OfType<AttributeDirectiveNode>().FirstOrDefault(attribute => attribute.Binding is null
            && string.Equals(attribute.Name, name, StringComparison.OrdinalIgnoreCase)) is { } declared
                && declared.SaysTrue();

    // the number an attribute's value writes: an integer literal (MS-VBAL §3.3.2), with a sign before it or none. A &H or &O literal is two's complement,
    // of 16 bits when they hold it and no & suffix says otherwise, else of 32. null for anything else, and for a number no Long holds.
    private static int? IntegerOf(string? value)
    {
        if (value?.Trim() is not { Length: > 0 } text)
        {
            return null;
        }

        var sign = text[0] == '-' ? -1 : 1;
        if (text[0] is '-' or '+')
        {
            text = text[1..].TrimStart();
        }

        if (!VBFixedStringType.TryParseLengthLiteral(text, out var number))
        {
            return null;
        }

        if (text[0] == '&' && !text.EndsWith('^'))
        {
            number = number switch
            {
                >= 0 and <= ushort.MaxValue when !text.EndsWith('&') => unchecked((short)number),
                >= 0 and <= uint.MaxValue => unchecked((int)number),
                _ => number,
            };
        }

        number *= sign;
        return number is >= int.MinValue and <= int.MaxValue ? (int)number : null;
    }

    /// <summary>
    /// The value of a member's own <c>Attribute &lt;member&gt;.VB_UserMemId</c> directive, or of a module variable's
    /// <c>Attribute &lt;variable&gt;.VB_VarUserMemId</c>; <c>null</c> when the module declares neither for that name, or writes a value that is not
    /// an integer literal a <c>Long</c> holds. RD-VBA's own use of the value: <c>WellKnownDispIds.Value</c> (<c>0</c>) denotes the class's default member,
    /// <c>WellKnownDispIds.NewEnum</c> (<c>-4</c>) its enumeration member.
    /// </summary>
    /// <remarks>
    /// A procedure's attribute is written in its body, so it is a child of that member's <see cref="MemberDeclarationNode"/>. A variable's is written
    /// at module level, so it is a child of the module. The value is an integer literal, <c>&amp;H</c> and <c>&amp;O</c> included
    /// (<strong>MS-VBAL §3.3.2</strong>).
    /// </remarks>
    /// <param name="module">The module that declares the member or variable.</param>
    /// <param name="memberName">The name of the member or variable, compared without regard to case.</param>
    public static int? GetMemberUserMemId(this ModuleNode module, string memberName)
        => IntegerOf(module.GetMemberAttribute(memberName, Tokens.VB_UserMemId)
            ?? module.GetMemberAttribute(memberName, Tokens.VB_VarUserMemId));

    /// <summary>
    /// The text of the module's own <c>Attribute VB_Description</c> directive (<strong>RD-VBAL §3.1.1.7</strong>): what the module is, as the VBE's Object
    /// Browser shows it. <see langword="null"/> when the module declares none.
    /// </summary>
    /// <param name="module">The module.</param>
    /// <remarks>
    /// The value is a string literal: its quotes are not part of the text, and a doubled quote in it is one. An empty string describes nothing. A
    /// <c>'@ModuleDescription</c> annotation is trivia, which no node of the tree holds: <see cref="DocStrings.GetModuleDescription"/> reads the
    /// attribute, else the annotation.
    /// </remarks>
    public static string? GetModuleDescription(this ModuleNode module)
        => module.GetModuleDescriptionDirective() is { } attribute ? DescriptionOf(attribute.Value) : null;

    /// <summary>
    /// The module's own <c>Attribute VB_Description</c> directive that describes it (<see cref="GetModuleDescription(ModuleNode)"/>): the first one that
    /// describes something. <see langword="null"/> when the module declares none.
    /// </summary>
    /// <param name="module">The module.</param>
    public static AttributeDirectiveNode? GetModuleDescriptionDirective(this ModuleNode module)
        => module.Children.OfType<AttributeDirectiveNode>().FirstOrDefault(attribute => attribute.Binding is null
            && string.Equals(attribute.Name, Tokens.VB_Description, StringComparison.OrdinalIgnoreCase) && DescriptionOf(attribute.Value) is not null);

    /// <summary>
    /// The text of a member's own <c>Attribute &lt;member&gt;.VB_Description</c> directive (<strong>RD-VBAL §3.1.1.7</strong>): what the member does, as the
    /// VBE's Object Browser and a completion list show it. <see langword="null"/> when the module declares none for that member.
    /// </summary>
    /// <param name="module">The module that declares the member.</param>
    /// <param name="memberName">The name of the member, compared without regard to case.</param>
    /// <remarks>
    /// The value is a string literal: its quotes are not part of the text, and a doubled quote in it is one. An empty string describes nothing. A
    /// <c>'@Description</c> annotation is trivia, which no node of the tree holds: <see cref="DocStrings.GetMemberDescription"/> reads the attribute,
    /// else the annotation.
    /// </remarks>
    public static string? GetMemberDescription(this ModuleNode module, string memberName)
        => DescriptionOf(module.GetMemberAttribute(memberName, Tokens.VB_Description));

    /// <summary>
    /// The text of a module variable's <c>Attribute &lt;variable&gt;.VB_VarDescription</c> directive: what the variable holds, as the VBE's Object Browser
    /// shows it. <see langword="null"/> when the module declares none for that variable.
    /// </summary>
    /// <param name="module">The module that declares the variable.</param>
    /// <param name="variableName">The name of the variable, compared without regard to case.</param>
    /// <remarks>
    /// The directive is written at module level, after the variable's declaration, and not in a procedure's body as a member's attributes are. Its value is
    /// read as <see cref="GetMemberDescription(ModuleNode, string)"/> reads a member's. A <c>'@VariableDescription</c> annotation is trivia:
    /// <see cref="DocStrings.GetMemberDescription"/> reads the attribute, else the annotation.
    /// </remarks>
    public static string? GetVariableDescription(this ModuleNode module, string variableName)
        => module.Children.OfType<AttributeDirectiveNode>()
            .Where(attribute => string.Equals(attribute.Binding, variableName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(attribute.Name, Tokens.VB_VarDescription, StringComparison.OrdinalIgnoreCase))
            .Select(attribute => DescriptionOf(attribute.Value))
            .FirstOrDefault(text => text is not null);

    // the text of a description attribute's value, a string literal: null for one that is not a string, and for the empty string, which describes nothing.
    private static string? DescriptionOf(string? value)
        => value?.Trim() is { Length: >= 2 } literal && literal[0] == '"' && literal[^1] == '"'
            && VBStringValue.UnquoteLiteralToken(literal) is { Length: > 0 } text
            ? text
            : null;

    // the value of a member's own attribute, as it is written; the attribute is written in the member's body, a variable's VB_VarUserMemId at module level
    // (see GetMemberUserMemId). The first a module writes for that name.
    private static string? GetMemberAttribute(this ModuleNode module, string memberName, string attributeName)
        => MemberAttributesOf(module).TryGetValue((memberName, attributeName), out var value) ? value : null;

    // every member attribute of a module, by member and attribute name, gathered once for each module node: a symbol is made of each declaration of a
    // module, and asking each for its attributes by walking every member of the module is quadratic in their number - ten thousand declarations take
    // seconds. A node is immutable, so what is gathered of it stays true of it.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModuleNode, Dictionary<(string Member, string Attribute), string>> _memberAttributes = [];

    private static Dictionary<(string Member, string Attribute), string> MemberAttributesOf(ModuleNode module)
        => _memberAttributes.GetValue(module, static node =>
        {
            var attributes = new Dictionary<(string Member, string Attribute), string>(MemberAttributeComparer.Instance);
            foreach (var member in node.Children.OfType<MemberDeclarationNode>())
            {
                foreach (var attribute in member.Children.OfType<AttributeDirectiveNode>())
                {
                    if (attribute.Binding is { } binding && string.Equals(binding, member.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        _ = attributes.TryAdd((binding, attribute.Name), attribute.Value);
                    }
                }
            }

            foreach (var attribute in node.Children.OfType<AttributeDirectiveNode>())
            {
                if (attribute.Binding is { } binding && string.Equals(attribute.Name, Tokens.VB_VarUserMemId, StringComparison.OrdinalIgnoreCase))
                {
                    _ = attributes.TryAdd((binding, attribute.Name), attribute.Value);
                }
            }

            return attributes;
        });

    // member and attribute names are compared as VBA compares names: without regard to case.
    private sealed class MemberAttributeComparer : IEqualityComparer<(string Member, string Attribute)>
    {
        public static readonly MemberAttributeComparer Instance = new();

        public bool Equals((string Member, string Attribute) x, (string Member, string Attribute) y)
            => string.Equals(x.Member, y.Member, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Attribute, y.Attribute, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Member, string Attribute) obj)
            => HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Member), StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Attribute));
    }

    /// <summary>
    /// The name of the type a declaration of the module is written with: the one its <c>As</c> clause names, else that of its type-declaration character
    /// (<strong>MS-VBAL §3.3.5.3</strong>), else that of the <c>Def&lt;Type&gt;</c> directive that covers its name (<strong>MS-VBAL §5.2.2</strong>).
    /// </summary>
    /// <remarks>
    /// It is for code that has a parse and no resolved symbols. Where a symbol is at hand, its resolved type is the declared type.
    /// <para>
    /// The name of a clause is as it is written, without its qualifier (<see cref="AsTypeExpressionNode.QualifierName"/>): <c>String</c> for
    /// <c>As VBA.String</c>. An array gives the type of its elements, and a fixed-length string gives <c>String</c>. For a parameter,
    /// <see cref="GetDeclaredTypeName"/> keeps the qualifier, marks an array and gives <c>Variant</c> rather than <see langword="null"/>.
    /// </para>
    /// <para>
    /// A name used without a declaration has the same implicit type as one declared without a clause: it is asked for with the type-declaration character of
    /// its use. It does not answer for a constant declared without a type, which has the type of its value whatever the directives say
    /// (<strong>MS-VBAL §5.2.3.2</strong>).
    /// </para>
    /// </remarks>
    /// <param name="module">The module the name is written in.</param>
    /// <param name="name">The declared name, without its type-declaration character.</param>
    /// <param name="typeHint">The type-declaration character the name is written with, or <see langword="null"/> when it is written with none.</param>
    /// <param name="clause">The <c>As</c> clause of the declaration, or <see langword="null"/> when it has none.</param>
    /// <returns>
    /// The name of the type; <see langword="null"/> when nothing in the module says one, which makes a <c>Variant</c> of a variable, a parameter or a
    /// function's result (<strong>MS-VBAL §5.2.3.1.5</strong>).
    /// </returns>
    public static string? GetWrittenTypeName(this ModuleNode module, string name, string? typeHint, AsTypeExpressionNode? clause = null)
        => clause?.TypeName
            ?? (typeHint is not null && IntrinsicVBTypes.TryResolveTypeHint(typeHint, out var hinted) ? hinted.Name : null)
            ?? TypeDefDirectiveNode.Covering(module.Children.OfType<TypeDefDirectiveNode>(), name)?.TypeName;

    /// <summary>
    /// The name of a parameter's declared type (<strong>MS-VBAL §5.3.1.5</strong>): the one its <c>As</c> clause names, else that of its type-declaration
    /// character (<strong>MS-VBAL §3.3.5.3</strong>), else that of the <c>Def&lt;Type&gt;</c> directive that covers its name
    /// (<strong>MS-VBAL §5.2.2</strong>), else <c>Variant</c> (<strong>MS-VBAL §5.2.3.1.5</strong>).
    /// </summary>
    /// <remarks>
    /// It is for code that has a parse and no resolved symbols. Compare the name without regard to case. For a name without <c>()</c>,
    /// <see cref="IntrinsicVBTypes.IsIntrinsic(string)"/> says whether it is an intrinsic type, <c>Object</c> among them. A parameter of a <c>Declare</c>
    /// can be written <c>As Any</c>, which names no type. Whether any other name is a class, an <c>Enum</c> or a user-defined type, only a resolved symbol
    /// says. <c>ByVal</c>, <c>ByRef</c> and <c>Optional</c> don't change the answer.
    /// </remarks>
    /// <param name="module">The module the parameter is written in.</param>
    /// <param name="parameter">The parameter.</param>
    /// <returns>
    /// The name of the type, followed by <c>()</c> for an array; a <c>ParamArray</c> gives <c>Variant()</c>. A name from an <c>As</c> clause is as the
    /// clause writes it, with its qualifier. Never <see langword="null"/>.
    /// </returns>
    public static string GetDeclaredTypeName(this ModuleNode module, ParameterDeclarationNode parameter)
    {
        if (parameter.IsParamArray)
        {
            return $"{VBTypeNames.VBVariant}()";
        }

        var clause = parameter.Children.OfType<AsTypeExpressionNode>().FirstOrDefault();
        var name = module.GetWrittenTypeName(parameter.Name, parameter.TypeHint, clause) ?? VBTypeNames.VBVariant;
        var qualified = clause?.QualifierName is { } qualifier ? $"{qualifier}.{name}" : name;
        return parameter.IsArray ? $"{qualified}()" : qualified;
    }

    /// <summary>
    /// Whether the module itself declares an <c>Enum</c> (<strong>MS-VBAL §5.2.3.4</strong>) or a user-defined type
    /// (<strong>MS-VBAL §5.2.3.3</strong>) of that name.
    /// </summary>
    /// <remarks>
    /// It is for code that has a parse and no resolved symbols. A <see langword="true"/> answer means that the name, written alone as a type in the module,
    /// is the module's own type and not a class or a type declared elsewhere. The name of a class module is not one of its declarations: ask
    /// <see cref="GetDeclaredName"/>. A type declared only in a branch of an <c>#If</c> block that is not compiled counts too, unless that
    /// branch was taken out of the tree.
    /// </remarks>
    /// <param name="module">The module.</param>
    /// <param name="name">The name of the type, without a qualifier, compared without regard to case.</param>
    public static bool DeclaresType(this ModuleNode module, string name)
        => module.Children.OfType<MemberDeclarationNode>().Any(member => member.MemberKind is MemberKind.Enum or MemberKind.UserDefinedType
            && string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The interface names named by this module's own <c>Implements</c> directives
    /// (<strong>MS-VBAL §5.2.4.2</strong>), exactly as written: unresolved, in source order. The name is a
    /// <c>defined-type-expression</c>, so a qualified one (<c>Implements Lib.IFoo</c>) keeps its qualifier and yields <c>Lib.IFoo</c>:
    /// <see cref="VBProjectSymbol.ResolveWrittenType"/> binds it the way it binds <c>As Lib.IFoo</c>. A half-typed
    /// <c>Implements</c> with no name at all is skipped, and so is one that is <see cref="DirectiveNode.IsExcluded"/> (<strong>MS-VBAL §3.4</strong>).
    /// </summary>
    /// <param name="module">The module whose directives are read.</param>
    public static ImmutableArray<string> GetImplementedInterfaceNames(this ModuleNode module)
        => [.. ImplementsDirectivesOf(module).Select(directive => directive.Name)];

    /// <summary>
    /// Where each of <see cref="GetImplementedInterfaceNames"/> is written: the file and the range of its <c>Implements</c> directive,
    /// one for each name and in the same order. Each location's file is the one its directive is written in. A directive that is
    /// <see cref="DirectiveNode.IsExcluded"/> has neither a name nor a location here (<strong>MS-VBAL §3.4</strong>).
    /// </summary>
    /// <param name="module">The module whose directives are read.</param>
    public static ImmutableArray<SourceLocation> GetImplementedInterfaceLocations(this ModuleNode module)
        => [.. ImplementsDirectivesOf(module).Select(directive => directive.Location)];

    /// <summary>
    /// The names of this module's <c>Implements</c> directives (<strong>MS-VBAL §5.2.4.2</strong>) that are <see cref="DirectiveNode.IsExcluded"/>, as
    /// <see cref="GetImplementedInterfaceNames"/> gives those of the others: exactly as written, unresolved, in source order. A name that a directive that is
    /// part of the module also writes, compared without regard to case, is not among them.
    /// </summary>
    /// <remarks>
    /// An excluded line is not part of the module (<strong>MS-VBAL §3.4</strong>): these name no interface that the class implements when it runs or is
    /// checked. They are for whoever reads the module as it is written, with every branch of it, such as a rename or a navigation.
    /// </remarks>
    /// <param name="module">The module whose directives are read.</param>
    public static ImmutableArray<string> GetExcludedImplementedInterfaceNames(this ModuleNode module)
        => [.. ExcludedImplementsDirectivesOf(module).Select(directive => directive.Name)];

    /// <summary>
    /// Where each of <see cref="GetExcludedImplementedInterfaceNames"/> is written: the file and the range of its <c>Implements</c> directive, one for each
    /// name and in the same order.
    /// </summary>
    /// <param name="module">The module whose directives are read.</param>
    public static ImmutableArray<SourceLocation> GetExcludedImplementedInterfaceLocations(this ModuleNode module)
        => [.. ExcludedImplementsDirectivesOf(module).Select(directive => directive.Location)];

    private static IEnumerable<(string Name, SourceLocation Location)> ExcludedImplementsDirectivesOf(ModuleNode module)
    {
        var live = ImplementsDirectivesOf(module).Select(directive => directive.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return ImplementsDirectivesOf(module, excluded: true).Where(directive => !live.Contains(directive.Name));
    }

    private static IEnumerable<(string Name, SourceLocation Location)> ImplementsDirectivesOf(ModuleNode module, bool excluded = false)
    {
        foreach (var directive in module.Children.OfType<ImplementsDirectiveNode>().Where(directive => directive.IsExcluded == excluded))
        {
            if (WrittenNameOf(directive.NameExpression) is { } name)
            {
                yield return (name, directive.SourceLocation);
            }
        }
    }

    // the name as written, qualifier included: Lib.IFoo.
    private static string? WrittenNameOf(SyntaxNode? expression) => expression switch
    {
        SimpleNameExpressionNode simple => simple.IdentifierName,
        MemberAccessExpressionNode { Owner: { } owner, Member: { } member }
            => WrittenNameOf(owner) is { } qualifier ? $"{qualifier}.{member.IdentifierName}" : null,
        _ => null,
    };

    // AttributeDirectiveNode.Value is the raw parse-tree text; a VB_Name value is a string literal.
    private static string? Unquote(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
        {
            return VBStringValue.UnquoteLiteralToken(trimmed);
        }

        return trimmed.Length == 0 ? null : trimmed;
    }
}
