using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.Completion;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Runtime.Hosting;
using RDCore.SDK.Runtime.Libraries;
using System.Collections.Immutable;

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

    // A's Node raises Moved and its default interface does not: the class is what raises an event (MS-VBAL §5.2.4.3), and only INode's members are the
    // interface's.
    [TestMethod]
    public void TheTypeOfADefaultInterface_HasTheClassesMembers_AndNotItsEvents()
    {
        var symbols = ReadAll();

        var members = ((VBClassType)ReturnOf(ClassOf(symbols, "Node"), "Bare")).Members.Select(member => member.Name).ToArray();

        CollectionAssert.Contains(members, "Parent");
        CollectionAssert.DoesNotContain(members, "Moved");
        CollectionAssert.Contains(TypeOf(symbols, "Node").Members.Select(member => member.Name).ToArray(), "Moved");
    }

    [TestMethod]
    public void TheSymbolOfADefaultInterface_HasTheClassesMembers_AndNotItsEvents()
    {
        var symbols = ReadAll();

        var members = ClassOf(symbols, "INode").DefaultInterfaceMembers.Select(member => member.Name).ToArray();

        CollectionAssert.Contains(members, "Parent");
        CollectionAssert.DoesNotContain(members, "Moved");
        CollectionAssert.Contains(ClassOf(symbols, "Node").DefaultInterfaceMembers.Select(member => member.Name).ToArray(), "Moved");
    }

    // Host depends on Editor, which has an Application too, and Host's own is listed after the class that returns it: a name is the library's own first.
    [TestMethod]
    public void ANameThatIsAClassOfTheLibraryAndOfOneItDependsOn_IsTheLibrarysOwn()
    {
        var editor = new LibraryDescription { Name = "Editor", Classes = [new ClassDescription { Name = "Application" }] };
        var host = new LibraryDescription
        {
            Name = "Host",
            DependsOn = [new LibraryIdentity("Editor")],
            Classes =
            [
                new ClassDescription { Name = "Application", Members = [new MemberDescription { Name = "Sheet", Type = "Sheet" }] },
                new ClassDescription { Name = "Sheet", Members = [new MemberDescription { Name = "Application", Type = "Application" }] },
            ],
        };

        var symbols = new LibrarySymbolReader(Root, true).Read([editor, host]);

        var own = symbols.OfType<VBClassModuleSymbol>().Single(symbol => symbol.Name == "Application" && symbol.GetProperty(SymbolProperties.Library) == "Host");
        Assert.AreSame(VBClassType.FromClassModule(own), ReturnOf(ClassOf(symbols, "Sheet"), "Application"));
    }

    // Two classes can have one default interface, which can be a class the library lists as well, after them; and a list can have a class twice. Each name
    // is one class, the first of its name, and every declaration of the name has its type.
    [TestMethod]
    [DataRow("IShared", "Left")]
    [DataRow("IListed", "Own")]
    [DataRow("Twice", "FirstOfTwo")]
    public void AClassNamedMoreThanOnce_IsReadOnce_AndHasTheMembersOfTheFirst(string name, string member)
    {
        static ClassDescription Class(string name, string member, string? defaultInterface = null) => new()
        {
            Name = name,
            DefaultInterface = defaultInterface,
            Members = [new MemberDescription { Name = member, Type = name }],
        };
        var library = new LibraryDescription
        {
            Name = "L",
            Classes =
            [
                Class("A", "Left", "IShared"), Class("B", "Right", "IShared"),
                Class("C", "Other", "IListed"), Class("IListed", "Own"),
                Class("Twice", "FirstOfTwo"), Class("Twice", "SecondOfTwo"),
            ],
        };
        var user = new LibraryDescription { Name = "U", Classes = [new ClassDescription { Name = "User", Members = [new MemberDescription { Name = "Use", Type = $"L.{name}" }] }] };

        var symbols = new LibrarySymbolReader(Root, true).Read([user, library]);

        Assert.AreEqual(member, ClassOf(symbols, name).Members.Single().Name);
        Assert.AreSame(TypeOf(symbols, name), ReturnOf(ClassOf(symbols, "User"), "Use"));
    }

    // of a class listed twice, the first is the one read: what only the second has as its default interface is not a class of the library, whichever case the
    // second is written in.
    [TestMethod]
    [DataRow("Twice")]
    [DataRow("TWICE")]
    public void TheDefaultInterfaceOfTheSecondClassOfAName_IsUnresolved(string second)
    {
        var library = new LibraryDescription
        {
            Name = "L",
            Classes =
            [
                new ClassDescription { Name = "Twice" },
                new ClassDescription { Name = second, DefaultInterface = "ISecond" },
                new ClassDescription { Name = "User", Members = [new MemberDescription { Name = "Use", Type = "ISecond" }] },
            ],
        };

        var symbols = new LibrarySymbolReader(Root, true).Read([library]);

        Assert.IsInstanceOfType<VBUnresolvedType>(ReturnOf(ClassOf(symbols, "User"), "Use"));
    }

    // Visual Basic's Global is a standard module of its library: Screen is a name of the project, and Global names no type.
    [TestMethod]
    public void TheApplicationObjectOfVisualBasic_IsAModule_AndNoType()
    {
        var library = new LibraryDescription
        {
            Name = "VB",
            Origin = new LibraryOrigin { Guid = "{FCFB3D2E-A0FA-1068-A738-08002B3371B5}" },
            Classes =
            [
                new ClassDescription { Name = "Global", IsApplication = true, Members = [new MemberDescription { Name = "Screen", Kind = MemberKind.PropertyGet, Type = "Screen" }] },
                new ClassDescription { Name = "Screen", Members = [new MemberDescription { Name = "Owner", Type = "Global" }] },
            ],
        };

        var symbols = new LibrarySymbolReader(Root, true).Read([library]);

        Assert.IsInstanceOfType<VBStandardModuleSymbol>(symbols.Single(symbol => symbol.Name == "Global"));
        Assert.AreSame(TypeOf(symbols, "Screen"), symbols.OfType<VBPropertyGetMemberSymbol>().Single(symbol => symbol.Name == "Screen").ResolvedType);
        Assert.IsInstanceOfType<VBUnresolvedType>(ReturnOf(ClassOf(symbols, "Screen"), "Owner"));
    }

    // what shadows what is read off each name of the project, a default interface's among them: the library listed first ranks highest.
    [TestMethod]
    public void EachNameOfALibrary_HasTheRankOfTheLibrary()
    {
        var symbols = ReadAll();

        foreach (var symbol in symbols)
        {
            var expected = symbol.GetProperty(SymbolProperties.Library) switch { "A" => 1, "B" => 2, _ => 3 };
            Assert.AreEqual(expected, symbol.GetProperty(SymbolProperties.LibraryPriority), symbol.Name);
        }

        CollectionAssert.IsSubsetOf(new[] { "INode", "Node", "Leaf", "Trees", "Plant" }, symbols.Select(symbol => symbol.Name).ToArray());
    }

    // Node's default member returns a Node, and First's and Second's return each other: a type that holds itself, and two that hold one another.
    private static readonly LibraryDescription Pair = new()
    {
        Name = "Pair",
        Classes = [.. new[] { ("First", "Second"), ("Second", "First") }.Select(pair => new ClassDescription
        {
            Name = pair.Item1,
            Members = [new MemberDescription { Name = "Item", Kind = MemberKind.PropertyGet, Type = pair.Item2, DispId = 0 }],
        })],
    };

    private static ImmutableArray<Symbol> ReadAll() => new LibrarySymbolReader(Root, true).Read([A, B, Pair]);

    [TestMethod]
    [DataRow("Node", "Node")]
    [DataRow("First", "Second")]
    public void ATypeWhoseDefaultMemberLeadsBackToIt_IsEqualToItsCopy_AndNotToTheTypeOfAnotherRead(string name, string returned)
    {
        var type = TypeOf(ReadAll(), name);
        var copy = type with { };
        var readAgain = TypeOf(ReadAll(), name);

        Assert.AreEqual(returned, Assert.IsInstanceOfType<VBClassType>(type.DefaultMember!.ResolvedType).Name);
        Assert.AreEqual(type, copy);
        Assert.AreEqual(type.GetHashCode(), copy.GetHashCode());
        Assert.AreNotEqual(type, type with { IsHidden = true });

        // a type is of the class module it was made from, and each read makes its own.
        Assert.AreNotEqual(type, readAgain);
        Assert.AreNotEqual(type.Symbol, readAgain.Symbol);
        Assert.AreNotEqual(type.DefaultMember, readAgain.DefaultMember);
    }

    [TestMethod]
    [DataRow("Node")]
    [DataRow("First")]
    public void ATypeWhoseDefaultMemberLeadsBackToIt_IsAKey_AndSoIsTheMember(string name)
    {
        var type = TypeOf(ReadAll(), name);
        var readAgain = TypeOf(ReadAll(), name);

        var types = new HashSet<VBType> { type, type with { }, readAgain };
        var members = new HashSet<Symbol> { type.DefaultMember!, type.DefaultMember! with { }, readAgain.DefaultMember! };

        Assert.HasCount(2, types);
        Assert.HasCount(2, members);
        Assert.Contains(type, types);
        Assert.Contains(readAgain.DefaultMember!, members);
    }

    [TestMethod]
    [DataRow("Node")]
    [DataRow("First")]
    public void ATypeWhoseDefaultMemberLeadsBackToIt_IsPrinted_AndSoAreItsSymbolAndItsMember(string name)
    {
        var type = TypeOf(ReadAll(), name);

        StringAssert.Contains(type.ToString(), name);
        StringAssert.Contains(type.Symbol.ToString(), name);
        StringAssert.Contains(type.DefaultMember!.ToString(), type.DefaultMember!.Name);
    }

    // what a client is sent of a type is made from the type: the schema of its JSON, and the signature of a call of the object, which follows its default
    // member.
    [TestMethod]
    [DataRow("Node")]
    [DataRow("First")]
    public void ATypeWhoseDefaultMemberLeadsBackToIt_HasAJsonSchema_AndASignature(string name)
    {
        var type = TypeOf(ReadAll(), name);

        Assert.AreEqual("""{"type":"null"}""", new JsonSchemaSet(_ => null).SchemaOf(type)!.ToJsonString());
        Assert.IsNull(SignatureDescription.OfCall(type.Symbol, null));
        Assert.IsNull(SignatureDescription.OfCall(type.DefaultMember, null));
        StringAssert.EndsWith(SignatureDescription.Of(type.DefaultMember!)!.Label, AsClauses.OfResult(type.DefaultMember!.ResolvedType));
    }

    [TestMethod]
    public void ACopyOfABoundType_HasWhatTheTypeHas_AndLeavesTheTypeAsItIs()
    {
        var node = ClassOf(ReadAll(), "Node");
        var type = VBClassType.FromClassModule(node);
        var members = type.Members;

        var copy = type with { IsHidden = true };
        var without = (VBClassType)type.WithMembers([]);

        Assert.AreSame(node, copy.Symbol);
        Assert.AreEqual(members, copy.Members);
        Assert.AreSame(type.DefaultMember, copy.DefaultMember);
        Assert.AreSame(type.Supertypes, copy.Supertypes);
        Assert.IsEmpty(without.Members);
        Assert.AreSame(type.DefaultMember, without.DefaultMember);

        Assert.IsFalse(type.IsHidden);
        Assert.AreEqual(members, type.Members);
        Assert.AreSame(type, VBClassType.FromClassModule(node));
    }

    // a member that names a class has the type of the class of its own read, with that class's members, whatever the other read has done so far.
    [TestMethod]
    public void TwoReadsAtOnce_OfOneReader_EachDeclareTheirOwnTypes()
    {
        const int Reads = 2;
        const int Rounds = 50;
        var reader = new LibrarySymbolReader(Root, true);
        using var start = new Barrier(Reads);
        var read = new ImmutableArray<Symbol>[Reads][];
        var threads = Enumerable.Range(0, Reads).Select(index => new Thread(() =>
        {
            read[index] = new ImmutableArray<Symbol>[Rounds];
            for (var round = 0; round < Rounds; round++)
            {
                start.SignalAndWait();
                read[index][round] = reader.Read([A, B, Pair]);
            }
        })).ToArray();

        Array.ForEach(threads, thread => thread.Start());
        Array.ForEach(threads, thread => thread.Join());

        foreach (var symbols in read.SelectMany(rounds => rounds))
        {
            var node = ClassOf(symbols, "Node");
            Assert.AreSame(TypeOf(symbols, "Node"), ReturnOf(node, "Parent"));
            Assert.AreSame(TypeOf(symbols, "Tree"), ReturnOf(node, "Owner"));
            Assert.AreSame(TypeOf(symbols, "Leaf"), ReturnOf(node, "Other"));
            Assert.AreSame(TypeOf(symbols, "First"), ReturnOf(ClassOf(symbols, "Second"), "Item"));
            Assert.AreSame(node, ((VBClassType)ReturnOf(node, "Parent")).Symbol);
        }

        Assert.HasCount(Reads * Rounds, read.SelectMany(rounds => rounds).Select(symbols => ClassOf(symbols, "Node")).ToHashSet(ReferenceEqualityComparer.Instance));
    }
}
