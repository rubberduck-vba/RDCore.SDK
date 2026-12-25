using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Platform.Protocol;
using System.Text.Json;

namespace RDCore.Tests.Model.AST;

/// <summary>
/// An <c>As</c> clause says where its names are written: its type's, each part of its qualifier's and the constant's of a fixed length
/// (<strong>MS-VBAL §5.2.3.1.4</strong>). A place that was not given is absent, on both ends of the wire.
/// </summary>
[TestClass]
public sealed class AsTypeExpressionNodeTests
{
    private const int Line = 3;

    private static readonly Uri Module = new("file:///c:/ws/Module1.bas");

    private static SourceRange On(int line, int start, int length) => new(line, start, line, start + length);

    // a clause at column 6 of its line, as in `Dim a As Long`.
    private static AsTypeExpressionNode Clause(string typeName, string? qualifier = null, SourceRange? range = null, string? fixedLength = null)
        => new(new SyntaxNodeId("m", [2, 0]), new SourceLocation(Module, range ?? On(Line, 6, 40)), typeName, qualifier, FixedLength: fixedLength);

    // how each clause a parser reads is built, by what is written.
    private static AsTypeExpressionNode Written(string source) => source switch
    {
        "As Long" => Clause("Long") with { NameRange = On(Line, 9, 4) },
        "As New Ship" => new AsTypeExpressionNode(new SyntaxNodeId("m", [2, 0]), new SourceLocation(Module, On(Line, 6, 11)), "Ship", AsAutoObject: true)
        {
            NameRange = On(Line, 13, 4),
        },
        "As Ship()" => new AsTypeExpressionNode(new SyntaxNodeId("m", [2, 0]), new SourceLocation(Module, On(Line, 6, 9)), "Ship", IsArrayDef: true)
        {
            NameRange = On(Line, 9, 4),
        },
        "As [Long]" => Clause("Long") with { NameRange = On(Line, 9, 6) },
        "As [My Lib].[Some Class]" => Clause("[Some Class]", "[My Lib]") with { NameRange = On(Line, 18, 12), QualifierRanges = [On(Line, 9, 8)] },
        "As Proof.Shapes.Point" => Clause("Point", "Proof.Shapes") with
        {
            NameRange = On(Line, 22, 5),
            QualifierRanges = [On(Line, 9, 5), On(Line, 15, 6)],
        },
        "As Proof. _ / Point" => Clause("Point", "Proof", new SourceRange(Line, 6, Line + 1, 9)) with
        {
            NameRange = On(Line + 1, 4, 5),
            QualifierRanges = [On(Line, 9, 5)],
        },
        "As String * 5" => Clause("String", fixedLength: "5") with { NameRange = On(Line, 9, 6) },
        "As String * Size" => Clause("String", fixedLength: "Size") with { NameRange = On(Line, 9, 6), FixedLengthRange = On(Line, 18, 4) },
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };

    private static IEnumerable<object?[]> Sources()
    {
        yield return ["As Long", On(Line, 9, 4), null, null];
        yield return ["As New Ship", On(Line, 13, 4), null, null];
        yield return ["As Ship()", On(Line, 9, 4), null, null];
        yield return ["As [Long]", On(Line, 9, 6), null, null];
        yield return ["As [My Lib].[Some Class]", On(Line, 18, 12), new[] { On(Line, 9, 8) }, null];
        yield return ["As Proof.Shapes.Point", On(Line, 22, 5), new[] { On(Line, 9, 5), On(Line, 15, 6) }, null];
        yield return ["As Proof. _ / Point", On(Line + 1, 4, 5), new[] { On(Line, 9, 5) }, null];
        yield return ["As String * 5", On(Line, 9, 6), null, null];
        yield return ["As String * Size", On(Line, 9, 6), null, On(Line, 18, 4)];
    }

