using RDCore.SDK.Extensibility.Annotations;
using RDCore.SDK.Model;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Operators;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Intrinsic;

namespace RDCore.SDK.Tests.Extensibility.Annotations;

/// <summary>
/// An annotation of the code read against its declaration (<see cref="AnnotationDeclaration.Bind"/>, <see cref="AnnotationCatalogue.Bind"/>): each argument
/// read by the kind its parameter takes, and every missing, superfluous or wrong-kind argument reported where it is written. The annotations are built as
/// the parser builds them: each argument an expression node of its own, on the annotation's line, a negative number folded into its literal.
/// </summary>
[TestClass]
public sealed class BoundAnnotationTests
{
    private static readonly Uri File = new("file:///c:/ws/Module1.bas");
    private static int _next;

    private static SyntaxNodeId Id() => new(File.ToString(), [Interlocked.Increment(ref _next)]);

    // the n-th argument of the line is written at columns 10n to 10n + 8, so that each one's range is its own.
    private static SourceLocation At(int column, int length = 8) => new() { Uri = File, Range = new SourceRange(3, column, 3, column + length) };

    private static SourceRange RangeOf(int argument) => new(3, 10 * (argument + 1), 3, 10 * (argument + 1) + 8);

    private static AnnotationTriviaNode Annotation(string name, params Func<SourceLocation, ExpressionNode>[] arguments)
        => new(Id(), At(0, 10 * (arguments.Length + 1)), name, [.. arguments.Select((argument, index) => (SyntaxNode)argument(At(10 * (index + 1))))]);

    private static Func<SourceLocation, ExpressionNode> Str(string value) => at => new LiteralExpressionNode(Id(), at, new VBStringValue(value));

    private static Func<SourceLocation, ExpressionNode> Lit(VBTypedValue value) => at => new LiteralExpressionNode(Id(), at, value);

    private static Func<SourceLocation, ExpressionNode> Name(string name) => at => new SimpleNameExpressionNode(Id(), at, name);

    private static Func<SourceLocation, ExpressionNode> Member(string owner, string member)
        => at => new MemberAccessExpressionNode(Id(), at, new SimpleNameExpressionNode(Id(), at, owner), new SimpleNameExpressionNode(Id(), at, member));

    private static Func<SourceLocation, ExpressionNode> Binary(
        string token, Func<SourceLocation, ExpressionNode> left, Func<SourceLocation, ExpressionNode> right)
        => at => new VBBinaryOperatorExpressionNode(token, Id(), at, [left(at), right(at)]);

    private static Func<SourceLocation, ExpressionNode> Unary(string token, Func<SourceLocation, ExpressionNode> operand)
        => at => new VBUnaryOperatorExpressionNode(token, Id(), at, [operand(at)]);

    private static AnnotationParameter Required(string name, AnnotationArgumentKind takes) => new() { Name = name, Takes = takes };

    private static AnnotationParameter Optional(string name, AnnotationArgumentKind takes) => new() { Name = name, Takes = takes, IsOptional = true };

    private static AnnotationDeclaration Declared(string name, params AnnotationParameter[] parameters)
        => new() { Name = name, Targets = AnnotationTargets.Member, Parameters = parameters };

    // RDWeb's '@Authorize: one optional policy, a string.
    private static readonly AnnotationDeclaration Authorize = Declared("Authorize", Optional("Policy", AnnotationArgumentKind.Text));

    // the core extension's '@MemberAttribute: a name, then one or more literals.
    private static readonly AnnotationDeclaration MemberAttribute = Declared("MemberAttribute",
        Required("Attribute", AnnotationArgumentKind.Identifier), Required("Values", AnnotationArgumentKind.Literal) with { Repeats = true });

