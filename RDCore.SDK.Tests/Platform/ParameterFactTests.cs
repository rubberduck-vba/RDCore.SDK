using RDCore.SDK.Model;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Semantics;

namespace RDCore.Tests.Platform;

/// <summary>
/// <see cref="ModuleSemanticsDto.ParameterOf"/>: the host's fact of a procedure's parameter, by its name.
/// </summary>
[TestClass]
public sealed class ParameterFactTests
{
    private static readonly Uri Module = new UriBuilder("file://rdcore-test") { Fragment = "Module1" }.Uri;

    // the first procedure is lines 0 to 2, the second lines 4 to 6.
    private static readonly MemberDeclarationNode First = Procedure("First", 0);
    private static readonly MemberDeclarationNode Second = Procedure("Second", 4);

    private static MemberDeclarationNode Procedure(string name, int line)
        => new(new SyntaxNodeId(Module.ToString(), [line]), new SourceLocation { Uri = Module, Range = new SourceRange(line, 0, line + 2, 7) }, [], name,
            MemberKind.Procedure);

    private static DeclarationFact Declared(string procedure, string name, DeclarationKind kind, int line)
        => new(new SemanticId(new UriBuilder("file://rdcore-test") { Fragment = $"Module1.{procedure}.{name}" }.Uri), name, kind, AccessModifier.Private,
            false, new SourceLocation(Module, new SourceRange(line, 10, line, 10 + name.Length)), null);

    private static ModuleSemanticsDto Semantics(params DeclarationFact[] declarations)
        => ModuleSemanticsDto.From(new ModuleSemanticModel(Module, [], []) { Declarations = [.. declarations] });

    [TestMethod]
    public void AParameterOfTheProcedure_IsGiven()
        => Assert.AreEqual("count", Semantics(Declared("First", "count", DeclarationKind.Parameter, 0)).ParameterOf(First, "count")?.Name);

    [TestMethod]
    public void AName_WrittenInAnotherCase_IsTheSameName()
        => Assert.AreEqual("Count", Semantics(Declared("First", "Count", DeclarationKind.Parameter, 0)).ParameterOf(First, "cOUNT")?.Name);

    [TestMethod]
    public void OfTwoProceduresWithAParameterOfTheSameName_EachGivesItsOwn()
    {
        var first = Declared("First", "count", DeclarationKind.Parameter, 0);
        var second = Declared("Second", "count", DeclarationKind.Parameter, 4);
        var semantics = Semantics(first, second);

        // Uri equality ignores the fragment, which is what names the symbol.
        Assert.AreEqual((first.Symbol.Uri.AbsoluteUri, second.Symbol.Uri.AbsoluteUri),
            (semantics.ParameterOf(First, "count")?.Symbol.AbsoluteUri, semantics.ParameterOf(Second, "count")?.Symbol.AbsoluteUri));
    }

    [TestMethod]
    public void ALocalVariableOfThatName_IsNotAParameter()
        => Assert.IsNull(Semantics(Declared("First", "count", DeclarationKind.Variable, 1)).ParameterOf(First, "count"));

    [TestMethod]
    public void AProcedureWithNoParameterOfThatName_GivesNone()
        => Assert.IsNull(Semantics(Declared("First", "count", DeclarationKind.Parameter, 0)).ParameterOf(First, "total"));
}
