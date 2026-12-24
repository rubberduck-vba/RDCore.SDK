using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Semantics;

namespace RDCore.Tests.Platform;

/// <summary>
/// The names a procedure uses that nothing declares, and the members it accesses that no declared type has, travel with the procedure's model, from the
/// environment host to the language server and an analyzer: each part of each fact is read back as it was written.
/// </summary>
[TestClass]
public sealed class DeferredSymbolFactWireTests
{
    private static readonly Uri Procedure = new UriBuilder("file://rdcore-test") { Fragment = "Module1.Work" }.Uri;
    private static readonly Uri Total = new UriBuilder("file://rdcore-test") { Fragment = "Module1.Work.total" }.Uri;
    private static readonly Uri Document = new("file://rdcore-test/Module1.bas");

    private static SourceLocation At(int line, int start, int end)
        => new(Document, new SourceRange(new SourcePosition(line, start), new SourcePosition(line, end)));

    private static ProcedureSemanticsDto RoundTrip(ProcedureSemanticModel procedure)
    {
        var model = new ModuleSemanticModel(Procedure, [], [procedure]);
        return PlatformJson.Deserialize<SemanticsPayload>(PlatformJson.Serialize(new SemanticsPayload([ModuleSemanticsDto.From(model)]))).Modules.Single()
            .Procedures.Single();
    }

    [TestMethod]
    public void ANameNothingDeclares_IsReadBackWithItsUsesAndCandidates()
    {
        var let = new DeferredUseFact(DeferredUseKind.Let, At(3, 4, 9));
        var call = new DeferredUseFact(DeferredUseKind.Call, At(4, 4, 9)) { ArgumentTypes = ["Integer", "String"] };
        var fact = new DeferredSymbolFact("total", At(3, 4, 9), [let, call], ["Integer", "Long"]) { Variable = Total, Resolved = "Long" };

        var read = RoundTrip(new ProcedureSemanticModel(new SemanticId(Procedure), []) { DeferredSymbols = [fact] }).DeferredSymbols;

        Assert.IsNotNull(read);
        var symbol = read.Value.Single();
        Assert.AreEqual("total", symbol.Name);
        Assert.AreEqual(fact.Location, symbol.Location);
        CollectionAssert.AreEqual(new[] { "Integer", "Long" }, symbol.Candidates.ToArray());
        Assert.AreEqual("Long", symbol.Resolved);
        // Uri equality ignores the fragment, which is what names the variable.
        Assert.AreEqual(Total.AbsoluteUri, symbol.Variable?.AbsoluteUri);
        CollectionAssert.AreEqual(new[] { DeferredUseKind.Let, DeferredUseKind.Call }, symbol.Uses.Select(use => use.Kind).ToArray());
        CollectionAssert.AreEqual(new[] { let.Location, call.Location }, symbol.Uses.Select(use => use.Location).ToArray());
        Assert.IsTrue(symbol.Uses[0].ArgumentTypes.IsDefaultOrEmpty);
        CollectionAssert.AreEqual(new[] { "Integer", "String" }, symbol.Uses[1].ArgumentTypes.ToArray());
    }

    [TestMethod]
    public void ANameUnderOptionExplicit_IsReadBackWithNoVariable()
    {
        var fact = new DeferredSymbolFact("total", At(3, 4, 9), [new DeferredUseFact(DeferredUseKind.Read, At(3, 4, 9))], []);

        var symbol = RoundTrip(new ProcedureSemanticModel(new SemanticId(Procedure), []) { DeferredSymbols = [fact] }).DeferredSymbols!.Value.Single();

        Assert.IsNull(symbol.Variable);
        Assert.IsNull(symbol.Resolved);
        Assert.IsTrue(symbol.Candidates.IsDefaultOrEmpty);
    }

    [TestMethod]
    public void AProcedureThatUsesNoUndeclaredName_HasNone()
    {
        var read = RoundTrip(new ProcedureSemanticModel(new SemanticId(Procedure), []));

        Assert.IsNull(read.DeferredSymbols);
        Assert.IsNull(read.DeferredMembers);
    }

    public static IEnumerable<object?[]> DeclaredTypes() =>
    [
        [VBLongLongType.LongPtr, "LongPtr", false, true],
        [VBLongType.LongPtr, "LongPtr", false, true],
        [VBLongLongType.TypeInfo, "LongLong", false, false],
        [VBLongType.TypeInfo, "Long", false, false],
        [new VBResizableArrayType(VBLongLongType.LongPtr), "LongPtr", true, true],
        [new VBFixedSizeArrayType(VBLongType.LongPtr), "LongPtr", true, true],
        [new VBResizableArrayType(VBStringType.TypeInfo), "String", true, false],
        [new VBResizableArrayType(VBUnknownType.TypeInfo), null, true, null],
        [VBUnknownType.TypeInfo, null, null, null],
        [null, null, null, null],
    ];