    [TestMethod]
    [DataRow(AnnotationArgumentKind.Text, true, DisplayName = "Text: '@Annotation(\"orders\")")]
    [DataRow(AnnotationArgumentKind.Text, false, DisplayName = "Text: '@Annotation orders")]
    [DataRow(AnnotationArgumentKind.Identifier, true, DisplayName = "Identifier: '@Annotation(\"orders\")")]
    [DataRow(AnnotationArgumentKind.Identifier, false, DisplayName = "Identifier: '@Annotation orders")]
    [DataRow(AnnotationArgumentKind.DiagnosticCode, true, DisplayName = "DiagnosticCode: '@Annotation(\"orders\")")]
    [DataRow(AnnotationArgumentKind.DiagnosticCode, false, DisplayName = "DiagnosticCode: '@Annotation orders")]
    public void ANameAndAStringThatWritesIt_AreTheSameTextArgument(AnnotationArgumentKind takes, bool asString)
    {
        var declared = Declared("Annotation", Required("Value", takes));

        var bound = declared.Bind(Annotation("Annotation", asString ? Str("orders") : Name("orders")));

        Assert.IsTrue(bound.IsValid);
        Assert.IsEmpty(bound.Mismatches);
        Assert.AreEqual("orders", bound.ArgumentOf("Value")!.Text);
    }

    [TestMethod]
    public void ARepeatedLiteralParameter_TakesEveryArgumentAfterIt()
    {
        var bound = MemberAttribute.Bind(Annotation("MemberAttribute", Name("VB_UserMemId"), Lit(new VBIntegerValue(-4)), Lit(VBBooleanValue.True)));

        Assert.IsTrue(bound.IsValid);
        Assert.AreEqual("VB_UserMemId", bound.ArgumentOf("Attribute")!.Text);
        CollectionAssert.AreEqual(new VBTypedValue[] { new VBIntegerValue(-4), VBBooleanValue.True },
            bound.ArgumentsOf("Values").Select(argument => argument.Value).ToArray());
    }

    [TestMethod]
    public void ANumberArgument_IsTheLiteralsValue_OfItsOwnType()
    {
        var weight = Declared("Weight", Required("Value", AnnotationArgumentKind.Number));

        var bound = weight.Bind(Annotation("Weight", Lit(new VBDoubleValue(-1.5))));

        Assert.AreEqual(new VBDoubleValue(-1.5), bound.ArgumentOf("Value")!.Value);
    }

    [TestMethod]
    [DataRow("13", 13, DisplayName = "a number")]
    [DataRow("-1", -1, DisplayName = "a negative number (the parser folds its sign into the literal)")]
    [DataRow("&H8000&", 32768, DisplayName = "a Long literal")]
    [DataRow("13#", 13, DisplayName = "a whole Double literal")]
    [DataRow("VBR00013", 13, DisplayName = "a run-time error's code")]
    [DataRow("vbr00013", 13, DisplayName = "a run-time error's code, in another case")]
    [DataRow("vbObjectError + 513", null, DisplayName = "a constant expression: the language's to evaluate")]
    [DataRow("(13)", null, DisplayName = "a literal in parentheses: the language's to evaluate")]
    [DataRow("MY_ERROR", null, DisplayName = "a constant of the project: the language's to evaluate")]
    [DataRow("RDC01001", null, DisplayName = "a code of another prefix: a name the language resolves")]
    [DataRow("13.5", null, DisplayName = "a number that is not whole")]
    [DataRow("3000000000#", null, DisplayName = "a number past a Long")]
    [DataRow("\"VBR00005\"", 5, DisplayName = "a run-time error's code, in quotes")]
    [DataRow("\"vbr00005\"", 5, DisplayName = "a run-time error's code, in quotes and another case")]
    [DataRow("\"MY_ERROR\"", null, DisplayName = "a constant of the project, in quotes")]
    [DataRow("\"RDC01001\"", null, DisplayName = "a code of another prefix, in quotes")]
    public void AnErrorNumberArgument_IsAConstantExpression_WhoseNumberIsReadOnlyWhereItIsWrittenAsOne(string written, int? expected)
    {
        Func<SourceLocation, ExpressionNode> argument = written switch
        {
            "13" => Lit(new VBIntegerValue(13)),
            "-1" => Lit(new VBIntegerValue(-1)),
            "&H8000&" => Lit(new VBLongValue(32768)),
            "13#" => Lit(new VBDoubleValue(13)),
            "vbObjectError + 513" => Binary(Tokens.AdditionOp, Name("vbObjectError"), Lit(new VBIntegerValue(513))),
            "(13)" => Unary(OperatorSymbolNames.UnaryLetCoerceOp, Lit(new VBIntegerValue(13))),
            "13.5" => Lit(new VBDoubleValue(13.5)),
            "3000000000#" => Lit(new VBDoubleValue(3e9)),
            ['"', .. var quoted, '"'] => Str(quoted),
            _ => Name(written),
        };

        var bound = Declared("ExpectedError", Required("Error", AnnotationArgumentKind.ErrorNumber)).Bind(Annotation("ExpectedError", argument));

        Assert.IsTrue(bound.IsValid, "a constant expression is of its kind, whether or not the SDK reads its number");
        Assert.AreEqual(expected, bound.ArgumentOf("Error")!.ErrorNumber);
    }

