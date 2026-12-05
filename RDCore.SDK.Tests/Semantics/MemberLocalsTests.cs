using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Semantics;
using System.Collections.Immutable;

namespace RDCore.Tests.Semantics;

/// <summary>
/// <see cref="MemberLocals.Of"/>: the locals a member symbol declares in its body (MS-VBAL §5.4.3.1, §5.4.3.2), whichever kind of member declares them.
/// </summary>
[TestClass]
public sealed class MemberLocalsTests
{
    private static readonly Uri Root = new("file:///c:/workspace/");
    private static readonly SourceRange Line = new(1, 0, 1, 10);
    private const AccessModifier Public = AccessModifier.Public;
    private static readonly VBType Void = VBVoidType.TypeInfo;
    private static readonly VBType Long = VBLongType.TypeInfo;

    private static ImmutableArray<BoundTypedSymbol> Declared => [
        new VBLocalVariableSymbol(Root, Root, "Second", ScopeKind.Local, Line, Line),
        new VBLocalConstantSymbol(Root, Root, "First", Line, Line),
        new VBLocalVariableSymbol(Root, Root, "Third", ScopeKind.Local, Line, Line, IsStatic: true),
    ];

    public static IEnumerable<object[]> MembersWithBodies
    {
        get
        {
            yield return ["Sub", new VBProcedureMemberSymbol(
                Root, Root, "Run", ScopeKind.Module, SymbolKindExt.Procedure, Void, Line, Line, Public) { Locals = Declared }];
            yield return ["Function", new VBFunctionMemberSymbol(
                Root, Root, "Compute", ScopeKind.Module, SymbolKindExt.Function, Long, Line, Line, Public) { Locals = Declared }];
            yield return ["Property Get", new VBPropertyGetMemberSymbol(
                Root, Root, ScopeKind.Instance, "Item", Line, Line, Public) { Locals = Declared }];
        }
    }

    public static IEnumerable<object[]> MembersWithoutBodies
    {
        get
        {
            yield return ["Field", new VBModuleFieldVariableMemberSymbol(Root, Root, "Count", ScopeKind.Module, Long, Line, Line, Public)];
            yield return ["Constant", new VBConstantMemberSymbol(Root, Root, "Limit", ScopeKind.Module, Long, Line, Line, Public)];
            yield return ["Event", new VBEventMemberSymbol(Root, Root, "Changed", ScopeKind.Instance, Line, Line, Public)];
        }
    }

    [TestMethod]
    [DynamicData(nameof(MembersWithBodies))]
    public void OfAMemberWithABodyIsItsLocalsAsTheyAre(string kind, VBTypeMemberSymbol member)
    {
        var locals = member is VBReturningMemberSymbol returning ? returning.Locals : ((VBProcedureMemberSymbol)member).Locals;

        Assert.AreEqual(3, locals.Length, kind);
        CollectionAssert.AreEqual(locals.ToArray(), MemberLocals.Of(member).ToArray(), kind);
    }

    [TestMethod]
    [DynamicData(nameof(MembersWithoutBodies))]
    public void OfAMemberWithNoBodyIsEmpty(string kind, VBTypeMemberSymbol member)
    {
        Assert.IsTrue(MemberLocals.Of(member).IsEmpty, kind);
    }
}
