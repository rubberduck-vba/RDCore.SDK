using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Complex;

namespace RDCore.Tests.Model.Types;

/// <summary>
/// Characterization matrix for <see cref="VBClassType.FromClassModule"/> — a class's own default
/// interface is its <c>Public</c>, implicitly-public, and <c>Friend</c> members (RDCore only ever
/// composes one project at a time, so <c>Friend</c> is visible to anything resolving against a given
/// composition); only <c>Private</c> members are never reached through a member-access expression
/// typed against the class itself.
/// </summary>
[TestClass]
public sealed class VBClassTypeTests
{
    private static readonly Uri Root = new("file://rdcore-test");
    private static readonly SourceRange R = SourceRange.Empty;

    private static VBClassModuleSymbol ClassModule() => new(Root, Root, "Widget");

    private static VBInstanceFieldVariableMemberSymbol Field(Uri moduleUri, string name, AccessModifier access)
        => new(Root, moduleUri, name, R, R, VBLongType.TypeInfo, access);

    private static VBPropertyGetMemberSymbol Get(string name, AccessModifier access = AccessModifier.Public)
        => new(Root, ClassModule().Uri, ScopeKind.Instance, name, R, R, access);

    private static VBPropertyLetMemberSymbol Let(string name, AccessModifier access = AccessModifier.Public)
        => new(Root, ClassModule().Uri, name, ScopeKind.Instance, SymbolKindExt.Property, VBVoidType.TypeInfo, R, R, access);

    private static VBPropertySetMemberSymbol Set(string name)
        => new(Root, ClassModule().Uri, name, ScopeKind.Instance, SymbolKindExt.Property, VBVoidType.TypeInfo, R, R, AccessModifier.Public);

    private static VBTypeMemberSymbol Marked(VBTypeMemberSymbol member)
        => (VBTypeMemberSymbol)member.With(SymbolProperties.UserMemId, WellKnownDispIds.Value);

    private static VBClassType TypeOf(params VBTypeMemberSymbol[] members)
        => VBClassType.FromClassModule(ClassModule() with { Members = [.. members] });

    [TestMethod]
    public void ADefaultPropertyWithOnlyALet_HasAccessors_AndNoDefaultMember()
    {
        var let = Marked(Let("Value"));

        var classType = TypeOf(Let("Other"), let);

        Assert.IsNull(classType.DefaultMember);
        CollectionAssert.AreEqual(new[] { let }, classType.DefaultAccessors.ToArray());
    }

    [TestMethod]
    public void ADefaultPropertyWithOnlyASet_HasAccessors()
    {
        var set = Marked(Set("Value"));

        CollectionAssert.AreEqual(new[] { set }, TypeOf(set).DefaultAccessors.ToArray());
    }

    [TestMethod]
    public void TheAccessorsOfTheMarkedName_BelongToIt_WhenOneAloneIsMarked()
    {
        var get = Get("Item");
        var let = Marked(Let("item"));
        var set = Set("ITEM");

        var classType = TypeOf(get, let, set, Get("Count"));

        CollectionAssert.AreEqual(new VBTypeMemberSymbol[] { get, let, set }, classType.DefaultAccessors.ToArray());
    }

    [TestMethod]
    public void AFriendAccessorOfTheDefaultProperty_IsOneOfThem()
    {
        var get = Marked(Get("Value"));
        var let = Let("Value", AccessModifier.Friend);

        var classType = TypeOf(get, let);

        CollectionAssert.AreEqual(new VBTypeMemberSymbol[] { get, let }, classType.DefaultAccessors.ToArray());
    }

    [TestMethod]
    public void ANonPublicMarkedAccessor_MakesNoDefaultProperty()
        => Assert.IsEmpty(TypeOf(Marked(Let("Value", AccessModifier.Private)), Marked(Let("Other", AccessModifier.Friend))).DefaultAccessors);

    [TestMethod]
    public void ADefaultField_IsItsOwnAccessor()
    {
        var field = Marked(Field(ClassModule().Uri, "Value", AccessModifier.Public));

        CollectionAssert.AreEqual(new[] { field }, TypeOf(field).DefaultAccessors.ToArray());
    }

    [TestMethod]
    public void OfTwoMarkedNames_TheAccessorsAreThoseOfTheMemberThatIsRead()
    {
        var get = Marked(Get("Second"));

        var classType = TypeOf(Marked(Let("First")), get);

        CollectionAssert.AreEqual(new[] { get }, classType.DefaultAccessors.ToArray());
    }

    [TestMethod]
    public void OfTwoMarkedNamesNeitherRead_TheFirstIsTheDefaultProperty()
    {
        var first = Marked(Let("First"));

        CollectionAssert.AreEqual(new[] { first }, TypeOf(first, Marked(Let("Second"))).DefaultAccessors.ToArray());
    }

