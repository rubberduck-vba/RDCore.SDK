using RDCore.SDK.Model.AST;
using RDCore.SDK.Platform.Components;
using RDCore.SDK.Platform.Protocol;
using System.Text.Json.Nodes;

namespace RDCore.Tests.Platform;

/// <summary>
/// The arguments of a run and its time limit travel from the language server to the environment host: the arguments in the request's payload, the limit
/// on the request.
/// </summary>
[TestClass]
public sealed class HostExecuteArgumentsWireTests
{
    private static readonly Uri Document = new("file:///work/Calc.bas");

    [TestMethod]
    public void ARunsArguments_AreReadBackFromThePayloadAsTheyWereWritten()
    {
        var payload = new HostExecutePayload(Document, new ModuleParseResult())
        {
            Arguments = new Dictionary<string, JsonNode?> { ["a"] = 2, ["names"] = new JsonArray("x", "y"), ["missing"] = null },
        };

        var read = PlatformJson.Deserialize<HostExecutePayload>(PlatformJson.Serialize(payload));

        Assert.AreEqual("""{"a":2,"names":["x","y"],"missing":null}""", new JsonObject(read.Arguments!.Select(
            argument => KeyValuePair.Create(argument.Key, argument.Value?.DeepClone()))).ToJsonString());
    }

    [TestMethod]
    public void ARunsTimeLimit_CrossesTheWire_AndARunWithNoneHasNone()
    {
        var limited = Wire.RoundTrip(new HostExecuteParams { EntryPoint = "Spin", RunningTimeLimit = TimeSpan.FromSeconds(30) });
        var unlimited = Wire.RoundTrip(new HostExecuteParams { EntryPoint = "Spin" });

        Assert.AreEqual(TimeSpan.FromSeconds(30), limited.RunningTimeLimit);
        Assert.IsNull(unlimited.RunningTimeLimit);
    }
}