    private static void AssertPlaces(AsTypeExpressionNode clause, SourceRange? name, SourceRange[]? qualifier, SourceRange? fixedLength)
    {
        Assert.AreEqual(name, clause.NameRange);
        Assert.AreEqual(fixedLength, clause.FixedLengthRange);
        if (qualifier is null)
        {
            Assert.IsNull(clause.QualifierRanges);
        }
        else
        {
            CollectionAssert.AreEqual(qualifier, clause.QualifierRanges?.ToArray());
        }
    }

    // the wire between the parse server and the language server (PlatformJson).
    private static AsTypeExpressionNode Sent(AsTypeExpressionNode clause)
        => (AsTypeExpressionNode)PlatformJson.Deserialize<SyntaxNode>(PlatformJson.Serialize<SyntaxNode>(clause));

    [TestMethod]
    [DynamicData(nameof(Sources))]
    public void AClause_SaysWhereItsNamesAreWritten_OnBothEndsOfTheWire(string source, SourceRange name, SourceRange[]? qualifier, SourceRange? fixedLength)
    {
        var written = Written(source);
        AssertPlaces(written, name, qualifier, fixedLength);

        var read = Sent(written);
        AssertPlaces(read, name, qualifier, fixedLength);
        Assert.AreEqual((written.TypeName, written.QualifierName, written.FixedLength, written.AsAutoObject, written.IsArrayDef),
            (read.TypeName, read.QualifierName, read.FixedLength, read.AsAutoObject, read.IsArrayDef));
    }

    // what an earlier parser sent has none of the members; another sender may write each as null.
    [TestMethod]
    [DataRow("", DisplayName = "the members are missing")]
    [DataRow(",\"NameRange\":null,\"QualifierRanges\":null,\"FixedLengthRange\":null", DisplayName = "the members are null")]
    [DataRow(",\"QualifierRanges\":[]", DisplayName = "an empty list of parts")]
    public void AClauseSentWithoutItsPlaces_HasNone(string members)
    {
        var json = """
            {"$nodes":[{"$type":"AsTypeExpression","TypeName":"Point","QualifierName":"Shapes","AsAutoObject":false,"IsArrayDef":false,"FixedLength":"Size",
            "Inputs":[],"Identity":{"DocumentUri":"m","Lineage":[2,0]},"SourceLocation":{"Uri":"file:///c:/ws/Module1.bas","Range":[3,6,3,21]},"Children":[]
            """ + members + """}],"$root":0}""";

        var read = (AsTypeExpressionNode)PlatformJson.Deserialize<SyntaxNode>(json);

        Assert.AreEqual(("Point", "Shapes", "Size"), (read.TypeName, read.QualifierName, read.FixedLength));
        AssertPlaces(read, null, null, null);
    }

    [TestMethod]
    public void AClauseBuiltWithoutItsPlaces_HasNone_AndSendsNoMemberForThem()
    {
        var clause = Clause("Point", "Shapes", fixedLength: "Size");

        AssertPlaces(clause, null, null, null);
        var json = PlatformJson.Serialize<SyntaxNode>(clause);
        foreach (var member in new[] { nameof(clause.NameRange), nameof(clause.QualifierRanges), nameof(clause.FixedLengthRange) })
        {
            Assert.DoesNotContain(member, json);
        }
    }

    // the node keeps an ordinary range in less room than another: each kind is given back as it was given, at the edges of the first too.
    [TestMethod]
    [DataRow(0, 0, 0, 1, DisplayName = "the first character of the module")]
    [DataRow(1048575, 4095, 1048575, 69630, DisplayName = "the last line, character and length")]
    [DataRow(1048576, 3, 1048576, 7, DisplayName = "a line past the last")]
    [DataRow(3, 4096, 3, 4100, DisplayName = "a character past the last")]
    [DataRow(3, 0, 3, 65536, DisplayName = "a length past the last")]
    [DataRow(3, 9, 4, 12, DisplayName = "two lines")]
    [DataRow(3, 9, 3, 9, DisplayName = "no character")]
    public void ANameRange_IsGivenBackAsItWasGiven(int startLine, int startCharacter, int endLine, int endCharacter)
    {
        var range = new SourceRange(startLine, startCharacter, endLine, endCharacter);
        var length = On(Line, 18, 4);

        var clause = Clause("Point", "Shapes", fixedLength: "Size") with { NameRange = range, QualifierRanges = [On(Line, 9, 6)], FixedLengthRange = length };

        AssertPlaces(clause, range, [On(Line, 9, 6)], length);
        AssertPlaces(clause with { NameRange = On(Line, 9, 5) }, On(Line, 9, 5), [On(Line, 9, 6)], length);
        AssertPlaces(clause with { NameRange = null }, null, [On(Line, 9, 6)], length);
    }

