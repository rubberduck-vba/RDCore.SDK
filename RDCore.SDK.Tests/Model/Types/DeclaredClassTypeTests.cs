using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Runtime.Abstract.Execution;

namespace RDCore.Tests.Model.Types;

/// <summary>
/// The type an <c>As</c> clause holds of a class (<see cref="DeclaredTypes.Of"/>): a class of the workspace by its name and address alone, a library's class
/// with what it declares.
/// </summary>
[TestClass]
public sealed class DeclaredClassTypeTests
{
    private static readonly Uri Root = new("file://rdcore-test");

    private static VBClassModuleSymbol Composed()
    {
        var module = new VBClassModuleSymbol(Root, Root, "Widget");
        var value = (VBTypeMemberSymbol)new VBPropertyGetMemberSymbol(
                Root, module.Uri, ScopeKind.Instance, "Value", SourceRange.Empty, SourceRange.Empty, AccessModifier.Public)
            .With(SymbolProperties.UserMemId, WellKnownDispIds.Value);
        var composed = module with { Members = [value], ImplementedInterfaces = [new VBClassModuleSymbol(Root, Root, "IWidget")] };
        return composed with { DefaultInterfaceMembers = [value] };
    }

    [TestMethod]
    [DataRow(false, DisplayName = "the enclosing project's")]
    [DataRow(true, DisplayName = "a referenced source project's")]
    public void AClassOfTheWorkspace_IsNamed_WithNoneOfWhatItDeclares(bool ofSourceProject)
    {
        var composed = Composed();
        if (ofSourceProject)
        {
            composed = (VBClassModuleSymbol)composed.With(SymbolProperties.Library, "Lib").With(SymbolProperties.OfSourceProject, true);
        }

        var declared = (VBClassType)DeclaredTypes.Of(composed)!;

        Assert.AreEqual(composed.SemanticId, declared.Symbol.SemanticId);
        Assert.IsEmpty(declared.Members);
        Assert.IsNull(declared.DefaultMember);
        Assert.IsFalse(declared.Supertypes.OfType<VBClassType>().Any());
        // what would keep the class's members, and through their types its earlier versions, reachable.
        Assert.IsEmpty(declared.Symbol.Members);
        Assert.IsEmpty(declared.Symbol.DefaultInterfaceMembers);
        Assert.IsFalse(declared.Symbol.ImplementedInterfaces.Any(implemented => implemented.Name == "IWidget"));
        Assert.AreSame(declared, DeclaredTypes.Of(composed));
    }

    [TestMethod]
    public void ALibrarysClass_HasWhatItDeclares()
    {
        var composed = (VBClassModuleSymbol)Composed().With(SymbolProperties.Library, "Lib");

        var declared = (VBClassType)DeclaredTypes.Of(composed)!;

        Assert.AreSame(VBClassType.FromClassModule(composed), declared);
        Assert.HasCount(1, declared.Members);
        Assert.AreEqual("Value", declared.DefaultMember?.Name);
    }
}
