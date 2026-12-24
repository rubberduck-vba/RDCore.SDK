using RDCore.SDK.Extensibility.Diagnostics;
using RDCore.SDK.Model;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Intrinsic;

namespace RDCore.SDK.Extensibility.Annotations;

/// <summary>
/// An argument of an annotation, as its declaration reads it (<see cref="BoundAnnotation.Arguments"/>): the parameter it is passed to, whether it is written
/// as that parameter takes it (<see cref="AnnotationParameter.Takes"/>), and its value read by that kind.
/// </summary>
/// <remarks>
/// Each kind is read by one accessor: <see cref="Text"/> for <see cref="AnnotationArgumentKind.Text"/>, <see cref="AnnotationArgumentKind.Identifier"/>
/// and <see cref="AnnotationArgumentKind.DiagnosticCode"/>; <see cref="Value"/> for <see cref="AnnotationArgumentKind.Number"/> and
/// <see cref="AnnotationArgumentKind.Literal"/>; <see cref="ErrorNumber"/> for <see cref="AnnotationArgumentKind.ErrorNumber"/>. No accessor reads an
/// <see cref="AnnotationArgumentKind.Expression"/>, which the consumer evaluates from <see cref="Node"/>. An accessor throws when the
/// argument is not written as its parameter takes it (<see cref="MatchesKind"/>), or its parameter takes another kind: an argument of the wrong kind is never
/// read as a value, and its mismatch is in <see cref="BoundAnnotation.Mismatches"/>.
/// </remarks>
public sealed class AnnotationArgument
{
    private readonly string? _text;
    private readonly VBTypedValue? _value;
    private readonly int? _errorNumber;

    internal AnnotationArgument(int index, SyntaxNode node, AnnotationParameter? parameter)
    {
        Index = index;
        Node = node;
        Parameter = parameter;
        MatchesKind = parameter?.Takes switch
        {
            AnnotationArgumentKind.Text or AnnotationArgumentKind.Identifier or AnnotationArgumentKind.DiagnosticCode => TryText(node, out _text),
            AnnotationArgumentKind.Number => TryNumber(node, out _value),
            AnnotationArgumentKind.Literal => TryLiteral(node, out _value),
            AnnotationArgumentKind.ErrorNumber => TryErrorNumber(node, out _errorNumber),
            AnnotationArgumentKind.Expression => IsConstantExpression(node, ofNumbers: false),
            _ => false,
        };
    }

    /// <summary>
    /// The zero-based position of the argument in the annotation's argument list.
    /// </summary>
    public int Index { get; }

    /// <summary>
    /// The argument as the parser reads it: an expression node, the gap of an argument left out (<see cref="IsLeftOut"/>), or the trivia of an expression
    /// it could not build.
    /// </summary>
    public SyntaxNode Node { get; }

    /// <summary>
    /// Whether the argument is left out before a written one: the gap of <c>'@TestCase 1, , 3</c>, a <see cref="MissingArgumentNode"/>. It has no value,
    /// is of no kind (<see cref="MatchesKind"/>), and is a missing argument where a required parameter that does not repeat is
    /// (<see cref="AnnotationArgumentMismatchKind.Missing"/>).
    /// </summary>
    public bool IsLeftOut => Node is MissingArgumentNode;

    /// <summary>
    /// Where the argument is written in its document.
    /// </summary>
    public SourceRange Range => Node.SourceLocation.Range;

    /// <summary>
    /// The parameter the argument is passed to: the one at its position, or the last one when it repeats (<see cref="AnnotationParameter.Repeats"/>);
    /// <see langword="null"/> for an argument after the last parameter that does not repeat, which is superfluous
    /// (<see cref="AnnotationArgumentMismatchKind.Superfluous"/>), or leftover text (<see cref="AnnotationArgumentMismatchKind.LeftoverText"/>).
    /// </summary>
    public AnnotationParameter? Parameter { get; }

