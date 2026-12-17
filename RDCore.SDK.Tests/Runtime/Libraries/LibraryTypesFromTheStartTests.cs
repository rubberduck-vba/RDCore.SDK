using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Runtime.Libraries;

namespace RDCore.Tests.Runtime.Libraries;

/// <summary>
/// A member of a library that names a class of the libraries read is declared as that class, whatever the order the classes and the libraries are listed in
/// (<see cref="LibrarySymbolReader"/>).
/// </summary>
[TestClass]
public sealed class LibraryTypesFromTheStartTests
{
    private static readonly Uri Root = new("file:///c:/ws/");

    // Node names itself, Tree is listed after it, and B is a library listed after A that depends on it.
    private static readonly LibraryDescription A = new()
    {
        Name = "A",
        DependsOn = [new LibraryIdentity("B")],
        Classes =
        [
            new ClassDescription
            {
                Name = "Node",
                DefaultInterface = "INode",
                Members =
                [
                    new MemberDescription { Name = "Parent", Kind = MemberKind.PropertyGet, Type = "Node", DispId = 0 },
                    new MemberDescription { Name = "Parent", Kind = MemberKind.PropertySet, Parameters = [new ParameterDescription { Name = "Value", Type = "Node" }] },
                    new MemberDescription { Name = "Owner", Type = "Tree" },
                    new MemberDescription { Name = "Nodes", Type = "Tree()" },
                    new MemberDescription { Name = "Bare", Type = "INode" },
                    new MemberDescription { Name = "Other", Type = "Leaf" },
                    new MemberDescription { Name = "Qualified", Type = "B.Leaf" },
                    new MemberDescription { Name = "Unknown", Type = "Nowhere" },
                    new MemberDescription { Name = "UnknownOfB", Type = "B.Nowhere" },
                    new MemberDescription { Name = "UnknownLibrary", Type = "C.Leaf" },
                ],
                Events = [new EventDescription { Name = "Moved", Parameters = [new ParameterDescription { Name = "Under", Type = "Tree" }] }],
            },
            new ClassDescription { Name = "Tree", Members = [new MemberDescription { Name = "Root", Type = "Node" }] },
        ],
        Modules = [new ModuleDescription { Name = "Trees", Members = [new MemberDescription { Name = "Plant", Type = "Tree", Parameters = [new ParameterDescription { Name = "Seed", Type = "Node" }] }] }],
    };

    private static readonly LibraryDescription B = new()
    {
        Name = "B",
        DependsOn = [new LibraryIdentity("A")],
        Classes = [new ClassDescription { Name = "Leaf", Members = [new MemberDescription { Name = "On", Type = "A.Node" }] }],
    };

    private static VBClassModuleSymbol ClassOf(IEnumerable<Symbol> symbols, string name) => symbols.OfType<VBClassModuleSymbol>().Single(symbol => symbol.Name == name);

    private static VBType ReturnOf(VBClassModuleSymbol owner, string member)
        => owner.Members.OfType<VBReturningMemberSymbol>().Single(declared => declared.Name == member).ResolvedType;

    // the type every declaration of the class has, the one a name that resolves to the symbol read is.
    private static VBClassType TypeOf(IEnumerable<Symbol> symbols, string name) => VBClassType.FromClassModule(ClassOf(symbols, name));

    [TestMethod]
    [DataRow("Parent", "Node")]
    [DataRow("Owner", "Tree")]
    [DataRow("Bare", "INode")]
    [DataRow("Other", "Leaf")]
    [DataRow("Qualified", "Leaf")]
    public void AMemberThatReturnsAClassOfTheLibrariesRead_HasTheTypeOfTheClass(string member, string expected)
    {
        var symbols = new LibrarySymbolReader(Root, true).Read([A, B]);

        Assert.AreSame(TypeOf(symbols, expected), ReturnOf(ClassOf(symbols, "Node"), member));
    }

    [TestMethod]
    public void AClassOfALibraryThatDependsOnThisOne_ReturnsThisOnesClass()
    {
        var symbols = new LibrarySymbolReader(Root, true).Read([A, B]);

        Assert.AreSame(TypeOf(symbols, "Node"), ReturnOf(ClassOf(symbols, "Leaf"), "On"));
        Assert.AreSame(TypeOf(symbols, "Node"), ReturnOf(ClassOf(symbols, "Tree"), "Root"));
    }

    [TestMethod]
    public void AParameterOfAPropertySet_OfAnEvent_AndOfAModulesProcedure_AndTheElementsOfAnArray_HaveTheTypeOfTheClass()
    {
        var symbols = new LibrarySymbolReader(Root, true).Read([A, B]);
        var node = ClassOf(symbols, "Node");

        Assert.AreSame(TypeOf(symbols, "Node"), node.Members.OfType<VBPropertySetMemberSymbol>().Single().Parameters.Single(parameter => parameter.Name == "Value").ResolvedType);
        Assert.AreSame(TypeOf(symbols, "Tree"), node.FindEvent("Moved")!.Parameters.Single().ResolvedType);
        Assert.AreSame(TypeOf(symbols, "Tree"), ((VBArrayType)ReturnOf(node, "Nodes")).ItemType);

        var plant = symbols.OfType<VBFunctionMemberSymbol>().Single(symbol => symbol.Name == "Plant");
        Assert.AreSame(TypeOf(symbols, "Tree"), plant.ResolvedType);
        Assert.AreSame(TypeOf(symbols, "Node"), plant.Parameters.Single().ResolvedType);
    }

    [TestMethod]
    public void TheTypeAMemberNames_HasTheMembersAndTheDefaultMemberOfTheClass()
    {
        var symbols = new LibrarySymbolReader(Root, true).Read([A, B]);
        var node = ClassOf(symbols, "Node");

        var type = (VBClassType)ReturnOf(node, "Parent");

        Assert.AreSame(node, type.Symbol);
        CollectionAssert.AreEqual(node.DefaultInterfaceMembers, type.Members);
        Assert.AreEqual("Parent", type.DefaultMember?.Name);
        CollectionAssert.Contains(type.Supertypes.OfType<VBClassType>().Select(supertype => supertype.Name).ToArray(), "INode");
    }

    [TestMethod]
    [DataRow("Unknown", "Nowhere")]
    [DataRow("UnknownOfB", "B.Nowhere")]
    [DataRow("UnknownLibrary", "C.Leaf")]
    public void ANameNoLibraryReadDeclares_IsUnresolved(string member, string name)
    {
        var symbols = new LibrarySymbolReader(Root, true).Read([A, B]);

        Assert.AreEqual(name, Assert.IsInstanceOfType<VBUnresolvedType>(ReturnOf(ClassOf(symbols, "Node"), member)).DeclaredName);
    }

    // the default member of Node returns a Node, so its type holds itself.
    [TestMethod]
    public void ATypeThatHoldsItself_IsHashed_Compared_AndPrinted()
    {
        var type = TypeOf(new LibrarySymbolReader(Root, true).Read([A, B]), "Node");
        var readAgain = TypeOf(new LibrarySymbolReader(Root, true).Read([A, B]), "Node");

        Assert.AreEqual(type, type with { });
        Assert.AreEqual(type.GetHashCode(), (type with { }).GetHashCode());
        Assert.AreNotEqual(type, type with { IsHidden = true });
        Assert.AreEqual(type.Symbol.SemanticId, readAgain.Symbol.SemanticId);
        _ = type.Equals(readAgain);
        StringAssert.Contains(type.ToString(), "Node");
        StringAssert.Contains(type.DefaultMember!.ToString(), "Parent");
    }
}
