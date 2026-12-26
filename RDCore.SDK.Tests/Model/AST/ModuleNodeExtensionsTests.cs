using RDCore.SDK.Model;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.AST.Directives;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.AST.Statements;
using RDCore.SDK.Model.Source;

namespace RDCore.Tests.Model.AST;

/// <summary>
/// The name a module declares (<strong>MS-VBAL §4.2</strong>): the directive that says it, and the name it says.
/// </summary>
[TestClass]
public sealed class ModuleNodeExtensionsTests
{
    private static readonly Uri Module = new("file:///c:/ws/Module1.bas");
    private static int _next;

    private static SyntaxNodeId Id() => new(Module.ToString(), [Interlocked.Increment(ref _next)]);

    private static SourceLocation At(int line) => new() { Uri = Module, Range = new SourceRange(line, 0, line, 20) };

    private static ModuleNode ModuleOf(params SyntaxNode[] children) => new(Id(), At(0), [.. children]);

    [TestMethod]
    public void TheVBNameDirective_DeclaresTheModuleName()
    {
        var description = new AttributeDirectiveNode(Id(), At(0), Tokens.VB_Description, "\"Counts\"", "Main");
        var name = new AttributeDirectiveNode(Id(), At(1), "vb_name", "\"Counts\"");
        var another = new AttributeDirectiveNode(Id(), At(2), Tokens.VB_Name, "\"Other\"");
        var module = ModuleOf(description, name, another);

        Assert.AreSame(name, module.GetDeclaredNameDirective());
        Assert.AreEqual("Counts", module.GetDeclaredName());
    }

    [TestMethod]
    public void AModuleThatSaysNoVBName_DeclaresNoName()
    {
        var module = ModuleOf(new AttributeDirectiveNode(Id(), At(0), Tokens.VB_Exposed, "False"));

        Assert.IsNull(module.GetDeclaredNameDirective());
        Assert.IsNull(module.GetDeclaredName());
    }

    [TestMethod]
    public void AQualifiedImplementsName_KeepsItsQualifier()
    {
        var bare = new ImplementsDirectiveNode(Id(), At(0), Simple("IBare"));
        var qualified = new ImplementsDirectiveNode(Id(), At(1), new MemberAccessExpressionNode(Id(), At(1), Simple("Lib"), Simple("IFoo")));
        var module = ModuleOf(bare, qualified, new ImplementsDirectiveNode(Id(), At(2)));

        CollectionAssert.AreEqual(new[] { "IBare", "Lib.IFoo" }, module.GetImplementedInterfaceNames().ToArray());
        Assert.HasCount(2, module.GetImplementedInterfaceLocations());
    }

    [TestMethod]
    [DataRow("True", true)]
    [DataRow("False", false)]
    [DataRow(null, false)]
    public void VBExposed_IsReadFromTheDirective_AndIsFalseWhenAbsent(string? value, bool expected)
        => Assert.AreEqual(expected, ModuleWithAttribute(Tokens.VB_Exposed, value).IsExposed());

    [TestMethod]
    [DataRow("True", true)]
    [DataRow("False", false)]
    [DataRow(null, false)]
    public void VBPredeclaredId_IsReadFromTheDirective_AndIsFalseWhenAbsent(string? value, bool expected)
        => Assert.AreEqual(expected, ModuleWithAttribute(Tokens.VB_PredeclaredId, value).IsPredeclared());

