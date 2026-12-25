using NSubstitute;
using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;

namespace RDCore.Tests.Model.Types;

/// <summary>
/// The type an <c>As</c> clause holds of a class of the workspace (<see cref="DeclaredTypes.Resolve"/>) names the class, and gives what the class has when it
/// is asked; a library's class, and the type of a symbol (<see cref="DeclaredTypes.Of"/>), are what the class symbol declares.
/// </summary>
[TestClass]
public sealed class DeclaredClassTypeTests
{
    private static readonly Uri Root = new("file://rdcore-test");

    private static VBClassModuleSymbol Composed(string member, Uri? root = null)
    {
        var module = new VBClassModuleSymbol(root ?? Root, root ?? Root, "Widget");
        var value = (VBTypeMemberSymbol)new VBPropertyGetMemberSymbol(
                root ?? Root, module.Uri, ScopeKind.Instance, member, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public)
            .With(SymbolProperties.UserMemId, WellKnownDispIds.Value);
        var composed = module with { Members = [value], ImplementedInterfaces = [new VBClassModuleSymbol(Root, Root, "IWidget")] };
        return composed with { DefaultInterfaceMembers = [value] };
    }

    // a session's symbols as far as a type name goes: the class they have of the name, which a definition replaces.
    private sealed class Session
    {
        public Session(Symbol? current)
        {
            Current = current;
            Resolver.ResolveType(Arg.Any<string>(), Arg.Any<ScopeKind>(), Arg.Any<Uri>())
                .Returns(_ => Current is null ? SymbolResolutionResult.Unbound : SymbolResolutionResult.Resolved(Current));
        }

        public ISymbolResolver Resolver { get; } = Substitute.For<ISymbolResolver>();

        public Symbol? Current { get; set; }

        public VBClassType Declare() => (VBClassType)DeclaredTypes.Resolve(Resolver, "Widget", Root, is64Bit: true)!;
    }

    private static string[] Members(VBClassType type) => [.. type.Members.Select(member => member.Name)];

    [TestMethod]
    public void AClassOfTheWorkspace_HasWhatTheClassHasWhenItIsAsked()
    {
        var session = new Session(Composed("First"));
        var declared = session.Declare();
        var version = Composed("Second");

        session.Current = version;

        CollectionAssert.AreEqual(new[] { "Second" }, Members(declared));
        Assert.AreEqual("Second", declared.DefaultMember?.Name);
        Assert.IsTrue(declared.Supertypes.OfType<VBClassType>().Any(type => type.Name == "IWidget"));
        Assert.AreSame(version, declared.Symbol);
    }

    [TestMethod]
    public void AClassTheProjectNoLongerHas_HasNothingButItsNameAndAddress()
    {
        var composed = Composed("First");
        var session = new Session(composed);
        var declared = session.Declare();

        session.Current = null;

        Assert.IsEmpty(declared.Members);
        Assert.IsNull(declared.DefaultMember);
        Assert.IsFalse(declared.Supertypes.OfType<VBClassType>().Any());
        Assert.AreEqual(composed.SemanticId, declared.Symbol.SemanticId);
        Assert.IsEmpty(declared.Symbol.Members);
        Assert.IsEmpty(declared.Symbol.DefaultInterfaceMembers);
        Assert.IsFalse(declared.Symbol.ImplementedInterfaces.Any(implemented => implemented.Name == "IWidget"));
    }

    // MS-VBAL §5.6.10: two projects can each have a class of one name; what the name finds from elsewhere is not taken for the class that was named.
    [TestMethod]
    public void AClassIsFoundByItsAddress_WhereItsNameFindsAnotherClass()
    {
        var own = Composed("Own");
        var session = new Session(own);
        var declared = session.Declare();
        session.Current = Composed("Other", new Uri("file://rdcore-other"));
        session.Resolver.ResolveType("Widget", ScopeKind.Instance, Arg.Is<Uri>(scope => scope.AbsoluteUri == own.Uri.AbsoluteUri))
            .Returns(SymbolResolutionResult.Resolved(own));

        CollectionAssert.AreEqual(new[] { "Own" }, Members(declared));
    }

    [TestMethod]
    public void AValueGivenToOneOfItsProperties_LeavesTheOthersAsTheyWereThen()
    {
        var session = new Session(Composed("First"));
        var declared = session.Declare();

        var copy = declared with { Members = [] };
        session.Current = Composed("Second");

        Assert.IsEmpty(copy.Members);
        Assert.AreEqual("First", copy.DefaultMember?.Name);
    }

    // equal as types that held the class would be: of one version of it, and not of two.
    [TestMethod]
    public void TypesAreEqual_WhenTheyAreOfOneVersionOfTheClass()
    {
        var first = Composed("First");
        var session = new Session(first);
        var declared = session.Declare();
        var again = session.Declare();
        session.Current = Composed("Second");
        var later = session.Declare();

        Assert.AreEqual(declared, again);
        Assert.AreEqual(declared.GetHashCode(), again.GetHashCode());
        Assert.AreEqual<VBClassType>(declared, VBClassType.FromClassModule(first));
        Assert.AreNotEqual(declared, later);
        Assert.AreEqual(declared.GetHashCode(), later.GetHashCode());
    }

    [TestMethod]
    public void CurrentTypes_TakesTheClassOfTheResolverItIsGiven()
    {
        var session = new Session(Composed("First"));
        var other = new Session(Composed("Other"));
        var declared = session.Declare();

        CollectionAssert.AreEqual(new[] { "Other" }, Members(CurrentTypes.Of(other.Resolver, declared)));
        CollectionAssert.AreEqual(new[] { "First" }, Members(CurrentTypes.Of(null, declared)));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "a symbol's type")]
    [DataRow(true, DisplayName = "a library's class by its name")]
    public void TheClassOfASymbol_AndALibrarysClass_HaveWhatTheSymbolDeclares(bool ofLibrary)
    {
        var composed = ofLibrary ? (VBClassModuleSymbol)Composed("Value").With(SymbolProperties.Library, "Lib") : Composed("Value");
        var session = new Session(composed);
        if (ofLibrary)
        {
            var project = (Symbol)new VBProjectSymbol(Root, "Lib").With(SymbolProperties.Library, "Lib");
            session.Resolver.ResolveQualifier("Lib", Arg.Any<ScopeKind>(), Arg.Any<Uri>()).Returns(SymbolResolutionResult.Resolved(project));
        }

        var declared = ofLibrary ? session.Declare() : (VBClassType)DeclaredTypes.Of(composed)!;
        session.Current = Composed("Later");

        Assert.AreSame(VBClassType.FromClassModule(composed), declared);
    }
}
