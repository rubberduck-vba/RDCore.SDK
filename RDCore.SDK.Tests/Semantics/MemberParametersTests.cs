using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Runtime.Libraries;
using RDCore.SDK.Semantics;
using System.Collections.Immutable;

namespace RDCore.Tests.Semantics;

/// <summary>
/// <see cref="MemberParameters.Of"/>: the parameters a member symbol declares (MS-VBAL §5.3.1.5), whichever kind of member declares them.
/// </summary>
[TestClass]
public sealed class MemberParametersTests
{
    private static readonly Uri Root = new("file:///c:/workspace/");
    private static readonly SourceRange Line = new(1, 0, 1, 10);

    private static VBParameterSymbol Parameter(string name, VBType? type = null)
        => new(Root, Root, name, Line, Line, ParameterKind.ExplicitByVal, type ?? VBLongType.TypeInfo);

    private static VBParameterSymbol[] Key => [Parameter("K")];

    private const AccessModifier Public = AccessModifier.Public;
    private static readonly VBType Void = VBVoidType.TypeInfo;
    private static readonly VBType Long = VBLongType.TypeInfo;

    public static IEnumerable<object[]> Members
    {
        get
        {
            yield return ["Sub", new VBProcedureMemberSymbol(
                Root, Root, "Run", ScopeKind.Module, SymbolKindExt.Procedure, Void, Line, Line, Public) { Parameters = [.. Key] }];
            yield return ["Function", new VBFunctionMemberSymbol(
                Root, Root, "Compute", ScopeKind.Module, SymbolKindExt.Function, Long, Line, Line, Public) { Parameters = [.. Key] }];
            yield return ["Property Get", new VBPropertyGetMemberSymbol(
                Root, Root, ScopeKind.Instance, "Item", Line, Line, Public) { Parameters = [.. Key] }];
            yield return ["Property Let", new VBPropertyLetMemberSymbol(
                Root, Root, "Item", ScopeKind.Instance, SymbolKindExt.Property, Void, Line, Line, Public) { Parameters = [.. Key] }];
            yield return ["Property Set", new VBPropertySetMemberSymbol(
                Root, Root, "Item", ScopeKind.Instance, SymbolKindExt.Property, Void, Line, Line, Public) { Parameters = [.. Key] }];
            yield return ["Declare Sub", new VBExternalSubMemberSymbol(
                Root, Root, "Sleep", ScopeKind.Module, SymbolKindExt.Procedure, Void, Line, Line, Public, true, "kernel32", null)
                { Parameters = [.. Key] }];
            yield return ["Declare Function", new VBExternalFunctionMemberSymbol(
                Root, Root, "GetTick", ScopeKind.Module, SymbolKindExt.Function, Long, Line, Line, Public, true, "kernel32", null)
                { Parameters = [.. Key] }];
            yield return ["Event", new VBEventMemberSymbol(
                Root, Root, "Changed", ScopeKind.Instance, Line, Line, Public) { Parameters = [.. Key] }];
        }
    }

    [TestMethod]
    [DynamicData(nameof(Members))]
    public void OfAMemberThatDeclaresParametersIsThem(string kind, VBTypeMemberSymbol member)
    {
        var parameters = MemberParameters.Of(member);

        Assert.AreEqual(1, parameters.Length, kind);
        Assert.AreEqual("K", parameters[0].Name, kind);
    }

    private const string Library = """
        {
          "formatVersion": 3,
          "name": "lib",
          "classes": [ { "name": "Thing", "members": [ { "name": "Size", "kind": "propertyGet", "type": "Integer" } ] } ],
          "modules": [ { "name": "Funcs", "members": [ { "name": "Make", "kind": "method", "type": "Integer" } ] } ]
        }
        """;

    [TestMethod]
    public void ALibraryClassMemberHasTheImplicitMeMarked_AndAModuleMemberHasNone()
    {
        var symbols = new LibrarySymbolReader(Root).Read([LibraryJson.Read(Library)])
            .SelectMany(symbol => symbol is VBModuleSymbol { Members: var members } ? [.. members] : new[] { symbol })
            .ToArray();

        var size = symbols.OfType<VBPropertyGetMemberSymbol>().Single(symbol => symbol.Name == "Size");
        Assert.IsTrue(MemberParameters.Of(size) is [{ IsImplicitMe: true, Name: "Me" }]);
        Assert.IsTrue(MemberParameters.IsMe(MemberParameters.Of(size)[0]));

        var make = symbols.OfType<VBFunctionMemberSymbol>().Single(symbol => symbol.Name == "Make");
        Assert.IsTrue(MemberParameters.Of(make).IsEmpty);
    }

    [TestMethod]
    public void TheImplicitMeFactoryMarksIt_AndADeclaredParameterIsNeverMarked()
    {
        var me = VBParameterSymbol.ImplicitMe(Root, Root, Line);

        Assert.IsTrue(MemberParameters.IsMe(me));
        Assert.AreEqual(ParameterKind.ImplicitByRef, me.ParameterKind);
        Assert.IsFalse(MemberParameters.IsMe(Parameter("K")));
    }

    [TestMethod]
    public void WithoutMeDropsTheImplicitMeOnly_InAnArrayAndInASequence()
    {
        VBParameterSymbol[] declared = [VBParameterSymbol.ImplicitMe(Root, Root, Line), Parameter("K"), Parameter("V")];

        CollectionAssert.AreEqual(new[] { "K", "V" }, MemberParameters.WithoutMe([.. declared]).Select(parameter => parameter.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "K", "V" }, MemberParameters.WithoutMe(declared.AsEnumerable()).Select(parameter => parameter.Name).ToArray());
        Assert.AreEqual(2, MemberParameters.WithoutMe(declared.Skip(1).ToImmutableArray()).Length);
    }

    [TestMethod]
    public void WithoutMeDropsOnlyALeadingMe_InASequenceAsInAnArray()
    {
        var notLeading = new[] { Parameter("K"), VBParameterSymbol.ImplicitMe(Root, Root, Line) };

        Assert.AreEqual(2, MemberParameters.WithoutMe(notLeading.AsEnumerable()).Count());
        Assert.AreEqual(2, MemberParameters.WithoutMe([.. notLeading]).Length);
    }

    [TestMethod]
    public void OfAFieldIsEmpty()
    {
        var field = new VBModuleFieldVariableMemberSymbol(Root, Root, "Count", ScopeKind.Module, VBLongType.TypeInfo, Line, Line, AccessModifier.Public);

        Assert.IsTrue(MemberParameters.Of(field).IsEmpty);
    }
}