    [TestMethod]
    [DataRow("True", true)]
    [DataRow("False", false)]
    [DataRow(null, false)]
    public void VBExtensible_IsReadFromTheDirective_AndIsFalseWhenAbsent(string? value, bool expected)
        => Assert.AreEqual(expected, ModuleWithAttribute(Tokens.VB_Extensible, value).IsExtensible());

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void OptionExplicit_IsTrueOnlyWhenTheModuleDeclaresIt(bool declared)
    {
        var other = new ModuleOptionDirectiveNode(Id(), At(0), ModuleOptions.OptionPrivateModule);
        var module = declared ? ModuleOf(other, new ModuleOptionDirectiveNode(Id(), At(1), ModuleOptions.OptionExplicit)) : ModuleOf(other);

        Assert.AreEqual(declared, module.HasOptionExplicit());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void OptionPrivateModule_IsTrueOnlyWhenTheModuleDeclaresIt(bool declared)
    {
        var other = new ModuleOptionDirectiveNode(Id(), At(0), ModuleOptions.OptionExplicit);
        var module = declared ? ModuleOf(other, new ModuleOptionDirectiveNode(Id(), At(1), ModuleOptions.OptionPrivateModule)) : ModuleOf(other);

        Assert.AreEqual(declared, module.HasOptionPrivateModule());
    }

    [TestMethod]
    [DataRow("True", true)]
    [DataRow("true", true)]
    [DataRow("-1", true)]
    [DataRow("1", true)]
    [DataRow("&H1", true)]
    [DataRow("False", false)]
    [DataRow("0", false)]
    [DataRow("&H0", false)]
    public void AnAttributeValue_IsTrue_AsTheWordOrAnyNumberButZero(string written, bool expected)
        => Assert.AreEqual(expected, ModuleWithAttribute(Tokens.VB_PredeclaredId, written).IsPredeclared());

    [TestMethod]
    [DataRow("0", 0)]
    [DataRow("-4", -4)]
    [DataRow("&H0", 0)]
    [DataRow("&O0", 0)]
    [DataRow("&HFFFC", -4)]
    [DataRow("&HFFFFFFFC", -4)]
    [DataRow("&H8000&", 32768)]
    [DataRow("&HFFFC^", 65532)]
    [DataRow("\"0\"", null)]
    public void VBUserMemId_IsReadAsAnIntegerLiteral(string written, int? expected)
    {
        var attribute = new AttributeDirectiveNode(Id(), At(1), Tokens.VB_UserMemId, written, "Value");
        var module = ModuleOf(new MemberDeclarationNode(Id(), At(0), [attribute], "Value", MemberKind.Procedure));

        Assert.AreEqual(expected, module.GetMemberUserMemId("Value"));
    }

    [TestMethod]
    public void VBVarUserMemId_AtModuleLevel_IsTheUserMemIdOfTheVariableItNames()
    {
        var module = ModuleOf(
            new VariableDeclarationNode(Id(), At(0), "Value", []),
            new AttributeDirectiveNode(Id(), At(1), Tokens.VB_VarUserMemId, "0", "Value"),
            new VariableDeclarationNode(Id(), At(2), "Total", []));

        Assert.AreEqual(0, module.GetMemberUserMemId("value"));
        Assert.IsNull(module.GetMemberUserMemId("Total"));
    }

    [TestMethod]
    [DataRow("b", "%", "String", "String", DisplayName = "an As clause, before a type-declaration character and a directive")]
    [DataRow("b", "%", null, "Integer", DisplayName = "a type-declaration character, before a directive")]
    [DataRow("b", null, null, "Date", DisplayName = "the directive that covers the name")]
    [DataRow("x", null, null, null, DisplayName = "none, for a name no directive covers")]
    public void TheWrittenType_IsTheClauses_ThenTheCharacters_ThenTheDirectives(string name, string? hint, string? clause, string? expected)
    {
        var module = ModuleOf(new TypeDefDirectiveNode(Id(), At(0), Tokens.DefDate, [new DefTypePrefixMapping('B')]));

        Assert.AreEqual(expected, module.GetWrittenTypeName(name, hint, clause is null ? null : new AsTypeExpressionNode(Id(), At(1), clause)));
    }

    [TestMethod]
    [DataRow("x", null, "Long", null, false, false, "Long", DisplayName = "the As clause, of an Optional ByVal parameter")]
    [DataRow("x", "&", null, null, false, false, "Long", DisplayName = "the type-declaration character")]
    [DataRow("c", null, null, null, false, false, "Long", DisplayName = "the directive that covers the name")]
    [DataRow("x", null, null, null, false, false, "Variant", DisplayName = "Variant, when nothing says a type")]
    [DataRow("c", null, "String", null, true, false, "String()", DisplayName = "an array, before the directive")]
    [DataRow("c", null, null, null, true, true, "Variant()", DisplayName = "a ParamArray, whatever the directive says")]
    [DataRow("x", null, "Collection", "VBA", false, false, "VBA.Collection", DisplayName = "a qualified name")]
    public void AParametersDeclaredType_IsNamed_AsItIsWritten(
        string name, string? hint, string? clause, string? qualifier, bool isArray, bool isParamArray, string expected)
    {
        var module = ModuleOf(new TypeDefDirectiveNode(Id(), At(0), Tokens.DefLng, [new DefTypePrefixMapping('C')]));
        var parameter = new ParameterDeclarationNode(Id(), At(1), name,
            isArray ? ParameterKind.ImplicitByRef : ParameterKind.ExplicitByVal, IsOptional: !isArray, IsParamArray: isParamArray,
            Children: clause is null ? [] : [new AsTypeExpressionNode(Id(), At(1), clause, qualifier)], IsArray: isArray, TypeHint: hint);

        Assert.AreEqual(expected, module.GetDeclaredTypeName(parameter));
    }

    [TestMethod]
    [DataRow(MemberKind.Enum, "configuration", true, DisplayName = "an Enum, whatever the case of its name")]
    [DataRow(MemberKind.UserDefinedType, "Configuration", true, DisplayName = "a Type")]
    [DataRow(MemberKind.Function, "Configuration", false, DisplayName = "not a Function")]
    [DataRow(MemberKind.Enum, "Settings", false, DisplayName = "not an Enum of another name")]
    public void AModuleDeclaresAType_WhenItHasAnEnumOrATypeOfThatName(MemberKind kind, string name, bool expected)
    {
        var module = ModuleOf(new AttributeDirectiveNode(Id(), At(0), Tokens.VB_Name, "\"Settings\""),
            new MemberDeclarationNode(Id(), At(1), [], "Configuration", kind));

        Assert.AreEqual(expected, module.DeclaresType(name));
    }

    // a module with one module-level attribute, or with none when the value is null; a member-qualified one of the same name is always there and never counts.
    private static ModuleNode ModuleWithAttribute(string name, string? value)
    {
        var bound = new AttributeDirectiveNode(Id(), At(0), name, "True", "Main");
        return value is null ? ModuleOf(bound) : ModuleOf(bound, new AttributeDirectiveNode(Id(), At(1), name, value));
    }

    private static SimpleNameExpressionNode Simple(string name) => new(Id(), At(0), name);

    [TestMethod]
    [DataRow("True", true)]
    [DataRow("False", false)]
    [DataRow(null, false)]
    public void TheVBCreatableDirective_DecidesCreatable_AndNoDirectiveIsNotCreatable(string? written, bool expected)
    {
        var module = written is null
            ? ModuleOf(new AttributeDirectiveNode(Id(), At(0), Tokens.VB_Exposed, "True"))
            : ModuleOf(new AttributeDirectiveNode(Id(), At(0), Tokens.VB_Creatable, written));

        Assert.AreEqual(expected, module.IsCreatable());
        Assert.AreEqual(expected, module.GetModuleDirectives().Creatable);
    }

    [TestMethod]
    [DataRow(2, 8, 10, "inner", DisplayName = "in the body of two nested blocks, the inner block's object")]
    [DataRow(6, 4, 6, "outer", DisplayName = "after the inner block's End With, the outer block's object")]
    [DataRow(1, 9, 15, "outer", DisplayName = "the inner block's own With expression, the outer block's object")]
    [DataRow(0, 5, 10, null, DisplayName = "the outermost block's own With expression, none")]
    [DataRow(11, 4, 6, null, DisplayName = "after the outermost End With, none")]
    public void WithExpressionAround_IsTheObjectOfTheInnermostBlockWhoseBodyHoldsTheLocation(int line, int start, int end, string? expected)
    {
        // With outer / With inner ... End With / End With
        var inner = With(new SourceRange(1, 4, 5, 12), "inner", new SourceRange(1, 9, 1, 15));
        var module = ModuleOf(With(new SourceRange(0, 0, 10, 8), "outer", new SourceRange(0, 5, 0, 10), inner));

        var actual = module.WithExpressionAround(Located(new SourceRange(line, start, line, end)));

        Assert.AreEqual(expected, (actual as SimpleNameExpressionNode)?.IdentifierName);
    }

    [TestMethod]
    public void WithExpressionAround_FindsABlockWrittenInAnotherStatement()
    {
        var block = With(new SourceRange(3, 4, 5, 12), "target", new SourceRange(3, 9, 3, 15));
        var otherwise = new ElseBlockStatementNode(Id(), At(2), new StatementBlock([block]));
        var module = ModuleOf(new IfBlockStatementNode(Id(), At(0), Simple("condition"), new StatementBlock([]), [], otherwise));

        Assert.AreSame(block.WithExpression, module.WithExpressionAround(Located(new SourceRange(4, 8, 4, 10))));
    }

    [TestMethod]
    public void WithExpressionAround_DoesNotAnswerABlockOfAnotherFileAtTheSamePositions()
    {
        var here = With(new SourceRange(3, 4, 5, 12), "here", new SourceRange(3, 9, 3, 13));
        var elsewhere = new SourceLocation { Uri = new("file:///c:/ws/Module1.part.bas"), Range = here.SourceLocation.Range };
        var there = With(new SourceRange(3, 4, 5, 12), "there", new SourceRange(3, 9, 3, 13)) with { SourceLocation = elsewhere };
        var module = ModuleOf(here, there);

        Assert.AreSame(here.WithExpression, module.WithExpressionAround(Located(new SourceRange(4, 8, 4, 10))));
    }

    private static WithStatementNode With(SourceRange range, string name, SourceRange expression, params SyntaxNode[] body)
        => new(Id(), Located(range), new SimpleNameExpressionNode(Id(), Located(expression), name), new StatementBlock([.. body]));

    private static SourceLocation Located(SourceRange range) => new() { Uri = Module, Range = range };

    [TestMethod]
    [DataRow("a variable of the module", true)]
    [DataRow("a WithEvents variable", true)]
    [DataRow("a Static local in an If block", true)]
    [DataRow("a Static procedure", true)]
    [DataRow("nothing that outlives a call", false)]
    public void AClassIsStateful_WhenAVariableOfItsObjectsOutlivesACall(string declared, bool expected)
    {
        var module = declared switch
        {
            "a variable of the module" => ModuleOf(Variable()),
            "a WithEvents variable" => ModuleOf(Variable() with { IsWithEvents = true }),
            "a Static local in an If block" => ModuleOf(Procedure(new IfBlockStatementNode(Id(), At(2), Simple("ready"),
                new StatementBlock([Variable() with { IsStatic = true }]), [], null))),
            "a Static procedure" => ModuleOf(Procedure(Variable()) with { IsStatic = true }),
            _ => ModuleOf(
                new ConstantDeclarationNode(Id(), At(0), "Limit", ConstKind.ModuleMember, []),
                new MemberDeclarationNode(Id(), At(1), [], "Colour", MemberKind.Enum),
                new MemberDeclarationNode(Id(), At(2), [], "Point", MemberKind.UserDefinedType),
                Procedure(Variable())),
        };

        Assert.AreEqual(expected, module.IsStateful());
    }

    private static VariableDeclarationNode Variable() => new(Id(), At(3), "count", []);

    private static MemberDeclarationNode Procedure(params SyntaxNode[] body) => new(Id(), At(1), [.. body], "Run", MemberKind.Procedure);
}
