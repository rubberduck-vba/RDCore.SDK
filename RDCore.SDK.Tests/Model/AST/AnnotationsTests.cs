using RDCore.SDK.Extensibility.Annotations;
using RDCore.SDK.Model;
using RDCore.SDK.Model.AST;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Intrinsic;
using System.Text.Json;

namespace RDCore.Tests.Model.AST;

/// <summary>
/// The annotations of a module bound to the module and to its declarations (<see cref="Annotations"/>), by the binding rules of RD-VBAL §3.0.1.1: each to
/// one target, which where it is written and what it annotates decide. The trees are built as the parser builds them: each annotation inside the comment
/// line that holds it.
/// </summary>
[TestClass]
public sealed class AnnotationsTests
{
    private static readonly Uri File = new("file:///c:/ws/Module1.cls");
    private static readonly Uri OtherFile = new("file:///c:/ws/Module1.Part.cls");
    private static int _next;

    // what each annotation of these tests annotates, as the catalogue of a platform says; an annotation it does not name is one no extension declares.
    private static readonly AnnotationCatalogue Catalogue = new([new AnnotationSet
    {
        Declarations =
        [
            Declared("Controller", AnnotationTargets.Module),
            Declared("Folder", AnnotationTargets.Module),
            Declared("ModuleDescription", AnnotationTargets.Module),
            Declared("Ignore", AnnotationTargets.Module),
            Declared("Description", AnnotationTargets.Module | AnnotationTargets.Member),
            Declared("VariableDescription", AnnotationTargets.Variable),
            Declared("HttpGet", AnnotationTargets.Member),
            Declared("HttpPost", AnnotationTargets.Member),
            Declared("Authorize", AnnotationTargets.Member),
        ],
    }]);

    private static AnnotationDeclaration Declared(string name, AnnotationTargets targets) => new() { Name = name, Targets = targets };

    private static SyntaxNodeId Id() => new(File.ToString(), [Interlocked.Increment(ref _next)]);

    private static SourceLocation Lines(int first, int last, Uri? file = null, int startCharacter = 0, int endCharacter = 40)
        => new() { Uri = file ?? File, Range = new SourceRange(first, startCharacter, last, endCharacter) };

    private static MemberDeclarationNode Procedure(string name, int first, int last, Uri? file = null, MemberKind kind = MemberKind.Function)
        => new(Id(), Lines(first, last, file), [], name, kind);

    private static VariableDeclarationNode Variable(string name, int line, int startCharacter = 0, int endCharacter = 40)
        => new(Id(), Lines(line, line, startCharacter: startCharacter, endCharacter: endCharacter), name, []);

    private static AnnotationTriviaNode Annotation(int line, string name, VBTypedValue? argument = null, Uri? file = null, int startCharacter = 0)
    {
        var location = Lines(line, line, file, startCharacter);
        SyntaxNode[] arguments = argument is null ? [] : [new LiteralExpressionNode(Id(), location, argument)];
        return new AnnotationTriviaNode(Id(), location, name, [.. arguments]);
    }

    // a comment line, as the parser keeps it: the comment, then each annotation it holds, inside its range.
    private static SyntaxNode[] Comment(int line, params AnnotationTriviaNode[] annotations)
        => Comment(line, null, 0, annotations);

    private static SyntaxNode[] Comment(int line, Uri? file, int startCharacter, params AnnotationTriviaNode[] annotations)
        => [new CommentTriviaNode(Id(), Lines(line, line, file, startCharacter), "'@..."), .. annotations];

    private static ModuleParseResult Parse(SyntaxNode[] children, params SyntaxNode[][] trivia)
        => new() { SyntaxTree = new ModuleNode(Id(), Lines(0, 30), [.. children]), Trivia = [.. trivia.SelectMany(nodes => nodes)] };

    private static string[] Names(IEnumerable<AnnotationTriviaNode> annotations) => [.. annotations.Select(annotation => annotation.Name)];

    private static string[] ModuleNames(ModuleParseResult parse) => Names(parse.GetModuleAnnotations(Catalogue));

