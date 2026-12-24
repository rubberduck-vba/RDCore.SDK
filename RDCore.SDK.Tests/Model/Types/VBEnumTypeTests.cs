using RDCore.SDK.Model;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Platform.Components;
using RDCore.SDK.Platform.Protocol;

namespace RDCore.Tests.Model.Types;

/// <summary>
/// <see cref="VBEnumType"/> as a declared type: MS-VBAL §5.2.3.4 makes an enum name in an as-type clause mean the declared
/// type <c>Long</c>, so what a variable of an Enum type holds reads back as a <c>Long</c>.
/// </summary>
[TestClass]
[TestCategory("RD-VBAL §2.4 Static Types")]
public sealed class VBEnumTypeTests
{
    private static readonly Uri Root = TestUri.WorkspaceRoot();

    private static VBEnumMemberSymbol ColourSymbol() => new(Root, TestUri.TestModuleUri(), "Colour", ScopeKind.Module, SymbolKindExt.Enum,
        VBUnknownType.TypeInfo, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public);

    private static VBEnumType Colour()
    {
        var symbol = ColourSymbol();
        return new VBEnumType(symbol, [new VBEnumConstMemberSymbol(
            Root, symbol.Uri, "Red", ScopeKind.Module, SymbolKindExt.EnumMember, SourceRange.Empty, SourceRange.Empty)]);
    }

    // the type of an Enum as one define-symbols request has it: each call reads new symbols and a new type, as each sync of a module does.
    private static VBEnumType Read(string module, string name, int line, params (string Name, int Offset)[] constants)
    {
        var symbols = SymbolDescriptorReader.Read(
            new DefineSymbolsParams
            {
                WorkspaceRoot = Root,
                ModuleName = module,
                Symbols =
                [
                    new SymbolDescriptor
                    {
                        Name = name,
                        Kind = SymbolDescriptorKind.Enum,
                        AccessModifier = AccessModifier.Public,
                        Scope = ScopeKind.Module,
                        Range = new SourceRange(line, 0, line + 3, 8),
                        SelectionRange = new SourceRange(line, 12, line, 18),
                        Members =
                        [
                            .. constants.Select(constant => new SymbolDescriptor
                            {
                                Name = constant.Name,
                                Kind = SymbolDescriptorKind.EnumMember,
                                Scope = ScopeKind.Module,
                                EnumValue = new EnumMemberValue(null, constant.Offset),
                            }),
                        ],
                    },
                ],
            },
            _ => null);

        return (VBEnumType)((VBEnumMemberSymbol)symbols.First()).ResolvedType;
    }

    [TestMethod]
    [DataRow(1, 0, false, DisplayName = "as it was")]
    [DataRow(1, 5, false, DisplayName = "a constant of another value")]
    [DataRow(1, 0, true, DisplayName = "a constant added")]
    [DataRow(4, 0, false, DisplayName = "moved to another line")]
    public void AnEnumReadAgain_IsTheSameType(int line, int offset, bool added)
    {
        var before = Read("Mod1", "Colour", 1, ("Red", 0));

        var after = Read("Mod1", "Colour", line, added ? [("Red", offset), ("Blue", 1)] : [("Red", offset)]);

        Assert.AreNotSame(before, after);
        Assert.AreEqual<VBType>(before, after);
        Assert.AreEqual<VBType>(after, before);
        Assert.AreEqual(before.GetHashCode(), after.GetHashCode());
    }

    [TestMethod]
    [DataRow("Mod1", "Shade", DisplayName = "two names in one module")]
    [DataRow("Mod2", "Colour", DisplayName = "one name in two modules")]
    public void TwoEnums_AreTwoTypes(string module, string name)
        => Assert.AreNotEqual<VBType>(Read("Mod1", "Colour", 1, ("Red", 0)), Read(module, name, 1, ("Red", 0)));

    [TestMethod]
    public void AnEnumTypeOfItsSymbolAlone_IsNamedAsItsSymbol_AndHasNoMembers()
    {
        var symbol = ColourSymbol();

        var type = new VBEnumType(symbol);

        Assert.AreSame(symbol, type.Symbol);
        Assert.AreEqual("Colour", type.Name);
        Assert.IsFalse(type.IsHidden);
        Assert.IsFalse(type.Members.IsDefault);
        Assert.AreEqual(0, type.Members.Length);
    }

    [TestMethod]
    public void AnEnumTypeOfItsConstants_HasThemAsMembers()
        => CollectionAssert.AreEqual(new[] { "Red" }, Colour().Members.Select(member => member.Name).ToArray());

    [TestMethod]
    public void AsDeclaredType_AnEnum_IsLong()
        => Assert.AreEqual(VBLongType.TypeInfo, VBEnumType.AsDeclaredType(Colour()));

    [TestMethod]
    public void AsDeclaredType_AnyOtherType_IsItself()
    {
        Assert.AreEqual(VBLongType.TypeInfo, VBEnumType.AsDeclaredType(VBLongType.TypeInfo));
        Assert.AreEqual(VBIntegerType.TypeInfo, VBEnumType.AsDeclaredType(VBIntegerType.TypeInfo));
        Assert.AreEqual(VBVariantType.TypeInfo, VBEnumType.AsDeclaredType(VBVariantType.TypeInfo));
    }

    [TestMethod]
    public void CreateValue_BindingHandle_IsALongBoundToIt()
    {
        var type = Colour();
        var handle = new ValueBindingHandle(new VBRuntimeValue<int>(1));

        var value = type.CreateValue(handle);

        Assert.IsInstanceOfType<VBLongValue>(value);
        Assert.AreSame(handle, value.Handle);
    }
}