    // MS-VBAL §2.2: an array's elements, and the alias, are told apart where the name of the type says neither.
    [TestMethod]
    [DynamicData(nameof(DeclaredTypes))]
    public void TheTypesOfTheArgumentsAndCandidates_AreReadBackWithTheirElementsAndLongPtr(VBType? type, string? name, bool? isArray, bool? isLongPtr)
    {
        // another type first: each is read back at its place.
        var types = new[] { DeclaredTypeFact.Of(VBDateType.TypeInfo), DeclaredTypeFact.Of(type) };
        var use = new DeferredUseFact(DeferredUseKind.Call, At(3, 4, 9)) { ArgumentTypes = ["Date", "Array"], ArgumentDeclaredTypes = [.. types] };

        var read = RoundTrip(new ProcedureSemanticModel(new SemanticId(Procedure), [])
        {
            DeferredSymbols = [new DeferredSymbolFact("total", At(3, 4, 9), [use], ["Array", "Date"]) { CandidateTypes = [.. types] }],
            DeferredMembers = [new DeferredMemberFact("items", "Add", At(3, 9, 12), [use], ["Array", "Date"]) { CandidateTypes = [.. types] }],
        });

        var expected = new[] { new DeclaredTypeFact("Date", false, false), new DeclaredTypeFact(name, isArray, isLongPtr) };
        var symbol = read.DeferredSymbols!.Value.Single();
        var member = read.DeferredMembers!.Value.Single();
        CollectionAssert.AreEqual(expected, symbol.Uses.Single().ArgumentDeclaredTypes!.Value.ToArray());
        CollectionAssert.AreEqual(expected, symbol.CandidateTypes!.Value.ToArray());
        CollectionAssert.AreEqual(expected, member.Uses.Single().ArgumentDeclaredTypes!.Value.ToArray());
        CollectionAssert.AreEqual(expected, member.CandidateTypes!.Value.ToArray());
    }

    // a host that sends the names alone: what they do not say is not known, and never "no".
    [TestMethod]
    public void TheNamesOfTheTypesAlone_AreReadBackWithNothingElseSaid()
    {
        var use = new DeferredUseFact(DeferredUseKind.Call, At(3, 4, 9)) { ArgumentTypes = ["Array"] };

        var read = RoundTrip(new ProcedureSemanticModel(new SemanticId(Procedure), [])
        {
            DeferredSymbols = [new DeferredSymbolFact("total", At(3, 4, 9), [use], ["Array"])],
            DeferredMembers = [new DeferredMemberFact("items", "Add", At(3, 9, 12), [use], ["Array"])],
        });

        var symbol = read.DeferredSymbols!.Value.Single();
        CollectionAssert.AreEqual(new[] { "Array" }, symbol.Uses.Single().ArgumentTypes.ToArray());
        Assert.IsNull(symbol.Uses.Single().ArgumentDeclaredTypes);
        Assert.IsNull(symbol.CandidateTypes);
        Assert.IsNull(read.DeferredMembers!.Value.Single().CandidateTypes);
    }

    [TestMethod]
    public void AMemberTheReceiversTypeDoesNotDeclare_IsReadBackWithItsUsesAndCandidates()
    {
        var call = new DeferredUseFact(DeferredUseKind.Call, At(3, 9, 12)) { ArgumentTypes = ["Integer"] };
        var read = new DeferredUseFact(DeferredUseKind.Read, At(4, 13, 16));
        var fact = new DeferredMemberFact("items", "Add", At(3, 9, 12), [call, read], ["Long"])
        {
            ReceiverType = "Object", ReceiverVariable = Total, Resolved = "Long",
        };

        var member = RoundTrip(new ProcedureSemanticModel(new SemanticId(Procedure), []) { DeferredMembers = [fact] }).DeferredMembers!.Value.Single();

        Assert.AreEqual("items", member.Receiver);
        Assert.AreEqual("Add", member.Member);
        Assert.AreEqual(fact.Location, member.Location);
        Assert.AreEqual("Object", member.ReceiverType);
        Assert.AreEqual(Total.AbsoluteUri, member.ReceiverVariable?.AbsoluteUri);
        Assert.AreEqual("Long", member.Resolved);
        CollectionAssert.AreEqual(new[] { "Long" }, member.Candidates.ToArray());
        CollectionAssert.AreEqual(new[] { DeferredUseKind.Call, DeferredUseKind.Read }, member.Uses.Select(use => use.Kind).ToArray());
        CollectionAssert.AreEqual(new[] { "Integer" }, member.Uses[0].ArgumentTypes.ToArray());
    }
}