    private static string[] NamesOf(ModuleParseResult parse, SyntaxNode declaration) => Names(parse.GetAnnotations(declaration, Catalogue));

    [TestMethod]
    public void TheModuleAnnotations_AreTheOnesInTheDeclarationsSection_InTheOrderWritten()
    {
        var parse = Parse([Procedure("Orders", 5, 7)],
            Comment(0, Annotation(0, "Controller", new VBStringValue("/orders")), Annotation(0, "Folder", null, null, 20)),
            Comment(2, Annotation(2, "ModuleDescription")),
            Comment(6, Annotation(6, "Ignore")));

        CollectionAssert.AreEqual(new[] { "Controller", "Folder", "ModuleDescription" }, ModuleNames(parse));
    }

    [TestMethod]
    public void AModuleAnnotationRightAboveTheFirstProcedure_IsTheModulesOnly()
    {
        var orders = Procedure("Orders", 3, 5);
        var parse = Parse([orders], Comment(2, Annotation(2, "Folder", new VBStringValue("Shop"))));

        CollectionAssert.AreEqual(new[] { "Folder" }, ModuleNames(parse));
        Assert.IsEmpty(parse.GetAnnotations(orders, Catalogue));
    }

    [TestMethod]
    public void AMemberAnnotationRightAboveTheFirstProcedure_IsTheProceduresOnly()
    {
        var orders = Procedure("Orders", 3, 5);
        var parse = Parse([orders], Comment(2, Annotation(2, "HttpGet")));

        Assert.IsEmpty(parse.GetModuleAnnotations(Catalogue));
        CollectionAssert.AreEqual(new[] { "HttpGet" }, NamesOf(parse, orders));
    }

    // an annotation that annotates a module and a member, written where it could be either, is the member's: the nearer target.
    [TestMethod]
    public void AMixedBlockRightAboveTheFirstProcedure_SplitsByWhatEachAnnotates()
    {
        var orders = Procedure("Orders", 4, 6);
        var parse = Parse([orders],
            Comment(0, Annotation(0, "Folder", new VBStringValue("Shop"))),
            Comment(1, Annotation(1, "ModuleDescription", new VBStringValue("The orders."))),
            Comment(2, Annotation(2, "HttpGet"), Annotation(2, "Description", new VBStringValue("Lists them."), startCharacter: 20)),
            Comment(3, Annotation(3, "Unrecognized")));

        CollectionAssert.AreEqual(new[] { "Folder", "ModuleDescription" }, ModuleNames(parse));
        CollectionAssert.AreEqual(new[] { "HttpGet", "Description", "Unrecognized" }, NamesOf(parse, orders));
    }

    [TestMethod]
    public void AModuleAnnotationRightAboveAVariableOfTheModule_IsTheModulesOnly_AndAVariableAnnotationThere_TheVariables()
    {
        var count = Variable("count", 2);
        var parse = Parse([count, Procedure("Orders", 4, 6)],
            Comment(0, Annotation(0, "Folder", new VBStringValue("Shop"))),
            Comment(1, Annotation(1, "VariableDescription", new VBStringValue("The count."))));

        CollectionAssert.AreEqual(new[] { "Folder" }, ModuleNames(parse));
        CollectionAssert.AreEqual(new[] { "VariableDescription" }, NamesOf(parse, count));
    }

    // RD-VBAL 3.0.1.1: an annotation on the last line of the declarations section binds to the first procedure "instead of the module itself".
    [TestMethod]
    public void AnAnnotationNoExtensionDeclares_RightAboveTheFirstProcedure_IsTheProcedures()
    {
        var orders = Procedure("Orders", 3, 5);
        var parse = Parse([orders], Comment(2, Annotation(2, "Unrecognized")));

        Assert.IsNull(Catalogue.Find("Unrecognized"), "the premise: no extension declares the annotation");
        Assert.IsEmpty(parse.GetModuleAnnotations(Catalogue));
        CollectionAssert.AreEqual(new[] { "Unrecognized" }, NamesOf(parse, orders));
    }

