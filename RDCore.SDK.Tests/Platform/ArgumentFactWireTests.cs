using RDCore.SDK.Model;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Semantics;

namespace RDCore.Tests.Platform;

/// <summary>
/// The parameter each argument of a procedure's calls is mapped to travels with the procedure's model, from the environment host to an analyzer, as the
/// platform writes the semantics: each part of each fact is read back as it was written.
/// </summary>
[TestClass]
public sealed class ArgumentFactWireTests
{
    private static readonly Uri Procedure = new UriBuilder("file://rdcore-test") { Fragment = "Module1.Caller" }.Uri;
    private static readonly Uri Parameter = new UriBuilder("file://rdcore-test") { Fragment = "Module1.Callee.n" }.Uri;

    private static ModuleSemanticsDto RoundTrip(params ArgumentFact[] arguments)
    {
        var model = new ModuleSemanticModel(Procedure, [], [new ProcedureSemanticModel(new SemanticId(Procedure), []) { Arguments = [.. arguments] }]);
        return PlatformJson.Deserialize<SemanticsPayload>(PlatformJson.Serialize(new SemanticsPayload([ModuleSemanticsDto.From(model)]))).Modules.Single();
    }

    [TestMethod]
    public void TheArgumentsOfAProcedure_AreReadBackAsTheyWereWritten()
    {
        var written = new ArgumentFact(new SyntaxNodeId("/Module1.bas", [3, 0, 1]), Parameter, ParameterKind.ExplicitByVal, "Long",
            IsOptional: true, HasDefaultValue: true, IsParamArray: false, IsExternal: true, IsLibrary: false)
        { IsConstantOnly = true, IsConstantExpression = false, ParameterDeclaredType = "Long", ParameterIsArray = false, ParameterIsLongPtr = false,
            TextNameLookup = new TextNameLookup(false) { Closest = "Factories.Clock", OtherType = "SystemClock" } };
        var array = written with { Argument = new SyntaxNodeId("/Module1.bas", [3, 0, 2]), Mechanism = ParameterKind.ImplicitByRef, ParameterType = "Variant",
            IsOptional = false, HasDefaultValue = false, IsParamArray = true, IsExternal = false, IsLibrary = true, IsConstantOnly = false,
            IsConstantExpression = true, ParameterDeclaredType = "LongPtr", ParameterIsArray = true, ParameterIsLongPtr = true,
            TextNameLookup = new TextNameLookup(true) };

        var read = RoundTrip(written, array).Procedures.Single().Arguments;

        Assert.IsNotNull(read);
        CollectionAssert.AreEqual(new[] { written, array }, read.Value.ToArray());
        // Uri equality ignores the fragment, which is what names the parameter.
        Assert.AreEqual(Parameter.AbsoluteUri, read.Value[0].Parameter.AbsoluteUri);
    }

    // a host that does not say: not known, and never "no".
    [TestMethod]
    public void AnArgumentFactWithoutItsParametersType_IsReadBackWithoutIt()
    {
        var read = RoundTrip(new ArgumentFact(new SyntaxNodeId("/Module1.bas", [3, 0, 1]), Parameter, ParameterKind.ExplicitByVal, "Long",
            IsOptional: false, HasDefaultValue: false, IsParamArray: false, IsExternal: false, IsLibrary: false)).Procedures.Single().Arguments;

        Assert.IsNotNull(read);
        var fact = read.Value.Single();
        Assert.AreEqual(((string?)null, (bool?)null, (bool?)null), (fact.ParameterDeclaredType, fact.ParameterIsArray, fact.ParameterIsLongPtr));
        Assert.IsNull(fact.TextNameLookup);
    }

    [TestMethod]
    public void AProcedureWithNoArgumentMapped_HasNone()
        => Assert.IsNull(RoundTrip().Procedures.Single().Arguments);
}
