using RDCore.SDK.Extensibility;
using System.Reflection;
using System.Reflection.Emit;

namespace RDCore.Tests.Extensibility;

/// <summary>
/// What <c>rdc describe-ext</c> writes in an extension's manifest of the protocols its assembly declares (<see cref="ProvidesClientRequestsAttribute"/>,
/// <see cref="ExtensionInfo.ClientRequests"/>), and which prefixes an extension may take (<see cref="ClientRequestPrefixes"/>).
/// </summary>
[TestClass]
public sealed class ProvidedClientRequestsTests
{
    // an assembly of its own for each test, which says what the test gives it.
    private static Assembly AssemblyWith(params CustomAttributeBuilder[] attributes)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName($"Extension{Guid.NewGuid():N}"), AssemblyBuilderAccess.Run);
        foreach (var attribute in attributes)
        {
            assembly.SetCustomAttribute(attribute);
        }

        return assembly;
    }

    private static CustomAttributeBuilder Provides(string prefix, string[]? requests = null, string[]? clientNotifications = null,
        string[]? notifications = null)
    {
        var type = typeof(ProvidesClientRequestsAttribute);
        return new CustomAttributeBuilder(
            type.GetConstructor([typeof(string)])!,
            [prefix],
            [
                type.GetProperty(nameof(ProvidesClientRequestsAttribute.Requests))!,
                type.GetProperty(nameof(ProvidesClientRequestsAttribute.ClientNotifications))!,
                type.GetProperty(nameof(ProvidesClientRequestsAttribute.Notifications))!,
            ],
            [requests ?? [], clientNotifications ?? [], notifications ?? []]);
    }

    [TestMethod]
    public void AProtocolAnAssemblyDeclares_IsListedWithItsMethods_InTheOrderTheyAreDeclared()
    {
        var protocols = ProvidedClientRequests.Reflect(AssemblyWith(
            Provides("rdcore/test/", ["rdcore/test/discover", "rdcore/test/run"], ["rdcore/test/stop"], ["rdcore/test/result"]),
            Provides("rdcore/coverage/", ["rdcore/coverage/report"])));

        Assert.HasCount(2, protocols);
        var test = protocols.Single(protocol => protocol.Prefix == "rdcore/test/");
        CollectionAssert.AreEqual(new[] { "rdcore/test/discover", "rdcore/test/run" }, test.Requests);
        CollectionAssert.AreEqual(new[] { "rdcore/test/stop" }, test.ClientNotifications);
        CollectionAssert.AreEqual(new[] { "rdcore/test/result" }, test.Notifications);
        CollectionAssert.AreEqual(new[] { "rdcore/coverage/report" }, protocols.Single(protocol => protocol.Prefix == "rdcore/coverage/").Requests);
    }

    [TestMethod]
    public void AnAssemblyThatDeclaresNoProtocol_ListsNone()
        => Assert.IsEmpty(ProvidedClientRequests.Reflect(AssemblyWith()));

    [TestMethod]
    [DataRow("rdcore/test/", "rdcore/test/", DisplayName = "the same prefix twice")]
    [DataRow("rdcore/test/", "rdcore/test/unit/", DisplayName = "a prefix under another")]
    [DataRow("rdcore/test/unit/", "rdcore/test/", DisplayName = "a prefix over another")]
    public void TwoPrefixesOfOneAssemblyThatOverlap_AreRefused(string first, string second)
    {
        var refused = Assert.ThrowsExactly<InvalidOperationException>(
            () => ProvidedClientRequests.Reflect(AssemblyWith(Provides(first, [first + "a"]), Provides(second, [second + "b"]))));

        StringAssert.Contains(refused.Message, "overlap");
    }

    [TestMethod]
    [DataRow("rdcore/tests/run", DisplayName = "a method under another prefix that starts the same way")]
    [DataRow("rdcore/test/", DisplayName = "the prefix itself")]
    [DataRow("rdcore/cli/execute", DisplayName = "a method of the platform's own")]
    public void AMethodThatIsNotUnderItsPrefix_IsRefused(string method)
    {
        var refused = Assert.ThrowsExactly<InvalidOperationException>(
            () => ProvidedClientRequests.Reflect(AssemblyWith(Provides("rdcore/test/", ["rdcore/test/run"], notifications: [method]))));

        StringAssert.Contains(refused.Message, $"'{method}' is not under the prefix");
    }

    [TestMethod]
    [DataRow(new[] { "rdcore/test/run", "rdcore/test/run" }, new string[0], DisplayName = "a request named twice")]
    [DataRow(new[] { "rdcore/test/run" }, new[] { "rdcore/test/run" }, DisplayName = "a request that is also a notification")]
    public void AMethodNamedTwice_IsRefused(string[] requests, string[] notifications)
    {
        var refused = Assert.ThrowsExactly<InvalidOperationException>(
            () => ProvidedClientRequests.Reflect(AssemblyWith(Provides("rdcore/test/", requests, notifications: notifications))));

        StringAssert.Contains(refused.Message, "'rdcore/test/run' is named twice");
    }

    [TestMethod]
    [DataRow("rdcore/test/", DisplayName = "a segment of its own")]
    [DataRow("rdcore/test/unit/", DisplayName = "two segments of its own")]
    [DataRow("rdcore/clinic/", DisplayName = "a segment that starts as one of the platform's does")]
    public void APrefixOfItsOwn_IsOneAnExtensionMayTake(string prefix)
        => Assert.IsNull(ClientRequestPrefixes.RefusalOf(prefix));

    [TestMethod]
    [DataRow("test/", "is not of the form", DisplayName = "not under rdcore/")]
    [DataRow("rdcore/test", "is not of the form", DisplayName = "no closing slash")]
    [DataRow("rdcore/", "is not of the form", DisplayName = "no segment of its own")]
    [DataRow("rdcore//", "is not of the form", DisplayName = "an empty segment")]
    [DataRow("rdcore/test//", "is not of the form", DisplayName = "an empty segment after one of its own")]
    [DataRow("RDCore/test/", "is not of the form", DisplayName = "the root in another case")]
    [DataRow("rdcore/cli/", "overlaps the platform's own 'rdcore/cli/'", DisplayName = "the platform's own")]
    [DataRow("rdcore/workspace/test/", "overlaps the platform's own 'rdcore/workspace/'", DisplayName = "under the platform's own")]
    public void APrefixThatIsNotAnExtensionsToTake_IsRefusedWithWhy(string prefix, string why)
        => StringAssert.Contains(ClientRequestPrefixes.RefusalOf(prefix), why);

    [TestMethod]
    public void EveryPrefixOfThePlatformsOwn_IsRefusedToAnExtension()
    {
        foreach (var reserved in ClientRequestPrefixes.Reserved)
        {
            StringAssert.Contains(ClientRequestPrefixes.RefusalOf(reserved), "overlaps the platform's own", reserved);
        }
    }

    [TestMethod]
    public void AnAssemblyThatDeclaresAPrefixOfThePlatformsOwn_IsRefused()
    {
        var refused = Assert.ThrowsExactly<InvalidOperationException>(
            () => ProvidedClientRequests.Reflect(AssemblyWith(Provides("rdcore/run/", ["rdcore/run/open"]))));

        StringAssert.Contains(refused.Message, "overlaps the platform's own 'rdcore/run/'");
    }

    [TestMethod]
    [DataRow("rdcore/test/", "rdcore/test/", true)]
    [DataRow("rdcore/test/", "rdcore/test/unit/", true)]
    [DataRow("rdcore/test/unit/", "rdcore/test/", true)]
    [DataRow("rdcore/test/", "rdcore/tests/", false)]
    [DataRow("rdcore/test/", "rdcore/coverage/", false)]
    public void TwoPrefixes_OverlapWhenAMethodCouldBeUnderBoth(string prefix, string other, bool expected)
        => Assert.AreEqual(expected, ClientRequestPrefixes.Overlap(prefix, other));
}
