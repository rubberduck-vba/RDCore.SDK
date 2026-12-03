using RDCore.SDK.Client;

namespace RDCore.Tests.Client;

/// <summary>
/// <see cref="SemanticTokensDecoder"/>: the answer is five integers a token, and each token's line and start are relative to the token before it
/// (<strong>LSP 3.17</strong> §Semantic Tokens).
/// </summary>
[TestClass]
public sealed class SemanticTokensDecoderTests
{
    [TestMethod]
    public void TheAnswer_IsFiveIntegersATokenAndEachIsRelativeToTheOneBefore()
    {
        var tokens = SemanticTokensDecoder.Decode([0, 0, 3, 0, 0, 0, 4, 1, 5, 0, 2, 2, 5, 3, 0]);

        CollectionAssert.AreEqual(
            new[]
            {
                new DecodedSemanticToken(0, 0, 3, 0, 0),
                new DecodedSemanticToken(0, 4, 1, 5, 0),
                new DecodedSemanticToken(2, 2, 5, 3, 0),
            },
            tokens.ToArray());
    }

    [TestMethod]
    public void TheStartOfAToken_OnALaterLine_IsTheCharacterOfThatLine()
    {
        var tokens = SemanticTokensDecoder.Decode([0, 6, 1, 0, 0, 1, 2, 1, 0, 0, 0, 3, 1, 0, 0]);

        CollectionAssert.AreEqual(new[] { 6, 2, 5 }, tokens.Select(token => token.Character).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 1, 1 }, tokens.Select(token => token.Line).ToArray());
    }

    [TestMethod]
    public void TheModifiersAndTheType_AreTakenAsTheyAre()
        => Assert.AreEqual(new DecodedSemanticToken(0, 1, 2, 7, 9), SemanticTokensDecoder.Decode([0, 1, 2, 7, 9]).Single());

    [TestMethod]
    public void AnAnswerThatIsNotWholeTokens_IsDecodedAsFarAsItGoes()
        => Assert.HasCount(1, SemanticTokensDecoder.Decode([0, 0, 3, 0, 0, 1, 2]));

    [TestMethod]
    public void AnAnswerWithNoToken_IsEmpty()
        => Assert.IsEmpty(SemanticTokensDecoder.Decode([]));

    [TestMethod]
    public void NoAnswer_IsRefused()
        => Assert.ThrowsExactly<ArgumentNullException>(() => SemanticTokensDecoder.Decode(null!));
}
