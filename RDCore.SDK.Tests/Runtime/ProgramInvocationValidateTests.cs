using System.Globalization;
using System.Text.Json.Nodes;
using RDCore.SDK.Runtime.Hosting;

namespace RDCore.Tests.Runtime;

/// <summary>
/// <see cref="ProgramInvocation.Validate"/>: what a host got wrong in the shape of an invocation is refused with the name of the call or the parameter,
/// before any machine looks at a program, and a well-formed invocation passes.
/// </summary>
[TestClass]
public sealed class ProgramInvocationValidateTests
{
    private static ProgramInvocation Invocation() => new("Module", "Run", new Dictionary<string, JsonNode?>());

    // the one argument a call is given, when it is given any.
    private static ProgramCall Call(string name, string? procedure = "Make", bool machineHeld = false, ProgramArgument? arguments = null)
        => new(name, "Services", procedure, arguments is null ? [] : [arguments], machineHeld);

    private static void AssertRefused(ProgramInvocation invocation, string named)
    {
        var refused = Assert.ThrowsExactly<ArgumentException>(invocation.Validate);

        Assert.AreEqual("invocation", refused.ParamName);
        StringAssert.Contains(refused.Message, named);
    }

    [TestMethod]
    public void AnInvocationWithNothingBesidesTheProcedure_IsValid() => Invocation().Validate();

    [TestMethod]
    public void AWellFormedInvocation_IsValid()
    {
        var invocation = Invocation() with
        {
            Calls = [Call("clock"), Call("store", arguments: new ProgramCallArgument("Clock", "clock")), Call("ticker", procedure: null)],
            ProcedureArguments = [new ProgramCallArgument("Store", "store")],
            Guards = [Call("guard", arguments: new ProgramCallArgument("Clock", "clock"))],
            Factory = new ProgramFactoryCall("Create", [new ProgramCallArgument("Clock", "clock")]),
            BeforeProcedure = new ProgramHookCall("IBefore", "OnRequest", [new ProgramCallArgument("Clock", "clock")]),
            OnError = new ProgramHookCall("IOnError", "OnError", [new ProgramErrorArgument("N", ProgramErrorPart.Number)]),
            ResultCalls = [Call("answer", arguments: new ProgramResultArgument("Value"))],
        };

        invocation.Validate();
    }

    [TestMethod]
    public void TwoCallsOfOneName_AreRefused_WhateverTheListsTheyAreIn()
    {
        AssertRefused(Invocation() with { Calls = [Call("clock"), Call("clock")] }, "clock");
        AssertRefused(Invocation() with { Calls = [Call("clock")], Guards = [Call("clock")] }, "clock");
        AssertRefused(Invocation() with { Guards = [Call("guard")], ResultCalls = [Call("guard")] }, "guard");
    }

    [TestMethod]
    public void TwoCallsOfNamesThatDifferOnlyInCase_AreTwoCalls()
        => (Invocation() with { Calls = [Call("clock"), Call("Clock")] }).Validate();

    [TestMethod]
    public void AnArgumentThatNamesALaterCall_IsRefused()
        => AssertRefused(Invocation() with { Calls = [Call("store", arguments: new ProgramCallArgument("Clock", "clock")), Call("clock")] }, "clock");

    [TestMethod]
    public void AnArgumentThatNamesNoCall_IsRefused_WhereverItIs()
    {
        var absent = new ProgramCallArgument("Clock", "absent");

        AssertRefused(Invocation() with { Calls = [Call("store", arguments: absent)] }, "absent");
        AssertRefused(Invocation() with { ProcedureArguments = [absent] }, "absent");
        AssertRefused(Invocation() with { Factory = new ProgramFactoryCall("Create", [absent]) }, "absent");
        AssertRefused(Invocation() with { BeforeProcedure = new ProgramHookCall("I", "M", [absent]) }, "absent");
        AssertRefused(Invocation() with { OnError = new ProgramHookCall("I", "M", [absent]) }, "absent");
        AssertRefused(Invocation() with { Guards = [Call("guard", arguments: absent)] }, "absent");
        AssertRefused(Invocation() with { ResultCalls = [Call("answer", arguments: absent)] }, "absent");
    }

    [TestMethod]
    public void AGuardOrAResultCallThatIsMachineHeld_IsRefused()
    {
        AssertRefused(Invocation() with { Guards = [Call("guard", machineHeld: true)] }, "guard");
        AssertRefused(Invocation() with { ResultCalls = [Call("answer", machineHeld: true)] }, "answer");
    }

    [TestMethod]
    public void AGuardOrAResultCallWithNoProcedure_IsRefused()
    {
        AssertRefused(Invocation() with { Guards = [Call("guard", procedure: null)] }, "guard");
        AssertRefused(Invocation() with { ResultCalls = [Call("answer", procedure: null)] }, "answer");
    }

    [TestMethod]
    public void ACallThatMakesAnObjectAndIsGivenArguments_IsRefused()
    {
        var given = new ProgramValueArgument("Ticks", JsonValue.Create(1));

        AssertRefused(Invocation() with { Calls = [Call("ticker", procedure: null, arguments: given)] }, "ticker");
    }

    [TestMethod]
    public void TheError_IsPassedOnlyToTheErrorHook()
    {
        var error = new ProgramErrorArgument("N", ProgramErrorPart.Number);

        AssertRefused(Invocation() with { ProcedureArguments = [error] }, "N");
        AssertRefused(Invocation() with { Calls = [Call("clock", arguments: error)] }, "N");
        AssertRefused(Invocation() with { Factory = new ProgramFactoryCall("Create", [error]) }, "N");
        AssertRefused(Invocation() with { BeforeProcedure = new ProgramHookCall("I", "M", [error]) }, "N");
        AssertRefused(Invocation() with { ResultCalls = [Call("answer", arguments: error)] }, "N");
    }

    [TestMethod]
    public void TheRunsValue_IsPassedOnlyToAResultCall()
    {
        var value = new ProgramResultArgument("V");

        AssertRefused(Invocation() with { ProcedureArguments = [value] }, "V");
        AssertRefused(Invocation() with { Calls = [Call("clock", arguments: value)] }, "V");
        AssertRefused(Invocation() with { Guards = [Call("guard", arguments: value)] }, "V");
        AssertRefused(Invocation() with { OnError = new ProgramHookCall("I", "M", [value]) }, "V");
    }

    [TestMethod]
    public void TheMessage_IsInTheCurrentUILanguage()
    {
        var (before, invocation) = (CultureInfo.CurrentUICulture, Invocation() with { Calls = [Call("clock"), Call("clock")] });
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            var english = Assert.ThrowsExactly<ArgumentException>(invocation.Validate).Message;
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-CA");
            var french = Assert.ThrowsExactly<ArgumentException>(invocation.Validate).Message;

            StringAssert.StartsWith(english, "Two calls of the invocation are named clock.");
            StringAssert.StartsWith(french, "Deux appels de l'invocation sont nommés clock.");
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}