    [TestMethod]
    [DataRow(AnnotationArgumentKind.Text, "number", DisplayName = "Text: a number ('@Authorize 42)")]
    [DataRow(AnnotationArgumentKind.Text, "sum of a string", DisplayName = "Text: an expression")]
    [DataRow(AnnotationArgumentKind.Identifier, "member", DisplayName = "Identifier: a member access")]
    [DataRow(AnnotationArgumentKind.DiagnosticCode, "number", DisplayName = "DiagnosticCode: a number")]
    [DataRow(AnnotationArgumentKind.Number, "string", DisplayName = "Number: a string")]
    [DataRow(AnnotationArgumentKind.Number, "boolean", DisplayName = "Number: True")]
    [DataRow(AnnotationArgumentKind.Number, "name", DisplayName = "Number: a name")]
    [DataRow(AnnotationArgumentKind.Literal, "name", DisplayName = "Literal: a name")]
    [DataRow(AnnotationArgumentKind.Literal, "unknown", DisplayName = "Literal: a literal the parser could not read")]
    [DataRow(AnnotationArgumentKind.ErrorNumber, "string", DisplayName = "ErrorNumber: a string that writes a number")]
    [DataRow(AnnotationArgumentKind.ErrorNumber, "empty string", DisplayName = "ErrorNumber: an empty string")]
    [DataRow(AnnotationArgumentKind.ErrorNumber, "string of a sum", DisplayName = "ErrorNumber: a string that writes a sum")]
    [DataRow(AnnotationArgumentKind.ErrorNumber, "member", DisplayName = "ErrorNumber: a member access")]
    [DataRow(AnnotationArgumentKind.ErrorNumber, "sum of a string", DisplayName = "ErrorNumber: a sum with a string")]
    public void AnArgumentOfTheWrongKind_IsReportedAtItsRange_AndNeverReadAsAValue(AnnotationArgumentKind takes, string written)
    {
        Func<SourceLocation, ExpressionNode> argument = written switch
        {
            "name" => Name("Admins"),
            "number" => Lit(new VBIntegerValue(42)),
            "string" => Str("42"),
            "empty string" => Str(""),
            "string of a sum" => Str("vbObjectError + 513"),
            "member" => Member("Foo", "Bar"),
            "boolean" => Lit(VBBooleanValue.True),
            "unknown" => Lit(VBUnknownValue.DefaultValue),
            _ => Binary(Tokens.AdditionOp, Name("vbObjectError"), Str("1")),
        };
        var declared = Declared("Annotation", Optional("First", takes), Optional("Second", AnnotationArgumentKind.Text));

        var bound = declared.Bind(Annotation("Annotation", argument, Str("fine")));

        Assert.IsFalse(bound.IsValid);
        var mismatch = bound.Mismatches.Single();
        Assert.AreEqual(AnnotationArgumentMismatchKind.WrongKind, mismatch.Kind);
        Assert.AreSame(declared.Parameters[0], mismatch.Parameter);
        Assert.AreSame(bound.Arguments[0], mismatch.Argument);
        Assert.AreEqual(RangeOf(0), mismatch.Range);
        Assert.IsFalse(bound.Arguments[0].MatchesKind);
        Assert.IsTrue(bound.Arguments[1].MatchesKind);
        Assert.AreEqual("fine", bound.Arguments[1].Text, "an argument of its kind is read, whatever its neighbours");
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = takes switch
        {
            AnnotationArgumentKind.Number or AnnotationArgumentKind.Literal => (object)bound.Arguments[0].Value,
            AnnotationArgumentKind.ErrorNumber => bound.Arguments[0].ErrorNumber,
            _ => bound.Arguments[0].Text,
        });
        Assert.ThrowsExactly<InvalidOperationException>(() => bound.ArgumentOf("Second"), "an annotation that does not match is never read by parameter");
    }

    [TestMethod]
    public void AnArgumentAfterTheLastParameter_IsSuperfluous_AtItsRange_AndIgnored()
    {
        var bound = Authorize.Bind(Annotation("Authorize", Str(""), Str("Admins"), Lit(new VBIntegerValue(42))));

        CollectionAssert.AreEqual(new[] { AnnotationArgumentMismatchKind.Superfluous, AnnotationArgumentMismatchKind.Superfluous },
            bound.Mismatches.Select(mismatch => mismatch.Kind).ToArray(), "a superfluous argument of any form is superfluous, and of no kind");
        CollectionAssert.AreEqual(new[] { RangeOf(1), RangeOf(2) }, bound.Mismatches.Select(mismatch => mismatch.Range).ToArray());
        Assert.IsTrue(bound.Mismatches.All(mismatch => mismatch.Parameter is null));
        Assert.IsNull(bound.Arguments[1].Parameter);
        Assert.ThrowsExactly<InvalidOperationException>(() => bound.Arguments[1].Text);
        Assert.IsTrue(bound.IsValid, "a superfluous argument is ignored");
        Assert.IsEmpty(bound.Errors);
        Assert.AreEqual(string.Empty, bound.ArgumentOf("Policy")!.Text, "'@Authorize(\"\", \"Admins\") is '@Authorize(\"\")");
    }

    // the text after the arguments, as the parser says where it is.
    private static readonly SourceRange After = new(3, 60, 3, 71);

    private static AnnotationLeftover Text(bool apostrophe = false) => new(After) { StartsWithApostrophe = apostrophe };

    // RDWeb's '@AllowAnonymous: no parameter.
    private static readonly AnnotationDeclaration AllowAnonymous = Declared("AllowAnonymous");

    [TestMethod]
    [DataRow(0, false, false, DisplayName = "'@Annotation for the add-in")]
    [DataRow(1, false, false, DisplayName = "'@Annotation \"a\" and more")]
    [DataRow(2, false, false, DisplayName = "'@Annotation \"a\", \"a\" and more")]
    [DataRow(1, true, false, DisplayName = "'@Annotation(\"a\") and more")]
    [DataRow(1, false, true, DisplayName = "'@Annotation \"a\" ' and more: an apostrophe starts no comment")]
    [DataRow(0, false, true, DisplayName = "'@Annotation ' and more")]
    public void TextLeftOverAfterTheArguments_IsAnError_WhereItIsWritten(int arguments, bool parentheses, bool apostrophe)
    {
        var declared = Declared("Annotation", Optional("Values", AnnotationArgumentKind.Text) with { Repeats = true });
        var annotation = Annotation("Annotation", [.. Enumerable.Repeat(Str("a"), arguments)]) with
        {
            HasParentheses = parentheses,
            Leftover = Text(apostrophe),
        };

        var bound = declared.Bind(annotation);

        Assert.IsFalse(bound.IsValid);
        Assert.AreEqual(new AnnotationArgumentMismatch(AnnotationArgumentMismatchKind.LeftoverText, null, null, After), bound.Errors.Single());
        CollectionAssert.AreEqual(bound.Errors, bound.Mismatches);
        Assert.HasCount(arguments, bound.Arguments, "the arguments are still what is written");
        Assert.ThrowsExactly<InvalidOperationException>(() => bound.ArgumentsOf("Values"));
    }

    [TestMethod]
    [DataRow(1, false, DisplayName = "'@AllowAnonymous temporary")]
    [DataRow(2, false, DisplayName = "'@AllowAnonymous temporary, x")]
    [DataRow(1, true, DisplayName = "'@AllowAnonymous temporary sign-in page: one error, where the text starts")]
    public void AnArgumentWithoutParentheses_OfAnAnnotationWithNoParameter_IsTextLeftOver(int arguments, bool more)
    {
        var annotation = Annotation("AllowAnonymous", [.. Enumerable.Repeat(Name("temporary"), arguments)]) with { Leftover = more ? Text() : null };

        var bound = AllowAnonymous.Bind(annotation);

        Assert.IsFalse(bound.IsValid);
        var range = new SourceRange(RangeOf(0).Start, RangeOf(arguments - 1).End);
        Assert.AreEqual(new AnnotationArgumentMismatch(AnnotationArgumentMismatchKind.LeftoverText, null, null, range), bound.Mismatches.Single());
    }

    [TestMethod]
    public void AnArgumentInParentheses_OfAnAnnotationWithNoParameter_IsSuperfluous_AndIgnored()
    {
        var bound = AllowAnonymous.Bind(Annotation("AllowAnonymous", Str("x")) with { HasParentheses = true });

        Assert.IsTrue(bound.IsValid);
        var mismatch = bound.Mismatches.Single();
        Assert.AreEqual(AnnotationArgumentMismatchKind.Superfluous, mismatch.Kind);
        Assert.AreSame(bound.Arguments[0], mismatch.Argument);
    }

    [TestMethod]
    [DataRow(0, DisplayName = "'@AllowAnonymous ' temporary")]
    [DataRow(1, DisplayName = "'@AllowAnonymous(\"x\") temporary")]
    public void TextLeftOver_AfterAnAnnotationWithNoParameter_IsAnError_WhereItIsWritten(int arguments)
    {
        var annotation = Annotation("AllowAnonymous", [.. Enumerable.Repeat(Str("x"), arguments)]) with
        {
            HasParentheses = arguments > 0,
            Leftover = Text(),
        };

        var bound = AllowAnonymous.Bind(annotation);

        Assert.IsFalse(bound.IsValid);
        Assert.AreEqual(new AnnotationArgumentMismatch(AnnotationArgumentMismatchKind.LeftoverText, null, null, After), bound.Errors.Single());
        Assert.AreEqual(arguments, bound.Mismatches.Count(mismatch => mismatch.Kind is AnnotationArgumentMismatchKind.Superfluous),
            "an argument in parentheses is still listed");
    }

    [TestMethod]
    public void AnAnnotationWithNoParameter_WrittenAlone_IsValid()
        => Assert.IsEmpty(AllowAnonymous.Bind(Annotation("AllowAnonymous")).Mismatches);

    [TestMethod]
    public void TextLeftOver_ComesAfterTheArgumentsWritten_AndBeforeTheOnesThatAreNot()
    {
        var bound = MemberAttribute.Bind(Annotation("MemberAttribute", Lit(new VBIntegerValue(42))) with { Leftover = Text() });

        CollectionAssert.AreEqual(
            new[] { AnnotationArgumentMismatchKind.WrongKind, AnnotationArgumentMismatchKind.LeftoverText, AnnotationArgumentMismatchKind.Missing },
            bound.Errors.Select(error => error.Kind).ToArray());
    }

    // an argument left out before a written one, as the parser reads it: '@Service , "T".
    private static Func<SourceLocation, ExpressionNode> Gap() => at => new MissingArgumentNode(Id(), at);

    [TestMethod]
    public void AnOptionalArgumentLeftOutBeforeAWrittenOne_HasNoArgument_AndNoMismatch()
    {
        var service = Declared("Service", Optional("Name", AnnotationArgumentKind.Text), Optional("Lifetime", AnnotationArgumentKind.Text));

        var bound = service.Bind(Annotation("Service", Gap(), Str("Transient")));

        Assert.IsEmpty(bound.Mismatches);
        Assert.IsTrue(bound.Arguments[0].IsLeftOut);
        Assert.IsNull(bound.ArgumentOf("Name"));
        Assert.IsEmpty(bound.ArgumentsOf("Name"));
        Assert.AreEqual("Transient", bound.ArgumentOf("Lifetime")!.Text);
    }

    [TestMethod]
    public void ARequiredArgumentLeftOutBeforeAWrittenOne_IsMissing_AtItsGap()
    {
        var declared = Declared("Annotation", Required("Attribute", AnnotationArgumentKind.Identifier), Required("Value", AnnotationArgumentKind.Text));

        var bound = declared.Bind(Annotation("Annotation", Gap(), Str("x")));

        var error = bound.Errors.Single();
        Assert.AreEqual(AnnotationArgumentMismatchKind.Missing, error.Kind);
        Assert.AreSame(declared.Parameters[0], error.Parameter);
        Assert.AreSame(bound.Arguments[0], error.Argument);
        Assert.AreEqual(RangeOf(0), error.Range);
        Assert.HasCount(1, bound.Mismatches, "a gap is missing, never also of the wrong kind");
    }

    [TestMethod]
    public void AnArgumentLeftOutInARepeatedList_IsAHole_AndTheOthersKeepTheirPositions()
    {
        var testCase = Declared("TestCase", Required("Values", AnnotationArgumentKind.Literal) with { Repeats = true });

        var bound = testCase.Bind(Annotation("TestCase", Lit(new VBIntegerValue(1)), Gap(), Lit(new VBIntegerValue(3))));

        Assert.IsTrue(bound.IsValid);
        Assert.IsEmpty(bound.Mismatches);
        var values = bound.ArgumentsOf("Values");
        CollectionAssert.AreEqual(new[] { false, true, false }, values.Select(value => value.IsLeftOut).ToArray());
        Assert.AreEqual(new VBIntegerValue(1), values[0].Value);
        Assert.AreEqual(new VBIntegerValue(3), values[2].Value);
        Assert.ThrowsExactly<InvalidOperationException>(() => values[1].Value);
    }

    [TestMethod]
    public void AWrongKindArgument_IsAnError_AndASuperfluousOne_IsNot()
    {
        var bound = Authorize.Bind(Annotation("Authorize", Lit(new VBIntegerValue(42)), Str("Admins")));

        CollectionAssert.AreEqual(new[] { AnnotationArgumentMismatchKind.WrongKind, AnnotationArgumentMismatchKind.Superfluous },
            bound.Mismatches.Select(mismatch => mismatch.Kind).ToArray());
        Assert.AreSame(bound.Mismatches[0], bound.Errors.Single());
        Assert.IsFalse(bound.IsValid);
    }

    [TestMethod]
    public void EachRequiredParameterWithNoArgument_IsMissing_AtTheAnnotation()
    {
        var annotation = Annotation("MemberAttribute");

        var bound = MemberAttribute.Bind(annotation);

        Assert.IsTrue(bound.Mismatches.All(mismatch => mismatch.Kind is AnnotationArgumentMismatchKind.Missing && mismatch.Argument is null
            && mismatch.Range == annotation.SourceLocation.Range));
        CollectionAssert.AreEqual(MemberAttribute.Parameters, bound.Mismatches.Select(mismatch => mismatch.Parameter).ToArray(),
            "a required parameter that repeats needs one argument too");
        Assert.IsFalse(bound.IsValid);
        CollectionAssert.AreEqual(bound.Mismatches, bound.Errors, "a missing argument makes the annotation invalid");
        Assert.ThrowsExactly<InvalidOperationException>(() => bound.ArgumentOf("Attribute"));
    }

    [TestMethod]
    public void AnOptionalParameterLeftOut_HasNoArgument_AndARepeatedOptionalOne_HasNone()
    {
        var service = Declared("Service",
            Optional("Name", AnnotationArgumentKind.Text), Optional("Lifetimes", AnnotationArgumentKind.Text) with { Repeats = true });

        var bound = service.Bind(Annotation("Service"));

        Assert.IsTrue(bound.IsValid);
        Assert.IsNull(bound.ArgumentOf("Name"));
        Assert.IsEmpty(bound.ArgumentsOf("Lifetimes"));
    }

    [TestMethod]
    public void AParameterIsReadByItsOwnName_AndARepeatedOne_AsAList()
    {
        var bound = MemberAttribute.Bind(Annotation("MemberAttribute", Name("VB_UserMemId"), Lit(new VBIntegerValue(0))));

        Assert.ThrowsExactly<ArgumentException>(() => bound.ArgumentOf("attribute"), "case matters");
        Assert.ThrowsExactly<ArgumentException>(() => bound.ArgumentsOf("Value"));
        Assert.ThrowsExactly<ArgumentException>(() => bound.ArgumentOf("Values"), "a repeated parameter is a list");
        Assert.HasCount(1, bound.ArgumentsOf("Attribute"));
    }

    [TestMethod]
    public void AnAccessorOfAnotherKind_Throws_ForAnArgumentOfItsKind()
    {
        var argument = Authorize.Bind(Annotation("Authorize", Str("Admins"))).Arguments.Single();

        Assert.IsTrue(argument.MatchesKind);
        Assert.ThrowsExactly<InvalidOperationException>(() => argument.Value);
        Assert.ThrowsExactly<InvalidOperationException>(() => argument.ErrorNumber);
    }

    [TestMethod]
    [DataRow("-4")]
    [DataRow("\"a\"")]
    [DataRow("True")]
    [DataRow("#2026-01-01#")]
    [DataRow("Nothing")]
    [DataRow("2 * 3")]
    [DataRow("\"a\" & \"b\"")]
    [DataRow("(1)")]
    [DataRow("MY_CONSTANT")]
    public void AnExpressionArgument_IsAnyConstantExpression_ReadByNoAccessor(string written)
    {
        Func<SourceLocation, ExpressionNode> argument = written switch
        {
            "-4" => Lit(new VBIntegerValue(-4)),
            "\"a\"" => Str("a"),
            "True" => Lit(VBBooleanValue.True),
            "#2026-01-01#" => Lit(new VBDateValue(46023d)),
            "Nothing" => Lit(VBObjectValue.Nothing),
            "2 * 3" => Binary(Tokens.MultiplicationOp, Lit(new VBIntegerValue(2)), Lit(new VBIntegerValue(3))),
            "\"a\" & \"b\"" => Binary(Tokens.ConcatOp, Str("a"), Str("b")),
            "(1)" => Unary(OperatorSymbolNames.UnaryLetCoerceOp, Lit(new VBIntegerValue(1))),
            _ => Name(written),
        };

        var bound = Declared("TestCase", Required("Value", AnnotationArgumentKind.Expression)).Bind(Annotation("TestCase", argument));

        Assert.IsTrue(bound.IsValid);
        var read = bound.ArgumentOf("Value")!;
        Assert.ThrowsExactly<InvalidOperationException>(() => read.Text);
        Assert.ThrowsExactly<InvalidOperationException>(() => read.Value);
        Assert.ThrowsExactly<InvalidOperationException>(() => read.ErrorNumber);
    }

    [TestMethod]
    [DataRow("a member access")]
    [DataRow("a sum with a member access")]
    [DataRow("a sum that starts with a member access")]
    [DataRow("a member access in parentheses")]
    [DataRow("a literal the parser could not read")]
    public void AnExpressionArgument_ThatIsNotAConstantExpression_IsOfTheWrongKind(string written)
    {
        var argument = written switch
        {
            "a member access" => Member("Foo", "Bar"),
            "a sum with a member access" => Binary(Tokens.AdditionOp, Lit(new VBIntegerValue(1)), Member("Foo", "Bar")),
            "a sum that starts with a member access" => Binary(Tokens.AdditionOp, Member("Foo", "Bar"), Lit(new VBIntegerValue(1))),
            "a member access in parentheses" => Unary(OperatorSymbolNames.UnaryLetCoerceOp, Member("Foo", "Bar")),
            _ => Lit(VBUnknownValue.DefaultValue),
        };

        var bound = Declared("TestCase", Required("Value", AnnotationArgumentKind.Expression)).Bind(Annotation("TestCase", argument));

        Assert.AreEqual(AnnotationArgumentMismatchKind.WrongKind, bound.Errors.Single().Kind);
    }

    [TestMethod]
    public void TheCatalogue_BindsAnAnnotationByItsNameOrAlias_AndNothingItDoesNotDeclare()
    {
        var catalogue = new AnnotationCatalogue([new AnnotationSet { Declarations = [Authorize with { Aliases = ["Authorise"] }] }]);

        Assert.AreEqual("Admins", catalogue.Bind(Annotation("authorise", Str("Admins")))!.ArgumentOf("Policy")!.Text);
        Assert.IsNull(catalogue.Bind(Annotation("AllowAnonymous")));
    }

    [TestMethod]
    public void ADeclaration_BindsOnlyItsOwnAnnotations_AndOnlyWithItsParametersInOrder()
    {
        var unordered = Declared("Unordered", Optional("First", AnnotationArgumentKind.Text), Required("Second", AnnotationArgumentKind.Text));

        Assert.ThrowsExactly<ArgumentException>(() => Authorize.Bind(Annotation("Controller")));
        Assert.ThrowsExactly<ArgumentException>(() => unordered.Bind(Annotation("Unordered", Str("a"), Str("b"))));
    }
}