    // each comment's annotations as "A, B", the comments apart by " | ".
    private static string LinesOf(ModuleParseResult parse) => string.Join(" | ", parse.GetAnnotationLines().Select(line => string.Join(", ", Names(line))));

    [TestMethod]
    public void TheAnnotationLines_AreTheAnnotationsOfEachComment_AndNoneOfACommentWithoutOne()
    {
        var parse = Parse([Procedure("Orders", 5, 7)],
            Comment(0, Annotation(0, "Controller"), Annotation(0, "Folder", startCharacter: 20)),
            Comment(1),
            Comment(2, Annotation(2, "Unrecognized")),
            Comment(6, Annotation(6, "Ignore")));

        Assert.AreEqual("Controller, Folder | Unrecognized | Ignore", LinesOf(parse));
    }

    // a line continuation makes two lines of the file one comment; the comment on the next line is another.
    [TestMethod]
    public void TheAnnotationsOfAContinuedComment_AreOneLine()
    {
        var parse = Parse([Procedure("Orders", 5, 7)],
            [
                new CommentTriviaNode(Id(), Lines(1, 2), "'@..."), Annotation(1, "HttpGet"),
                new LineContinuationTriviaNode(Id(), Lines(1, 2, startCharacter: 40, endCharacter: 0)), Annotation(2, "Authorize"),
            ],
            Comment(3, Annotation(3, "Description")));

        Assert.AreEqual("HttpGet, Authorize | Description", LinesOf(parse));
    }

    // the line an annotation is written on says which comment holds it, and not where the parse lists it.
    [TestMethod]
    public void AnAnnotation_IsOnTheLineOfItsComment_WhateverTheOrderOfTheTrivia_AndInItsOwnFile()
    {
        var parse = Parse([Procedure("Orders", 5, 7)],
            [Annotation(1, "Folder", startCharacter: 20), Annotation(1, "HttpGet", file: OtherFile), Annotation(1, "Controller")],
            Comment(1),
            Comment(1, OtherFile, 0));

        Assert.AreEqual("Controller, Folder | HttpGet", LinesOf(parse));
    }

    [TestMethod]
    public void AnAnnotationInTheDeclarationsSectionAboveNoDeclaration_IsTheModules_WhetherOrNotAnExtensionDeclaresIt()
    {
        var parse = Parse([Procedure("Orders", 4, 6)], Comment(0, Annotation(0, "Folder"), Annotation(0, "Unrecognized", startCharacter: 20)));

        CollectionAssert.AreEqual(new[] { "Folder", "Unrecognized" }, ModuleNames(parse));
    }

    // a module annotation where only a procedure's can be (after the declarations section) annotates neither: '@Folder never binds to a procedure.
    [TestMethod]
    public void AModuleAnnotationAboveALaterProcedure_IsNeitherTheModulesNorTheProcedures()
    {
        var orders = Procedure("Orders", 0, 2);
        var items = Procedure("Items", 4, 6);
        var parse = Parse([orders, items], Comment(3, Annotation(3, "Folder", new VBStringValue("Shop"))));

        Assert.IsEmpty(parse.GetModuleAnnotations(Catalogue));
        Assert.IsEmpty(parse.GetAnnotations(items, Catalogue));
    }

    // directly above an Enum or a Type, an annotation annotates no declaration: in the declarations section, it is the module's.
    [TestMethod]
    [DataRow(MemberKind.Enum, DisplayName = "an Enum")]
    [DataRow(MemberKind.UserDefinedType, DisplayName = "a Type")]
    public void AnAnnotationRightAboveADeclarationNoAnnotationAnnotates_IsTheModules(MemberKind kind)
    {
        var declared = Procedure("Colors", 2, 4, kind: kind);
        var parse = Parse([declared, Procedure("Orders", 6, 8)], Comment(1, Annotation(1, "Description"), Annotation(1, "Unrecognized", startCharacter: 20)));

        CollectionAssert.AreEqual(new[] { "Description", "Unrecognized" }, ModuleNames(parse));
        Assert.IsEmpty(parse.GetAnnotations(declared, Catalogue));
    }

