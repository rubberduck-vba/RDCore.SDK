using RDCore.SDK.Model.Source;

namespace RDCore.SDK.Client;

/// <summary>
/// One semantic token of an answer (<strong>LSP 3.17</strong> §Semantic Tokens), decoded from the relative encoding: where it is, and what it is by the
/// platform's legend (<see cref="SemanticTokenLegend"/>).
/// </summary>
/// <param name="Line">The zero-based line.</param>
/// <param name="Character">The zero-based character of the line.</param>
/// <param name="Length">The length of the token, in characters.</param>
/// <param name="Type">The index of the token type in <see cref="SemanticTokenLegend.TokenTypes"/>.</param>
/// <param name="Modifiers">The token modifiers, as the bits of <see cref="SemanticTokenLegend.TokenModifiers"/>.</param>
public readonly record struct DecodedSemanticToken(int Line, int Character, int Length, int Type, int Modifiers);

/// <summary>
/// Decodes the <c>data</c> of an answer in LSP's relative semantic-token encoding: what a client does with the answer of
/// <c>textDocument/semanticTokens/full</c>, or with one fragment of a <see cref="Platform.Protocol.SessionSemanticTokensResult"/>.
/// </summary>
public static class SemanticTokensDecoder
{
    /// <summary>
    /// Decodes the relative encoding of an answer: five integers a token (the line and the start relative to the token before it, the length, the type and
    /// the modifiers), as <strong>LSP 3.17</strong> §Semantic Tokens defines it. The start is relative to the previous token's only on the same line, and
    /// it is the character of the line on a line that is further on.
    /// </summary>
    /// <param name="data">The <c>data</c> of the answer.</param>
    /// <returns>
    /// The tokens, in the order of the answer. Integers at the end that make less than a whole token are not decoded.
    /// </returns>
    public static IReadOnlyList<DecodedSemanticToken> Decode(IReadOnlyList<int> data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var tokens = new List<DecodedSemanticToken>(data.Count / 5);
        int line = 0, character = 0;
        for (var index = 0; index + 4 < data.Count; index += 5)
        {
            line += data[index];
            character = data[index] == 0 ? character + data[index + 1] : data[index + 1];
            tokens.Add(new DecodedSemanticToken(line, character, data[index + 2], data[index + 3], data[index + 4]));
        }

        return tokens;
    }
}
