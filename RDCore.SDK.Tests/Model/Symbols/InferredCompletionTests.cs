using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Completion;
using System.Globalization;

namespace RDCore.Tests.Model.Symbols;

/// <summary>
/// A completion item offered because of what the name before the dot is inferred to be says so in its <c>labelDetails.description</c>, in the language of
/// the reader; any other item has no <c>labelDetails</c>.
/// </summary>
[TestClass]
public sealed class InferredCompletionTests
{
    private static readonly CompletionCandidate Member = new("Count", CompletionItemKind.Property, Detail: "Count As Long");

    [TestMethod]
    [DataRow("en", "inferred")]
    [DataRow("fr", "inféré")]
    public void AnInferredItem_SaysSoInItsLabelDetails_LeavingItsDetail(string language, string expected)
    {
        var current = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

            var item = (Member with { IsInferred = true }).ToCompletionItem();

            Assert.AreEqual(expected, item.LabelDetails?.Description);
            Assert.AreEqual("Count As Long", item.Detail);
        }
        finally
        {
            CultureInfo.CurrentUICulture = current;
        }
    }

    [TestMethod]
    public void AnItemThatIsNotInferred_HasNoLabelDetails()
        => Assert.IsNull(Member.ToCompletionItem().LabelDetails);
}
