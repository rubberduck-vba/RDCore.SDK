using RDCore.SDK.Model;
using RDCore.SDK.Model.AST;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.AST.Directives;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Platform.Protocol;
using System.Text.Json;

namespace RDCore.Tests.Model.AST;

/// <summary>
/// A directive written in a branch of an <c>#If</c> block that is not live is not part of its module (<strong>MS-VBAL §3.4</strong>).
/// </summary>
[TestClass]
public sealed class ExcludedDirectivesTests
{
    private static readonly Uri Module = new("file:///c:/ws/Module1.bas");
    private static readonly Uri Other = new("file:///c:/ws/Module2.bas");
    private static int _next;

    private static SyntaxNodeId Id() => new(Module.ToString(), [Interlocked.Increment(ref _next)]);

    private static SourceLocation At(int line) => new(Module, new SourceRange(line, 0, line, 20));

    // a branch that holds what is written on a line: its range ends at the start of its last token.
    private static SourceLocation Branch(int line, Uri? file = null) => new(file ?? Module, new SourceRange(line, 0, line, 0));

    private static ModuleNode ModuleOf(params SyntaxNode[] children) => new(Id(), At(0), [.. children]);

    private static ModuleOptionDirectiveNode Option(ModuleOptions option, int line) => new(Id(), At(line), option);

    private static TypeDefDirectiveNode DefType(string token, int line) => new(Id(), At(line), token, [new DefTypeUniversalPrefixMapping()]);

    [TestMethod]
    [DataRow(ModuleOptions.OptionExplicit)]
    [DataRow(ModuleOptions.OptionPrivateModule)]
    [DataRow(ModuleOptions.OptionCompareText)]
    [DataRow(ModuleOptions.OptionBase1)]
    public void AnOptionInADeadBranch_StatesNothing(ModuleOptions option)
    {
        var written = ModuleOf(Option(option, 1));
        var none = ModuleOf().GetModuleDirectives();

        var marked = written.WithExcludedDirectives([Branch(1)]);

        Assert.AreNotEqual(none, written.GetModuleDirectives());
        Assert.AreEqual(none, marked.GetModuleDirectives());
    }

    [TestMethod]
    public void TheLiveOptionAfterADeadOne_IsTheOneRead()
    {
        var module = ModuleOf(
                Option(ModuleOptions.OptionBase1, 1), Option(ModuleOptions.OptionCompareText, 2),
                Option(ModuleOptions.OptionBase0, 3), Option(ModuleOptions.OptionCompareDatabase, 4))
            .WithExcludedDirectives([Branch(1), Branch(2)]);

        Assert.AreEqual(0, module.GetOptionBase());
        Assert.AreEqual(OptionCompare.Database, module.GetOptionCompare());
    }

    [TestMethod]
    public void ADefTypeInADeadBranch_GivesNoNameItsType()
    {
        var module = ModuleOf(DefType(Tokens.DefInt, 1), DefType(Tokens.DefDbl, 2)).WithExcludedDirectives([Branch(1)]);

        var covering = TypeDefDirectiveNode.Covering(module.Children.OfType<TypeDefDirectiveNode>(), "x");

        Assert.AreSame(module.Children[1], covering);
    }

    [TestMethod]
    public void ADeadBranchOfSeveralLines_ExcludesEveryDirectiveDownToItsLast()
    {
        var module = ModuleOf(
                Option(ModuleOptions.OptionExplicit, 1), Option(ModuleOptions.OptionPrivateModule, 2),
                Option(ModuleOptions.OptionCompareText, 3), Option(ModuleOptions.OptionBase1, 4))
            .WithExcludedDirectives([new SourceLocation(Module, new SourceRange(1, 0, 3, 0))]);

        CollectionAssert.AreEqual(new[] { true, true, true, false }, module.Children.Cast<DirectiveNode>().Select(directive => directive.IsExcluded).ToArray());
    }

