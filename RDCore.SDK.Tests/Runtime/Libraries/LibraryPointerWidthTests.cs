using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Runtime.Libraries;

namespace RDCore.Tests.Runtime.Libraries;

/// <summary>
/// The pointer width a library's symbols are read for selects the type of <c>LongPtr</c>: <c>LongLong</c> in a 64-bit environment, <c>Long</c> in a 32-bit one.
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
          ]
        }
        """;

    private static VBType ValueType(bool is64Bit)
        => new LibrarySymbolReader(Root, is64Bit).Read([LibraryJson.Read(Library)])
            .OfType<VBClassModuleSymbol>().Single(declared => declared.Name == "Handle")
            .Members.OfType<VBPropertyGetMemberSymbol>().Single().ResolvedType;

    [TestMethod]
    public void ALongPtrMember_ReadFor32Bit_IsTheX86LongPtr()
        => Assert.AreSame(VBLongPtrType_x86.TypeInfo, ValueType(is64Bit: false));

    [TestMethod]
    public void ALongPtrMember_ReadFor64Bit_IsTheX64LongPtr()
        => Assert.AreSame(VBLongPtrType_x64.TypeInfo, ValueType(is64Bit: true));
}
