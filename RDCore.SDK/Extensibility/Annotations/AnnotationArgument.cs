using RDCore.SDK.Extensibility.Diagnostics;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Errors;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Operators;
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
/// <see cref="AnnotationArgumentKind.Literal"/>; <see cref="ErrorNumber"/> for <see cref="AnnotationArgumentKind.ErrorNumber"/>. An accessor throws when the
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
    /// (<see cref="AnnotationArgumentMismatchKind.Superfluous"/>).
    /// </summary>
    public AnnotationParameter? Parameter { get; }

    /// <summary>
    /// Whether the argument is written as its parameter takes it (<see cref="AnnotationParameter.Takes"/>); <see langword="false"/> for a superfluous one,
    /// and for one left out (<see cref="IsLeftOut"/>).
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
    /// <c>13</c>, <c>VBR00013</c>, <c>vbObjectError + 513</c>, a constant of the project.</description>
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
    /// The number of the error an argument of a parameter that takes <see cref="AnnotationArgumentKind.ErrorNumber"/> names: the digits of a run-time
    /// error's code (<c>VBR00013</c> is 13, in any case), a whole numeric literal, <c>vbObjectError</c> (<see cref="VBApplicationErrorInfo.VbObjectError"/>),
    /// and a sum, a difference, a negation or parentheses of those.
    /// </summary>
    /// <value>
    /// The number; <see langword="null"/> when the expression names something only the project knows (a constant of its own, a code of another prefix), uses
    /// another operator, overflows the type of an operation (<c>-&amp;H8000</c>, <c>32767 + 1</c>: <strong>MS-VBAL §5.6.9.3</strong>), or is not a whole
    /// number in the range of a <c>Long</c>: the consumer evaluates it, or reports it, as it sees fit.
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

    private static bool TryErrorNumber(SyntaxNode node, out int? number)
    {
        number = null;
        if (!IsConstantExpression(node))
        {
            return false;
        }

        number = NumberOf((ExpressionNode)node) is { Value: var value } && value == Math.Floor(value) && value is >= int.MinValue and <= int.MaxValue
            ? (int)value
            : null;
        return true;
    }

    // the width of a number's type, which says where its arithmetic overflows: an operation is of its wider operand's type (MS-VBAL 5.6.9.3), and an
    // Integer or a Long result out of its type's range is an overflow (error 6), whose number is none.
    private enum Width
    {
        Integer,
        Long,
        Wider,
    }

    // the shape of a constant expression of numbers (MS-VBAL 5.6.16.1): numeric literals and names, with operators and parentheses.
    private static bool IsConstantExpression(SyntaxNode node) => node switch
    {
        LiteralExpressionNode { StaticValue: VBNumericTypedValue } or SimpleNameExpressionNode => true,
        VBUnaryOperatorExpressionNode unary => IsConstantExpression(unary.Operand),
        VBBinaryOperatorExpressionNode binary => IsConstantExpression(binary.Left) && IsConstantExpression(binary.Right),
        _ => false,
    };

    private static (double Value, Width Width)? NumberOf(ExpressionNode expression) => expression switch
    {
        LiteralExpressionNode { StaticValue: VBIntegerValue integer } => (integer.Value, Width.Integer),
        LiteralExpressionNode { StaticValue: VBLongValue @long } => (@long.Value, Width.Long),
        LiteralExpressionNode { StaticValue: VBNumericTypedValue number } => (number.AsDouble, Width.Wider),
        SimpleNameExpressionNode { IdentifierName: var name } when string.Equals(name, "vbObjectError", StringComparison.OrdinalIgnoreCase)
            => (VBApplicationErrorInfo.VbObjectError, Width.Long),
        SimpleNameExpressionNode { IdentifierName: var name } when RDCoreDiagnosticCode.TryParse(name.ToUpperInvariant(), out var code)
            && code.Prefix == RDCoreDiagnosticCode.RuntimePrefix => (code.Number, Width.Long),
        VBUnaryOperatorExpressionNode { Token: Model.Tokens.NegationOp or OperatorSymbolNames.UnaryArithmeticNegationOp } negation
            => NumberOf(negation.Operand) is { } operand ? InRange(-operand.Value, operand.Width) : null,
        VBUnaryOperatorExpressionNode { Token: OperatorSymbolNames.UnaryArithmeticPrecedenceOp or OperatorSymbolNames.UnaryLetCoerceOp } parentheses
            => NumberOf(parentheses.Operand),
        VBBinaryOperatorExpressionNode { Token: Model.Tokens.AdditionOp or OperatorSymbolNames.BinaryArithmeticAdditionOp } sum
            => NumberOf(sum.Left) is { } left && NumberOf(sum.Right) is { } right ? InRange(left.Value + right.Value, Max(left.Width, right.Width)) : null,
        VBBinaryOperatorExpressionNode { Token: Model.Tokens.SubtractionOp or OperatorSymbolNames.BinaryArithmeticSubtractionOp } difference
            => NumberOf(difference.Left) is { } left && NumberOf(difference.Right) is { } right
                ? InRange(left.Value - right.Value, Max(left.Width, right.Width))
                : null,
        _ => null,
    };

    private static Width Max(Width left, Width right) => left > right ? left : right;

    private static (double Value, Width Width)? InRange(double value, Width width) => width switch
    {
        Width.Integer when value is < short.MinValue or > short.MaxValue => null,
        Width.Long when value is < int.MinValue or > int.MaxValue => null,
        _ => (value, width),
    };
}