    [TestMethod]
    public void TheLiveImplementsAfterADeadOne_IsTheOnlyInterface()
    {
        var live = new ImplementsDirectiveNode(Id(), At(2), new SimpleNameExpressionNode(Id(), At(2), "ILive"));
        var module = ModuleOf(new ImplementsDirectiveNode(Id(), At(1), new SimpleNameExpressionNode(Id(), At(1), "IDead")), live)
            .WithExcludedDirectives([Branch(1)]);

        CollectionAssert.AreEqual(new[] { "ILive" }, module.GetImplementedInterfaceNames().ToArray());
        CollectionAssert.AreEqual(new[] { live.SourceLocation }, module.GetImplementedInterfaceLocations().ToArray());
    }

    // MS-VBAL §3.4: the names of the excluded directives are said apart from those of the others; a name also written live is only a live one.
    [TestMethod]
    public void TheImplementsOfADeadBranch_AreTheExcludedNames_ButForOneAlsoWrittenLive()
    {
        ImplementsDirectiveNode Implements(string name, int line) => new(Id(), At(line), new SimpleNameExpressionNode(Id(), At(line), name));
        var dead = Implements("IDead", 1);
        var module = ModuleOf(dead, Implements("ilive", 1), Implements("ILive", 2)).WithExcludedDirectives([Branch(1)]);

        CollectionAssert.AreEqual(new[] { "IDead" }, module.GetExcludedImplementedInterfaceNames().ToArray());
        CollectionAssert.AreEqual(new[] { dead.SourceLocation }, module.GetExcludedImplementedInterfaceLocations().ToArray());
        CollectionAssert.AreEqual(new[] { "ILive" }, module.GetImplementedInterfaceNames().ToArray());
    }

    [TestMethod]
    public void AModuleWithNoDeadImplements_HasNoExcludedName()
    {
        var module = ModuleOf(new ImplementsDirectiveNode(Id(), At(2), new SimpleNameExpressionNode(Id(), At(2), "ILive")));

        Assert.IsEmpty(module.GetExcludedImplementedInterfaceNames());
        Assert.IsEmpty(module.GetExcludedImplementedInterfaceLocations());
    }

    [TestMethod]
    public void MarkingAgain_SaysWhatIsDeadNow()
    {
        var first = ModuleOf(Option(ModuleOptions.OptionBase1, 1), Option(ModuleOptions.OptionExplicit, 2)).WithExcludedDirectives([Branch(1)]);

        var again = first.WithExcludedDirectives([Branch(2)]);

        Assert.AreEqual(1, again.GetOptionBase());
        Assert.IsFalse(again.HasOptionExplicit());
    }

    [TestMethod]
    public void WhenNothingChanges_TheInstanceIsTheSame()
    {
        var written = ModuleOf(Option(ModuleOptions.OptionBase1, 1));
        var parse = ModuleParseResult.Success(written);
        var marked = parse.WithExcludedDirectives([Branch(1)]);

        Assert.AreSame(written, written.WithExcludedDirectives([]));
        Assert.AreSame(parse, parse.WithExcludedDirectives([]));
        Assert.AreSame(parse, parse.WithExcludedDirectives([Branch(1, Other)]));
        Assert.AreSame(marked, marked.WithExcludedDirectives([Branch(1)]));
    }

    [TestMethod]
    public void ADeadBranchOfAnotherFile_ExcludesNothing()
    {
        var written = ModuleOf(Option(ModuleOptions.OptionBase1, 1));

        Assert.AreSame(written, written.WithExcludedDirectives([Branch(1, Other)]));
    }

    [TestMethod]
    public void TheDirectivesOfABlockModule_AreMarked()
    {
        var block = new BlockModule("Class1", ModuleType.ClassModule, Module, new SourceRange(1, 0, 3, 9), ModuleOf(Option(ModuleOptions.OptionBase1, 2)));
        var parse = ModuleParseResult.Success(ModuleOf()) with { BlockModules = [block] };

        var marked = parse.WithExcludedDirectives([Branch(2)]);

        Assert.AreEqual(0, marked.BlockModules.Single().SyntaxTree.GetOptionBase());
    }