    [TestMethod]
    public void AMarkedEvent_IsNoDefaultProperty()
    {
        var changed = new VBEventMemberSymbol(Root, ClassModule().Uri, "Changed", ScopeKind.Instance, R, R, AccessModifier.Public);
        var let = Marked(Let("Value"));
        var sameName = new VBEventMemberSymbol(Root, ClassModule().Uri, "Value", ScopeKind.Instance, R, R, AccessModifier.Public);

        CollectionAssert.AreEqual(new[] { let }, TypeOf(Marked(changed), let, sameName).DefaultAccessors.ToArray());
    }

    [TestMethod]
    public void WithoutAMarkedMember_ThereAreNoDefaultAccessors()
        => Assert.IsEmpty(TypeOf(Get("Value"), Let("Value")).DefaultAccessors);

    [TestMethod]
    public void TheDefaultPropertyOfAnImplementedInterface_IsNotTheClasss()
    {
        var iWidget = new VBClassModuleSymbol(Root, Root, "IWidget") { Members = [Marked(Let("Value"))] };
        var classModule = ClassModule() with { ImplementedInterfaces = [iWidget], Members = [Marked(Let("IWidget_Value", AccessModifier.Private))] };

        var classType = VBClassType.FromClassModule(classModule);

        Assert.IsEmpty(classType.DefaultAccessors);
        Assert.HasCount(1, classType.Supertypes.OfType<VBClassType>().Single(supertype => supertype.Name == "IWidget").DefaultAccessors);
    }

    [TestMethod]
    public void TheDefaultAccessors_AreThoseOfTheMembersTheTypeHas()
    {
        var classType = TypeOf(Marked(Let("Value")));
        var set = Marked(Set("Other"));

        CollectionAssert.AreEqual(new[] { set }, ((VBClassType)classType.WithMembers([set])).DefaultAccessors.ToArray());
    }

    [TestMethod]
    public void ExcludesOnlyPrivateMembers()
    {
        var classModule = ClassModule();
        var populated = classModule with
        {
            Members =
            [
                Field(classModule.Uri, "PublicField", AccessModifier.Public),
                Field(classModule.Uri, "ImplicitField", AccessModifier.Implicit),
                Field(classModule.Uri, "PrivateField", AccessModifier.Private),
                Field(classModule.Uri, "FriendField", AccessModifier.Friend),
            ],
        };

        var classType = VBClassType.FromClassModule(populated);

        Assert.HasCount(3, classType.Members);
        Assert.IsTrue(classType.Members.Any(member => member.Name == "PublicField"));
        Assert.IsTrue(classType.Members.Any(member => member.Name == "ImplicitField"));
        Assert.IsTrue(classType.Members.Any(member => member.Name == "FriendField"));
    }

    [TestMethod]
    public void NoPublicMembers_YieldsAnEmptyInterface()
    {
        var classModule = ClassModule();
        var populated = classModule with { Members = [Field(classModule.Uri, "PrivateField", AccessModifier.Private)] };

        var classType = VBClassType.FromClassModule(populated);

        Assert.IsEmpty(classType.Members);
    }

    [TestMethod]
    public void NoDeclaredInterfaces_SupertypesAreObjectAndTheLifecycleInterface()
    {
        var classType = VBClassType.FromClassModule(ClassModule());

        Assert.HasCount(2, classType.Supertypes);
        Assert.IsTrue(classType.Supertypes.Any(supertype => supertype is VBObjectType));
        Assert.IsTrue(classType.Supertypes.Any(supertype => supertype is VBClassType { Name: "Class" }));
    }

    [TestMethod]
    public void AnImplementedInterface_IsIncludedInSupertypes()
    {
        var iWidget = new VBClassModuleSymbol(Root, Root, "IWidget");
        var classModule = ClassModule() with { ImplementedInterfaces = [iWidget] };

        var classType = VBClassType.FromClassModule(classModule);

        Assert.HasCount(3, classType.Supertypes);
        Assert.IsTrue(classType.Supertypes.Any(supertype => supertype is VBObjectType));
        Assert.IsTrue(classType.Supertypes.Any(supertype => supertype is VBClassType { Name: "IWidget" }));
    }

    [TestMethod]
    public void ATransitivelyImplementedInterface_IsIncludedInTheNestedSupertypes()
        // Widget implements IMiddle, which itself implements IBase - FromClassModule walks the whole
        // chain, not just the class's own direct Implements clause.
    {
        var iBase = new VBClassModuleSymbol(Root, Root, "IBase");
        var iMiddle = new VBClassModuleSymbol(Root, Root, "IMiddle") { ImplementedInterfaces = [iBase] };
        var classModule = ClassModule() with { ImplementedInterfaces = [iMiddle] };

        var classType = VBClassType.FromClassModule(classModule);

        var middle = classType.Supertypes.OfType<VBClassType>().Single(supertype => supertype.Name == "IMiddle");
        Assert.IsTrue(middle.Supertypes.Any(nested => nested is VBClassType { Name: "IBase" }));
    }

}
