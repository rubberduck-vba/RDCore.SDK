using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Runtime.Libraries;

namespace RDCore.Tests.Runtime.Libraries;

/// <summary>
/// The key a member of a library carries as <see cref="SymbolProperties.ExternalTarget"/>, read back (<see cref="LibrarySymbolReader.TryParseExternalTarget"/>)
/// as the reader wrote it, and a key in another format refused.
/// </summary>
[TestClass]
public sealed class ExternalLibraryTargetTests
{
    private static readonly Uri Root = new("file:///c:/ws/");

    private static readonly string Library = $$"""
        {
          "formatVersion": {{LibraryJson.CurrentFormatVersion}},
          "name": "Acme",
          "classes": [
            {
              "name": "Widget",
              "members": [
                { "name": "Resize", "parameters": [ { "name": "Width", "type": "Long" } ] },
                { "name": "Caption", "kind": "propertyGet", "type": "String" },
                { "name": "Caption", "kind": "propertyLet", "parameters": [ { "name": "RHS", "type": "String" } ] },
                { "name": "Parent", "kind": "propertySet", "parameters": [ { "name": "RHS", "type": "Widget" } ] }
              ]
            }
          ],
          "modules": [ { "name": "Factory", "members": [ { "name": "Make", "type": "Widget" } ] } ]
        }
        """;

    [TestMethod]
    public void EveryMemberOfALibrary_IsReadBackFromTheKeyItsReaderWrote()
    {
        var targets = new LibrarySymbolReader(Root).Read([LibraryJson.Read(Library)])
            .SelectMany(symbol => symbol is VBClassModuleSymbol { Members: var members } ? [.. members] : new[] { symbol })
            .Select(symbol => symbol.GetProperty(SymbolProperties.ExternalTarget))
            .OfType<string>()
            .Select(key => LibrarySymbolReader.TryParseExternalTarget(key, out var target) ? target : null)
            .ToArray();

        CollectionAssert.AreEquivalent(new[]
        {
            new ExternalLibraryTarget("Acme", "Widget", "Resize", ExternalTargetKind.Method),
            new ExternalLibraryTarget("Acme", "Widget", "Caption", ExternalTargetKind.Get),
            new ExternalLibraryTarget("Acme", "Widget", "Caption", ExternalTargetKind.Let),
            new ExternalLibraryTarget("Acme", "Widget", "Parent", ExternalTargetKind.Set),
            new ExternalLibraryTarget("Acme", "Factory", "Make", ExternalTargetKind.Method),
        }, targets);
    }

    // the names of a member and of its owner have no '.', so a library's name is everything before them.
    [TestMethod]
    public void ALibraryWhoseNameHasDots_IsTheKeyBeforeItsOwner()
    {
        Assert.IsTrue(LibrarySymbolReader.TryParseExternalTarget("Acme.Web.Results.Ok/method", out var target));

        Assert.AreEqual(new ExternalLibraryTarget("Acme.Web", "Results", "Ok", ExternalTargetKind.Method), target);
    }

    [TestMethod]
    [DataRow(null, DisplayName = "no key")]
    [DataRow("", DisplayName = "empty")]
    [DataRow("Acme.Factory.Make", DisplayName = "no kind")]
    [DataRow("Acme.Factory.Make/call", DisplayName = "a kind the reader does not write")]
    [DataRow("Acme.Factory.Make/Method", DisplayName = "a kind written in another case")]
    [DataRow("Factory.Make/method", DisplayName = "no library")]
    [DataRow(".Factory.Make/method", DisplayName = "an empty library")]
    [DataRow("Acme..Make/method", DisplayName = "an empty owner")]
    [DataRow("Acme.Factory./method", DisplayName = "an empty member")]
    [DataRow("/method", DisplayName = "a kind alone")]
    public void AKeyNotInTheReadersFormat_IsNoTarget(string? key)
    {
        Assert.IsFalse(LibrarySymbolReader.TryParseExternalTarget(key, out var target));

        Assert.IsNull(target);
    }

    [TestMethod]
    public void ATarget_IsALibrarysMember_ByTheLibrarysNameInAnyCase()
    {
        var target = new ExternalLibraryTarget("Acme", "Factory", "Make", ExternalTargetKind.Method);

        Assert.IsTrue(target.Is("ACME"));
        Assert.IsFalse(target.Is("Acm"));
    }
}