    /// <summary>
    /// Whether the argument is written as its parameter takes it (<see cref="AnnotationParameter.Takes"/>); <see langword="false"/> for one that no
    /// parameter takes (<see cref="Parameter"/> is <see langword="null"/>), and for one left out (<see cref="IsLeftOut"/>).
    /// </summary>
    /// <remarks>
    /// <list type="table">
    /// <listheader><term>The parameter takes</term><description>The argument is written as</description></listheader>
    /// <item>
    /// <term><see cref="AnnotationArgumentKind.Text"/>, <see cref="AnnotationArgumentKind.Identifier"/>,
    /// <see cref="AnnotationArgumentKind.DiagnosticCode"/></term>
    /// <description>a string literal or a name, which are the same argument: <c>'@HttpGet orders</c> is <c>'@HttpGet("orders")</c>, and
    /// <c>'@Ignore RDC00315</c> is <c>'@Ignore "RDC00315"</c>. Which diagnostic a code names is for the consumer to resolve.</description>
    /// </item>
    /// <item>
    /// <term><see cref="AnnotationArgumentKind.Number"/></term>
    /// <description>a numeric literal, negative ones included (<strong>MS-VBAL §3.3.2</strong>): <c>42</c>, <c>-4</c>, <c>&amp;HFF</c>.</description>
    /// </item>
    /// <item>
    /// <term><see cref="AnnotationArgumentKind.Literal"/></term>
    /// <description>any literal (<strong>MS-VBAL §3.3</strong>), negative numbers included: <c>-4</c>, <c>"text"</c>, <c>True</c>,
    /// <c>#2026-01-01#</c>, <c>Nothing</c>.</description>
    /// </item>
    /// <item>
    /// <term><see cref="AnnotationArgumentKind.ErrorNumber"/></term>
    /// <description>a constant expression (<strong>MS-VBAL §5.6.16.1</strong>) of numeric literals and names, with operators and parentheses:
    /// <c>13</c>, <c>VBR00013</c>, <c>vbObjectError + 513</c>, a constant of the project. A string literal whose whole text is a name is the same argument as
    /// that name (<c>"VBR00013"</c>, <c>"MY_ERROR"</c>); any other string literal (<c>"13"</c>, <c>""</c>, <c>"vbObjectError + 513"</c>) is not of this
    /// kind, and neither is one inside an expression.</description>
    /// </item>
    /// <item>
    /// <term><see cref="AnnotationArgumentKind.Expression"/></term>
    /// <description>a constant expression (<strong>MS-VBAL §5.6.16.1</strong>) of any literals and names, with operators and parentheses: <c>2 * 3</c>,
    /// <c>"a" &amp; "b"</c>, <c>-4</c>, <c>#2026-01-01#</c>, <c>Nothing</c>, a constant of the project. Whether each name is a constant is for the consumer
    /// that evaluates it.</description>
    /// </item>
    /// </list>
    /// </remarks>
    public bool MatchesKind { get; }

    /// <summary>
    /// The text of an argument of a parameter that takes <see cref="AnnotationArgumentKind.Text"/>, <see cref="AnnotationArgumentKind.Identifier"/> or
    /// <see cref="AnnotationArgumentKind.DiagnosticCode"/>: the string a string literal writes, or a name, without its brackets or its type-declaration
    /// character.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The argument does not match its parameter's kind (<see cref="MatchesKind"/>), is superfluous, or its parameter takes another kind.
    /// </exception>
    public string Text => MatchesKind && _text is { } text ? text : throw NotOfKind(nameof(Text));

    /// <summary>
    /// The value of an argument of a parameter that takes <see cref="AnnotationArgumentKind.Number"/> or <see cref="AnnotationArgumentKind.Literal"/>: the
    /// literal's value, of its own type, negative when it is written with a minus sign.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The argument does not match its parameter's kind (<see cref="MatchesKind"/>), is superfluous, or its parameter takes another kind.
    /// </exception>
    public VBTypedValue Value => MatchesKind && _value is { } value ? value : throw NotOfKind(nameof(Value));

