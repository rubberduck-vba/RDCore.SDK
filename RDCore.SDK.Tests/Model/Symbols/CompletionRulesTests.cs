using RDCore.SDK.Model.Symbols.Completion;

namespace RDCore.Tests.Model.Symbols;

/// <summary>
/// <see cref="CompletionRules.IsWordRequired"/>: a space opens a list only where the statement cannot end, and goes on with one of a short list of words or names.
/// </summary>
[TestClass]
public sealed class CompletionRulesTests
{
    [TestMethod]
    [DataRow("Dim x As ")]
    [DataRow("Name As ")]
    [DataRow("Private Sub Foo(ByVal a As ")]
    [DataRow("Set x = New ")]
    [DataRow("Exit ")]
    [DataRow("exit ")]
    [DataRow("x = 1: Exit ")]
    [DataRow("GoTo ")]
    [DataRow("GoSub ")]
    [DataRow("Implements ")]
    [DataRow("RaiseEvent ")]
    [DataRow("Select ")]
    [DataRow("Option ")]
    [DataRow("Option Compare ")]
    [DataRow("Option Private ")]
    [DataRow("On Error ")]
    [DataRow("On Error GoTo ")]
    [DataRow("On Error Resume ")]
    [DataRow("For Each x ")]
    [DataRow("Open \"f\" For ")]
    [DataRow("If TypeOf x Is ")]
    [DataRow("Property ")]
    [DataRow("Public Property ")]
    [DataRow("Friend Property ")]
    [DataRow("Declare ")]
    [DataRow("Private Declare ")]
    [DataRow("Declare PtrSafe ")]
    [DataRow("Public Declare PtrSafe ")]
    public void IsWordRequired_IsTrue_WhereTheStatementCannotEnd(string line)
    {
        Assert.IsTrue(CompletionRules.IsWordRequired(CompletionSite.Read(line)), line);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("Dim")]
    [DataRow("Dim ")]
    [DataRow("Dim x ")]
    [DataRow("Public ")]
    [DataRow("Do ")]
    [DataRow("Loop ")]
    [DataRow("Resume ")]
    [DataRow("End ")]
    [DataRow("Case ")]
    [DataRow("For ")]
    [DataRow("For Each ")]
    [DataRow("ReDim ")]
    [DataRow("If ")]
    [DataRow("x = ")]
    [DataRow("x = 1 ")]
    [DataRow("On ")]
    [DataRow("On x ")]
    [DataRow("Dim x As Long ")]
    [DataRow("Public Property Get ")]
    [DataRow("Exit Sub ")]
    [DataRow("Option Explicit ")]
    [DataRow("Open \"f\" ")]
    [DataRow("Dim x As Lo")]
    [DataRow("Exit S")]
    [DataRow("Dim x As \"")]
    [DataRow("Dim x As ' ")]
    [DataRow("x.")]
    [DataRow("Dim x As VBA.")]
    [DataRow("Set x = New VBA.")]
    [DataRow("Open p For Output As ")]
    [DataRow("x = 1: Open p For Output As ")]
    [DataRow("Name a As ")]
    [DataRow("If x Is ")]
    public void IsWordRequired_IsFalse_ElsewhereAndWhereAWordIsBeingTyped(string line)
    {
        Assert.IsFalse(CompletionRules.IsWordRequired(CompletionSite.Read(line)), line);
    }
}