    // the range is the document's, whatever else is replaced with it and in any order.
    [TestMethod]
    public void ANameRange_StaysWhereItIs_WhenTheClauseIsGivenAnotherLocation()
    {
        var elsewhere = new SourceLocation(Module, On(8, 0, 20));

        var clause = Written("As Proof.Shapes.Point") with { NameRange = On(8, 16, 5), SourceLocation = elsewhere, TypeName = "Pt" };

        Assert.AreEqual(On(8, 16, 5), clause.NameRange);
    }

    [TestMethod]
    [DataRow("As Long")]
    [DataRow("As Proof.Shapes.Point")]
    [DataRow("As Proof. _ / Point")]
    [DataRow("As String * Size")]
    public void TwoClausesWrittenTheSame_AreEqual(string source)
    {
        var (one, other) = (Written(source), Written(source));

        Assert.AreEqual(one, other);
        Assert.AreEqual(one.GetHashCode(), other.GetHashCode());
    }

    [TestMethod]
    public void AClauseWhosePlacesAreTakenAway_IsTheClauseWithoutThem()
    {
        var placed = Written("As Proof.Shapes.Point") with { FixedLengthRange = On(Line, 30, 4) };

        Assert.AreEqual(Clause("Point", "Proof.Shapes"), placed with { NameRange = null, QualifierRanges = [], FixedLengthRange = null });
    }

    [TestMethod]
    public void TwoClauses_ThatDifferByOnePlace_AreNotEqual()
    {
        var clause = Written("As Proof.Shapes.Point") with { FixedLength = "Size", FixedLengthRange = On(Line, 30, 4) };

        Assert.AreNotEqual(clause, clause with { NameRange = On(Line, 23, 5) });
        Assert.AreNotEqual(clause, clause with { NameRange = On(Line, 22, 6) });
        Assert.AreNotEqual(clause, clause with { NameRange = null });
        Assert.AreNotEqual(clause, clause with { QualifierRanges = [On(Line, 9, 5), On(Line, 16, 6)] });
        Assert.AreNotEqual(clause, clause with { QualifierRanges = [On(Line, 9, 5)] });
        Assert.AreNotEqual(clause, clause with { FixedLengthRange = On(Line, 31, 4) });
    }

    // the parts are the clause's own: the list they were given in can change afterwards.
    [TestMethod]
    public void TheQualifierRanges_AreACopy()
    {
        var given = new List<SourceRange> { On(Line, 9, 5) };
        var clause = Clause("Point", "Proof") with { QualifierRanges = given };

        given.Clear();

        Assert.HasCount(1, clause.QualifierRanges!);
    }

    // a program's fingerprint is written with these: a line inserted above a declaration must leave it the same.
    [TestMethod]
    public void WrittenWithoutLocations_AClauseSaysNothingOfItsPlaces()
    {
        var clause = Clause("Point", "Proof.Shapes", fixedLength: "Size");
        var placed = clause with { NameRange = On(Line, 22, 5), QualifierRanges = [On(Line, 9, 5), On(Line, 15, 6)], FixedLengthRange = On(Line, 30, 4) };

        foreach (var options in new[] { SyntaxNodeJson.LocationFreeOptions, SyntaxNodeJson.HeaderOptions })
        {
            Assert.AreEqual(JsonSerializer.Serialize<SyntaxNode>(clause, options), JsonSerializer.Serialize<SyntaxNode>(placed, options));
        }
    }
}
