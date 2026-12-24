using RDCore.SDK.Model.AST.Expressions;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Runtime.Libraries;
using RDCore.SDK.Semantics;

namespace RDCore.Tests.Runtime.Libraries;

/// <summary>
/// The pointer width a library's symbols are read for selects the type of <c>LongPtr</c>: <c>LongLong</c> in a 64-bit environment, <c>Long</c> in a 32-bit one,
/// named <c>LongPtr</c> (MS-VBAL §2.2).
/// </summary>
[TestClass]
public sealed class LibraryPointerWidthTests
{
    private static readonly Uri Root = new("file:///c:/ws/");

    private const string Library = """
        {
          "formatVersion": 7,
          "name": "Native",
          "classes": [
            { "name": "Handle", "members": [ { "name": "Value", "kind": "propertyGet", "type": "LongPtr" } ] }
          ],
          "modules": [
            { "name": "Handles", "constants": [ { "name": "InvalidHandle", "type": "LongPtr", "value": "-1" } ] }
          ]
        }
        """;

    private static VBType ValueType(bool is64Bit)
        => new LibrarySymbolReader(Root, is64Bit).Read([LibraryJson.Read(Library)])
            .OfType<VBClassModuleSymbol>().Single(declared => declared.Name == "Handle")
            .Members.OfType<VBPropertyGetMemberSymbol>().Single().ResolvedType;

    private static VBConstantMemberSymbol Constant(bool is64Bit)
        => new LibrarySymbolReader(Root, is64Bit).Read([LibraryJson.Read(Library)]).OfType<VBConstantMemberSymbol>().Single();

    [TestMethod]
    public void ALongPtrMember_ReadFor32Bit_IsALongNamedLongPtr()
        => Assert.AreSame(VBLongType.LongPtr, ValueType(is64Bit: false));

    [TestMethod]
    public void ALongPtrMember_ReadFor64Bit_IsALongLongNamedLongPtr()
        => Assert.AreSame(VBLongLongType.LongPtr, ValueType(is64Bit: true));

    // the declared type of each kind of member and parameter a library describes.
    [TestMethod]
    public void ALongPtr_IsLongPtrInEveryDeclarationOfALibrary()
    {
        const string library = """
            {
              "formatVersion": 7,
              "name": "Native",
              "classes": [
                {
                  "name": "Handle",
                  "members": [
                    { "name": "Find", "type": "LongPtr", "parameters": [ { "name": "p", "type": "LongPtr" } ] },
                    { "name": "All", "type": "LongPtr()" },
                    { "name": "Value", "kind": "propertyGet", "type": "LongPtr" },
                    { "name": "Text", "kind": "propertyLet", "parameters": [ { "name": "RHS", "type": "LongPtr" } ] }
                  ],
                  "events": [ { "name": "Changed", "parameters": [ { "name": "p", "type": "LongPtr" } ] } ]
                }
              ],
              "modules": [
                {
                  "name": "Handles",
                  "members": [ { "name": "Open", "type": "LongPtr", "parameters": [ { "name": "p", "type": "LongPtr" } ] } ],
                  "constants": [ { "name": "InvalidHandle", "type": "LongPtr", "value": "-1" } ]
                }
              ]
            }
            """;

        var members = new LibrarySymbolReader(Root, is64Bit: true).Read([LibraryJson.Read(library)])
            .SelectMany(symbol => symbol is VBClassModuleSymbol { Members: var declaredMembers } ? [.. declaredMembers] : new[] { symbol })
            .OfType<VBTypeMemberSymbol>().ToArray();
        (string Name, VBType Type)[] declared =
        [
            .. members.Where(member => member.ResolvedType is not VBVoidType).Select(member => (member.Name, member.ResolvedType)),
            .. members.SelectMany(
                member => MemberParameters.WithoutMe(MemberParameters.Of(member)),
                (member, parameter) => ($"{member.Name}({parameter.Name})", parameter.ResolvedType)),
        ];

        CollectionAssert.AreEquivalent(
            new[] { "Find", "All", "Value", "Open", "InvalidHandle", "Find(p)", "Text(RHS)", "Changed(p)", "Open(p)" },
            declared.Select(declaration => declaration.Name).ToArray());
        foreach (var (name, type) in declared)
        {
            Assert.IsTrue((type is VBArrayType array ? array.ItemType : type).IsLongPtr, name);
        }
    }

    // a constant declared As LongPtr has the declared type, and its value is one of the type the alias stands for.
    [TestMethod]
    public void ALongPtrConstant_IsDeclaredLongPtr_AndHoldsAValueOfThePointersWidth()
    {
        var (narrow, wide) = (Constant(is64Bit: false), Constant(is64Bit: true));

        Assert.AreSame(VBLongType.LongPtr, narrow.ResolvedType);
        Assert.AreEqual(new VBLongValue(-1), ((LiteralExpressionNode)narrow.Value!).StaticValue);
        Assert.AreSame(VBLongLongType.LongPtr, wide.ResolvedType);
        Assert.AreEqual(new VBLongLongValue(-1L), ((LiteralExpressionNode)wide.Value!).StaticValue);
    }
}
