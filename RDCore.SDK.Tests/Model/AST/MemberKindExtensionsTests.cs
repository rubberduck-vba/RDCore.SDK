using RDCore.SDK.Model.AST.Declarations;

namespace RDCore.Tests.Model.AST;

/// <summary>
/// The kinds of member that are procedures written in their module.
/// </summary>
[TestClass]
public sealed class MemberKindExtensionsTests
{
    [TestMethod]
    [DataRow(MemberKind.Procedure, true)]
    [DataRow(MemberKind.Function, true)]
    [DataRow(MemberKind.PropertyGet, true)]
    [DataRow(MemberKind.PropertyLet, true)]
    [DataRow(MemberKind.PropertySet, true)]
    [DataRow(MemberKind.ExternalProcedure, false, DisplayName = "a Declare Sub")]
    [DataRow(MemberKind.ExternalFunction, false, DisplayName = "a Declare Function")]
    [DataRow(MemberKind.Event, false)]
    [DataRow(MemberKind.Enum, false)]
    [DataRow(MemberKind.ModuleField, false)]
    [DataRow(MemberKind.UserDefinedType, false)]
    [DataRow(MemberKind.UserDefinedTypeField, false)]
    public void AMemberKind_IsAProcedure_WhenItsMemberHasABodyInTheModule(MemberKind kind, bool isProcedure)
        => Assert.AreEqual(isProcedure, kind.IsProcedure());

    [TestMethod]
    [DataRow(MemberKind.PropertyGet, true)]
    [DataRow(MemberKind.PropertyLet, true)]
    [DataRow(MemberKind.PropertySet, true)]
    [DataRow(MemberKind.Procedure, false)]
    [DataRow(MemberKind.Function, false)]
    [DataRow(MemberKind.ExternalFunction, false, DisplayName = "a Declare Function")]
    [DataRow(MemberKind.Event, false)]
    [DataRow(MemberKind.ModuleField, false)]
    public void AMemberKind_IsAProperty_WhenItsMemberIsAnAccessorOfOne(MemberKind kind, bool isProperty)
        => Assert.AreEqual(isProperty, kind.IsProperty());

    [TestMethod]
    [DataRow(MemberKind.PropertyGet, 0)]
    [DataRow(MemberKind.PropertyLet, 1)]
    [DataRow(MemberKind.PropertySet, 2)]
    [DataRow(MemberKind.Procedure, null)]
    [DataRow(MemberKind.Function, null)]
    [DataRow(MemberKind.ExternalProcedure, null, DisplayName = "a Declare Sub")]
    [DataRow(MemberKind.ExternalFunction, null, DisplayName = "a Declare Function")]
    [DataRow(MemberKind.Event, null)]
    [DataRow(MemberKind.ModuleField, null)]
    public void AnAccessor_IsRankedGetThenLetThenSet_AndOtherKindsAreNot(MemberKind kind, int? rank)
        => Assert.AreEqual(rank, kind.AccessorRank());
}