    // every annotation of a module, wherever it is written, has one target at most: the module, or one declaration.
    [TestMethod]
    public void EachAnnotation_BindsToOneTargetAtMost()
    {
        var count = Variable("count", 3);
        var orders = Procedure("Orders", 7, 9);
        var items = Procedure("Items", 11, 13);
        var parse = Parse([count, orders, items],
            Comment(0, Annotation(0, "Folder"), Annotation(0, "Unrecognized", startCharacter: 20)),
            Comment(1, Annotation(1, "Description")),
            Comment(2, Annotation(2, "VariableDescription"), Annotation(2, "Folder", startCharacter: 30), Annotation(2, "Other", startCharacter: 40)),
            Comment(5, Annotation(5, "ModuleDescription")),
            Comment(6, Annotation(6, "Description"), Annotation(6, "HttpGet", startCharacter: 20), Annotation(6, "Ignore", startCharacter: 30)),
            Comment(10, Annotation(10, "Folder"), Annotation(10, "HttpPost", startCharacter: 20)));
        var bound = parse.GetModuleAnnotations(Catalogue)
            .Concat(new SyntaxNode[] { count, orders, items }.SelectMany(declaration => parse.GetAnnotations(declaration, Catalogue)))
            .ToArray();

        Assert.HasCount(12, parse.Trivia.OfType<AnnotationTriviaNode>(), "the premise: the module's annotations");
        Assert.HasCount(bound.Length, bound.Distinct(ReferenceEqualityComparer.Instance), string.Join(", ", Names(bound)));
        Assert.HasCount(11, bound, "only the '@Folder above Items annotates nothing");
    }

    // the descriptions are read where their annotations bind: a '@ModuleDescription right above the first procedure describes the module, and a
    // '@Description there the procedure.
    [TestMethod]
    public void TheDescriptions_AreReadWhereTheirAnnotationsBind()
    {
        var main = Procedure("Main", 3, 5);
        var parse = Parse([main],
            Comment(1, Annotation(1, DocStrings.ModuleDescriptionAnnotation, new VBStringValue("Counts things."))),
            Comment(2, Annotation(2, DocStrings.MemberDescriptionAnnotation, new VBStringValue("Starts."))));

        CollectionAssert.AreEqual(new[] { DocStrings.ModuleDescriptionAnnotation }, ModuleNames(parse));
        CollectionAssert.AreEqual(new[] { DocStrings.MemberDescriptionAnnotation }, NamesOf(parse, main));
        Assert.AreEqual("Counts things.", parse.GetModuleDescription());
        Assert.AreEqual("Starts.", parse.GetMemberDescription("Main"));
    }

    [TestMethod]
    public void InATreeOfSeveralFiles_EachFileHasADeclarationsSectionOfItsOwn()
    {
        // the first file's procedure starts before the other file's declarations section ends: it does not end that section.
        var parse = Parse([Procedure("Orders", 0, 1), Procedure("Items", 4, 6, OtherFile)],
            Comment(2, OtherFile, 0, Annotation(2, "Controller", file: OtherFile)),
            Comment(5, OtherFile, 0, Annotation(5, "Ignore", file: OtherFile)));

        CollectionAssert.AreEqual(new[] { "Controller" }, ModuleNames(parse));
    }

    [TestMethod]
    public void TheAnnotationsOfADeclaration_AreTheOnesOnTheCommentLinesRightAboveIt_InTheOrderWritten()
    {
        var orders = Procedure("Orders", 4, 6);
        var parse = Parse([Variable("count", 0), orders],
            Comment(1, Annotation(1, "Unrelated")),
            Comment(2, Annotation(2, "HttpGet", new VBStringValue("/orders")), Annotation(2, "Authorize", null, null, 30)),
            Comment(3, Annotation(3, "Description", new VBStringValue("Lists the orders."))));

        CollectionAssert.AreEqual(new[] { "Unrelated", "HttpGet", "Authorize", "Description" }, NamesOf(parse, orders));
    }