    // a branch that holds no directive is kept too: what it declares is not part of the module either.
    [TestMethod]
    public void TheParse_KeepsTheDeadBranchesOfItsFile_AndTheTreeWhenNoDirectiveChanges()
    {
        var written = ModuleOf(Option(ModuleOptions.OptionBase1, 1));
        var parse = ModuleParseResult.Success(written);

        var marked = parse.WithExcludedDirectives([Branch(8), Branch(8, Other), Branch(5)]);

        CollectionAssert.AreEqual(new[] { Branch(8), Branch(5) }, marked.DeadBranches.ToArray());
        Assert.AreSame(written, marked.SyntaxTree);
        Assert.IsEmpty(parse.DeadBranches);
    }

    [TestMethod]
    public void MarkingAgain_ReplacesTheDeadBranches()
    {
        var marked = ModuleParseResult.Success(ModuleOf()).WithExcludedDirectives([Branch(1)]);

        CollectionAssert.AreEqual(new[] { Branch(2) }, marked.WithExcludedDirectives([Branch(2)]).DeadBranches.ToArray());
        Assert.IsEmpty(marked.WithExcludedDirectives([]).DeadBranches);
    }

    [TestMethod]
    public void TheDeadBranchesOfAFileWhoseOwnModuleCouldNotBeRead_AreThoseOfItsBlocks()
    {
        var parse = new ModuleParseResult { BlockModules = [new BlockModule("Class1", ModuleType.ClassModule, Module, new SourceRange(1, 0, 3, 9), ModuleOf())] };

        CollectionAssert.AreEqual(new[] { Branch(2) }, parse.WithExcludedDirectives([Branch(2), Branch(2, Other)]).DeadBranches.ToArray());
    }

    [TestMethod]
    public void WhatStartsInADeadBranch_BothItsEndsIncluded_IsOfThatBranch()
    {
        SourceLocation first = new(Module, new SourceRange(2, 4, 4, 2)), second = new(Module, new SourceRange(6, 0, 7, 3));
        var parse = ModuleParseResult.Success(ModuleOf()).WithExcludedDirectives([first, second]);
        SourceLocation Starting(int line, int character, Uri? file = null) => new(file ?? Module, new SourceRange(line, character, 9, 0));

        Assert.AreEqual(first, parse.DeadBranchAt(Starting(2, 4)));
        Assert.AreEqual(first, parse.DeadBranchAt(Starting(4, 2)));
        Assert.AreEqual(second, parse.DeadBranchAt(Starting(6, 5)));
        Assert.IsNull(parse.DeadBranchAt(Starting(2, 3)));
        Assert.IsNull(parse.DeadBranchAt(Starting(4, 3)));
        Assert.IsNull(parse.DeadBranchAt(Starting(3, 0, Other)));
    }

    // the environment host evaluates the directives itself: what it is sent does not say what the sender was told.
    [TestMethod]
    public void TheDeadBranches_AreNotWrittenWithTheParse()
    {
        var marked = ModuleParseResult.Success(ModuleOf()).WithExcludedDirectives([Branch(1)]);

        var json = PlatformJson.Serialize(marked);

        Assert.IsFalse(json.Contains(nameof(ModuleParseResult.DeadBranches), StringComparison.OrdinalIgnoreCase), json);
        Assert.IsEmpty(PlatformJson.Deserialize<ModuleParseResult>(json).DeadBranches);
    }

    // the parse goes to the environment host as JSON.
    [TestMethod]
    public void TheMark_IsReadBack_AsItWasWritten()
    {
        var written = ModuleOf(Option(ModuleOptions.OptionBase1, 1), Option(ModuleOptions.OptionExplicit, 2)).WithExcludedDirectives([Branch(1)]);

        var read = JsonSerializer.Deserialize<SyntaxNode>(
            JsonSerializer.Serialize<SyntaxNode>(written, SyntaxNodeJson.Options), SyntaxNodeJson.Options)!;

        CollectionAssert.AreEqual(new[] { true, false }, read.Children.Cast<DirectiveNode>().Select(directive => directive.IsExcluded).ToArray());
    }
}
