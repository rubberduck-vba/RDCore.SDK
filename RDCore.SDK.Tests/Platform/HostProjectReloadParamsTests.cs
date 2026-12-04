using Newtonsoft.Json.Linq;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Platform.Components;
using RDCore.SDK.Workspace;

namespace RDCore.Tests.Platform;

/// <summary>
/// <c>rdcore/host/project/reload</c> carries the language the language server decided for the project, or none, which keeps the project's current one.
/// </summary>
[TestClass]
public sealed class HostProjectReloadParamsTests
{
    private static readonly Uri Root = new("file:///C:/Projects/Probe/");

    [TestMethod]
    public void TheLanguage_IsReadBackFromTheWire()
    {
        var onTheWire = JToken.FromObject(new HostProjectReloadParams { WorkspaceRoot = Root, Language = "vb6" });

        var read = onTheWire.ToObject<HostProjectReloadParams>()!;

        Assert.AreEqual("vb6", read.Language);
        Assert.AreEqual(Root, read.WorkspaceRoot);
    }

    [TestMethod]
    public void TheKnownModules_AreReadBackFromTheWire_EachFileWithItsModulesAndTheirKinds()
    {
        var known = new Dictionary<string, IReadOnlyList<DeclaredModule>>
        {
            ["Foo.cls"] = [new DeclaredModule("Foo", ModuleType.ClassModule, IsBlock: false)],
            ["Blocks.bas"] =
            [
                new DeclaredModule("Blocks", ModuleType.StdModule, IsBlock: false),
                new DeclaredModule("Bar", ModuleType.ClassModule, IsBlock: true) { IsPartial = true, IsCreatable = true },
            ],
        };
        var onTheWire = JToken.FromObject(new HostProjectReloadParams { WorkspaceRoot = Root, KnownModules = known });

        var read = onTheWire.ToObject<HostProjectReloadParams>()!.KnownModules;

        Assert.IsNotNull(read);
        CollectionAssert.AreEquivalent(known.Keys.ToList(), read.Keys.ToList());
        foreach (var (file, modules) in known)
        {
            CollectionAssert.AreEqual(modules.ToList(), read[file].ToList(), file);
        }
    }

    [TestMethod]
    public void ARequestOfNoKnownModules_ReadsEveryFileFromDisk()
        => Assert.IsNull(JObject.Parse("{ \"workspaceRoot\": \"file:///C:/Projects/Probe/\" }").ToObject<HostProjectReloadParams>()!.KnownModules);

    [TestMethod]
    public void ARequestOfNoLanguage_KeepsTheCurrentOne()
        => Assert.IsNull(JObject.Parse("{ \"workspaceRoot\": \"file:///C:/Projects/Probe/\" }").ToObject<HostProjectReloadParams>()!.Language);
}