    [TestMethod]
    public void ABlankLine_EndsTheCommentLinesAboveADeclaration()
    {
        var orders = Procedure("Orders", 4, 6);
        var parse = Parse([orders], Comment(1, Annotation(1, "Detached")), Comment(3, Annotation(3, "HttpGet")));

        CollectionAssert.AreEqual(new[] { "HttpGet" }, NamesOf(parse, orders));
    }

    [TestMethod]
    public void AnAnnotationAfterCodeOnItsLine_IsNotAboveTheNextDeclaration()
    {
        var orders = Procedure("Orders", 3, 5);
        var parse = Parse([Variable("count", 2, endCharacter: 15), orders], Comment(2, null, 16, Annotation(2, "HttpGet", startCharacter: 16)));

        Assert.IsEmpty(parse.GetAnnotations(orders, Catalogue));
    }

    [TestMethod]
    public void TheCodeOfTheProcedureAbove_EndsTheCommentLinesAboveADeclaration()
    {
        var orders = Procedure("Orders", 0, 3);
        var items = Procedure("Items", 5, 7);
        var parse = Parse([orders, items], Comment(2, Annotation(2, "InsideOrders")), Comment(4, Annotation(4, "HttpPost")));

        CollectionAssert.AreEqual(new[] { "HttpPost" }, NamesOf(parse, items));
        Assert.IsEmpty(parse.GetAnnotations(orders, Catalogue));
    }

    [TestMethod]
    public void AVariableDeclaredAfterAnotherInOneStatement_HasNoAnnotationsOfItsOwn()
    {
        var first = Variable("a", 2, endCharacter: 9);
        var second = Variable("b", 2, startCharacter: 11);
        var parse = Parse([first, second], Comment(1, Annotation(1, "VariableDescription", new VBStringValue("The count."))));

        CollectionAssert.AreEqual(new[] { "VariableDescription" }, NamesOf(parse, first));
        Assert.IsEmpty(parse.GetAnnotations(second, Catalogue));
    }

    [TestMethod]
    public void AnAnnotationInAnotherFile_IsNotAboveADeclaration()
    {
        var orders = Procedure("Orders", 3, 5);
        var parse = Parse([orders], Comment(2, OtherFile, 0, Annotation(2, "HttpGet", file: OtherFile)));

        Assert.IsEmpty(parse.GetAnnotations(orders, Catalogue));
    }

    [TestMethod]
    public void ANodeThatIsNotAChildOfTheModule_HasNoAnnotations()
    {
        var parse = Parse([Procedure("Orders", 3, 5)], Comment(2, Annotation(2, "HttpGet")));

        Assert.IsEmpty(parse.GetAnnotations(Procedure("Orders", 3, 5), Catalogue));
    }

    [TestMethod]
    public void ABlocksModule_HasTheAnnotationsAboveItsHeader_FirstOfItsModuleAnnotations_AndNoneIsAMembers()
    {
        // 0-1 above the header; 2 the header, which the block's parse does not hold; 3 the block's declarations section; 4-6 a procedure.
        var hello = Procedure("Hello", 4, 6);
        var parse = new ModuleParseResult
        {
            SyntaxTree = new ModuleNode(Id(), Lines(3, 7), [hello]),
            Trivia =
            [
                .. Comment(0, Annotation(0, "Controller", new VBStringValue("api"))),
                .. Comment(1, Annotation(1, "Folder")),
                .. Comment(3, Annotation(3, "ModuleDescription")),
            ],
        };

        CollectionAssert.AreEqual(new[] { "Controller", "Folder", "ModuleDescription" }, ModuleNames(parse));
        CollectionAssert.AreEqual(new[] { "Controller", "Folder" }, Names(parse.GetHeaderAnnotations()));
        Assert.IsEmpty(parse.GetAnnotations(hello, Catalogue), "'@ModuleDescription annotates the module only");
    }