    /// <summary>
    /// The number of the error an argument of a parameter that takes <see cref="AnnotationArgumentKind.ErrorNumber"/> writes as a number: a run-time
    /// error's code, whose digits are its number (<c>VBR00013</c> is 13, in any case), written as a name or as a string literal (<c>"VBR00013"</c>), or one
    /// whole numeric literal in the range of a <c>Long</c>, with its sign (<c>13</c>, <c>-1</c>, <c>&amp;H8000&amp;</c>).
    /// </summary>
    /// <value>
    /// The number; <see langword="null"/> for any other constant expression (<c>vbObjectError + 513</c>, <c>(13)</c>, a constant of the project), which is
    /// still of its kind (<see cref="MatchesKind"/>), and for a literal that is not a whole number in the range of a <c>Long</c>. The value of a constant
    /// expression is the language's to evaluate (<strong>MS-VBAL §5.6.16.1</strong>), in the scope of the annotated module: the consumer has it evaluated
    /// from the expression (<see cref="Node"/>), which can be a string literal whose text is the name to evaluate (<c>"MY_ERROR"</c>).
    /// </value>
    /// <exception cref="InvalidOperationException">
    /// The argument does not match its parameter's kind (<see cref="MatchesKind"/>), is superfluous, or its parameter takes another kind.
    /// </exception>
    public int? ErrorNumber => MatchesKind && Parameter?.Takes is AnnotationArgumentKind.ErrorNumber ? _errorNumber : throw NotOfKind(nameof(ErrorNumber));

    private InvalidOperationException NotOfKind(string accessor) => new(Parameter is null
        ? $"Argument {Index} of the annotation is superfluous: no parameter takes it, so it has no {accessor}."
        : IsLeftOut
            ? $"Argument {Index} of the annotation is left out, so it has no {accessor}."
        : MatchesKind
            ? $"Parameter '{Parameter.Name}' takes {Parameter.Takes}, which {accessor} does not read."
            : $"Argument {Index} of the annotation is not written as parameter '{Parameter.Name}' takes it ({Parameter.Takes}), so it has no {accessor}.");

    // a name and a string literal are one argument written two ways: '@HttpGet orders is '@HttpGet("orders").
    private static bool TryText(SyntaxNode node, out string? text)
    {
        text = node switch
        {
            LiteralExpressionNode { StaticValue: VBStringValue value } => value.Value,
            SimpleNameExpressionNode name => name.IdentifierName,
            _ => null,
        };
        return text is not null;
    }

    // the parser folds the minus sign of a negative numeric literal into the literal (-4 is the literal -4), so a negative number is a literal too.
    private static bool TryNumber(SyntaxNode node, out VBTypedValue? value)
    {
        value = node is LiteralExpressionNode { StaticValue: VBNumericTypedValue number } ? number : null;
        return value is not null;
    }

    // a literal whose value the parser could not read (an overflowing number) is not a value.
    private static bool TryLiteral(SyntaxNode node, out VBTypedValue? value)
    {
        value = node is LiteralExpressionNode { StaticValue: not VBUnknownValue and var literal } ? literal : null;
        return value is not null;
    }

    // the shape of a constant expression is checked here; its value is the language's to evaluate (MS-VBAL 5.6.16.1), so the number is read only where it
    // is written as one: a numeric literal, or a run-time error's code. A string literal that writes a name is that name, as for a text.
    private static bool TryErrorNumber(SyntaxNode node, out int? number)
    {
        var name = TryText(node, out var text) && VBIdentifier.IsIdentifier(text!) ? text : null;
        number = node switch
        {
            LiteralExpressionNode { StaticValue: VBNumericTypedValue literal }
                when literal.AsDouble == Math.Floor(literal.AsDouble) && literal.AsDouble is >= int.MinValue and <= int.MaxValue => (int)literal.AsDouble,
            _ when name is not null && RDCoreDiagnosticCode.TryParse(name.ToUpperInvariant(), out var code)
                && code.Prefix == RDCoreDiagnosticCode.RuntimePrefix => code.Number,
            _ => null,
        };
        return name is not null || IsConstantExpression(node, ofNumbers: true);
    }

    // the shape of a constant expression (MS-VBAL 5.6.16.1): literals and names, with operators and parentheses. The literals of an error number are
    // numbers; those of an expression of any value are the ones a Literal parameter takes.
    private static bool IsConstantExpression(SyntaxNode node, bool ofNumbers) => node switch
    {
        LiteralExpressionNode literal => ofNumbers ? literal.StaticValue is VBNumericTypedValue : TryLiteral(literal, out _),
        SimpleNameExpressionNode => true,
        VBUnaryOperatorExpressionNode unary => IsConstantExpression(unary.Operand, ofNumbers),
        VBBinaryOperatorExpressionNode binary => IsConstantExpression(binary.Left, ofNumbers) && IsConstantExpression(binary.Right, ofNumbers),
        _ => false,
    };
}