    [TestMethod]
    public void TheFilesOwnModule_HasNoHeaderAnnotations()
    {
        var parse = Parse([Procedure("Hello", 3, 5)], Comment(0, Annotation(0, "Controller")), Comment(2, Annotation(2, "HttpGet")));

        Assert.IsEmpty(parse.GetHeaderAnnotations());
    }

    // a file of one module: '@IgnoreModule in the declarations (line 0) and above a procedure (line 5), '@Ignore likewise (lines 1 and 5), and '@Folder.
    private static ModuleParseResult SuppressingModule()
        => Parse([Procedure("Hello", 6, 8)],
            Comment(0, Annotation(0, "IgnoreModule")),
            Comment(1, Annotation(1, "Ignore", new VBStringValue("RDC00315"))),
            Comment(2, Annotation(2, "Folder")),
            Comment(5, Annotation(5, "IgnoreModule"), Annotation(5, "Ignore", startCharacter: 20)));

    [TestMethod]
    public void InAFileWithoutBlocks_EveryIgnoreAndIgnoreModule_Suppresses_WhereverItIsWritten()
    {
        var suppressing = SuppressingModule().GetSuppressionAnnotations(fileHasBlocks: false);

        CollectionAssert.AreEqual(new[] { "IgnoreModule", "Ignore", "IgnoreModule", "Ignore" }, Names(suppressing));
    }

    // the module of a block: its header (line 3) is not in its parse, the two comment lines above it are.
    [TestMethod]
    public void InAFileWithBlocks_IgnoreModuleSuppressesWhereverItIsWritten_AndIgnoreOnlyAboveTheBlocksHeader()
    {
        var parse = new ModuleParseResult
        {
            SyntaxTree = new ModuleNode(Id(), Lines(4, 10), [Procedure("Hello", 7, 9)]),
            Trivia =
            [
                .. Comment(0, Annotation(0, "Ignore", new VBStringValue("RDC00315"))),
                .. Comment(1, Annotation(1, "IgnoreModule")),
                .. Comment(4, Annotation(4, "IgnoreModule"), Annotation(4, "Ignore", startCharacter: 20)),
                .. Comment(6, Annotation(6, "Ignore"), Annotation(6, "Folder", startCharacter: 20)),
            ],
        };
        var suppressing = parse.GetSuppressionAnnotations(fileHasBlocks: true);

        CollectionAssert.AreEqual(new[] { 0, 1, 4 }, suppressing.Select(annotation => annotation.SourceLocation.Range.Start.Line).ToArray());
        CollectionAssert.AreEqual(new[] { "Ignore", "IgnoreModule", "IgnoreModule" }, Names(suppressing),
            "the '@Ignore above the header, then the '@IgnoreModule above it and in the declarations: "
            + "not the '@Ignore beside this one nor the one above the procedure");
    }

    [TestMethod]
    public void AnAnnotationThatIsNotIgnoreOrIgnoreModule_NeverSuppresses()
    {
        var parse = Parse([Procedure("Hello", 3, 5)], Comment(0, Annotation(0, "Folder"), Annotation(0, "IgnoreModules", startCharacter: 20)),
            Comment(2, Annotation(2, "Description")));

        Assert.IsEmpty(parse.GetSuppressionAnnotations(fileHasBlocks: false));
        Assert.IsEmpty(parse.GetSuppressionAnnotations(fileHasBlocks: true));
    }

    [TestMethod]
    public void TheNamesOfTheSuppressionAnnotations_MatchInAnyCase()
    {
        var parse = Parse([Procedure("Hello", 3, 5)], Comment(0, Annotation(0, "ignoremodule"), Annotation(0, "IGNORE", startCharacter: 20)));

        Assert.HasCount(2, parse.GetSuppressionAnnotations(fileHasBlocks: false));
        CollectionAssert.AreEqual(new[] { "ignoremodule" }, Names(parse.GetSuppressionAnnotations(fileHasBlocks: true)));
    }

    // the two readers that read no declaration stay, obsolete, for the consumers that have not moved to AnnotationDeclaration.Bind yet.
#pragma warning disable CS0618
    [TestMethod]
    public void AStringArgument_IsTheStringTheLiteralWrites()
    {
        var annotation = new AnnotationTriviaNode(Id(), Lines(0, 0), "HttpGet",
            [new LiteralExpressionNode(Id(), Lines(0, 0), new VBStringValue("/orders/{id}")),
                new LiteralExpressionNode(Id(), Lines(0, 0), new VBLongValue(42))]);

        Assert.AreEqual("/orders/{id}", annotation.GetStringArgument());
        Assert.IsNull(annotation.GetStringArgument(1), "a Long literal is not a string");
        Assert.IsNull(annotation.GetStringArgument(2), "there is no third argument");
        Assert.IsNull(annotation.GetStringArgument(-1));
    }

    [TestMethod]
    public void TheTextOfAnArgument_IsTheNameAsWritten_OrTheStringTheLiteralWrites()
    {
        var annotation = new AnnotationTriviaNode(Id(), Lines(0, 0), "Ignore",
            [new SimpleNameExpressionNode(Id(), Lines(0, 0), "ProcedureNotUsed"),
                new LiteralExpressionNode(Id(), Lines(0, 0), new VBStringValue("RDC00315")),
                new LiteralExpressionNode(Id(), Lines(0, 0), new VBLongValue(42))]);

        Assert.AreEqual("ProcedureNotUsed", annotation.GetArgumentText());
        Assert.AreEqual("RDC00315", annotation.GetArgumentText(1));
        Assert.IsNull(annotation.GetArgumentText(2), "a Long literal is neither a name nor a string");
        Assert.IsNull(annotation.GetArgumentText(3), "there is no fourth argument");
        Assert.IsNull(annotation.GetArgumentText(-1));
    }
#pragma warning restore CS0618

    [TestMethod]
    [DataRow("IgnoreModule", true, DisplayName = "as written")]
    [DataRow("ignoremodule", true, DisplayName = "in another case")]
    [DataRow("Ignore", false, DisplayName = "a name it starts with")]
    [DataRow("IgnoreModules", false, DisplayName = "a longer name")]
    public void AnAnnotation_IsNamed_WhateverTheCaseOfTheName(string name, bool expected)
        => Assert.AreEqual(expected, Annotation(0, "IgnoreModule").IsNamed(name));

    private static AnnotationTriviaNode ReadBack(AnnotationTriviaNode annotation, out string json)
    {
        json = JsonSerializer.Serialize<SyntaxNode>(annotation, SyntaxNodeJson.Options);
        return (AnnotationTriviaNode)JsonSerializer.Deserialize<SyntaxNode>(json, SyntaxNodeJson.Options)!;
    }

    // what is left over crosses the wire as a parse result does.
    [TestMethod]
    public void TheTextLeftOverAfterAnAnnotation_IsReadBack_AsItWasWritten()
    {
        var range = new SourceRange(0, 20, 0, 33);
        var annotation = Annotation(0, "HttpGet") with
        {
            HasParentheses = true,
            Leftover = new(range) { Names = ["Authorize", "todo"], StartsWithApostrophe = true },
        };

        var read = ReadBack(annotation, out _);

        Assert.IsTrue(read.HasParentheses);
        Assert.AreEqual(range, read.Leftover!.Range);
        CollectionAssert.AreEqual(new[] { "Authorize", "todo" }, read.Leftover.Names);
        Assert.IsTrue(read.Leftover.StartsWithApostrophe);
    }

    // the JSON of an annotation with none is that of a parser that records none: nothing in it says which one wrote it.
    [TestMethod]
    public void AnAnnotationWithNothingLeftOver_WritesNothingOfIt_AndIsReadBackWithNone()
    {
        var read = ReadBack(Annotation(0, "HttpGet"), out var json);

        Assert.IsNull(read.Leftover);
        Assert.IsFalse(read.HasParentheses);
        Assert.DoesNotContain(nameof(AnnotationTriviaNode.Leftover), json);
        Assert.DoesNotContain(nameof(AnnotationTriviaNode.HasParentheses), json);
    }
}
