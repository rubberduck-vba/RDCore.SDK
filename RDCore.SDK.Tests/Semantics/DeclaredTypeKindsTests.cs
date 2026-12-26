using RDCore.SDK.Model;
using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Types.Complex;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Semantics;
using System.Collections.Immutable;

namespace RDCore.Tests.Semantics;

/// <summary>
/// The kind of a declared type (MS-VBAL §2.1), which an expression's fact carries over the wire: an analyzer tells an object of a class from a record of a
/// user-defined type by it, without the type's declaration.
/// </summary>
[TestClass]
public sealed class DeclaredTypeKindsTests
{
    private static readonly Uri Root = new("file://rdcore-test");

    private static VBClassType Widget() => new(new VBClassModuleSymbol(Root, Root, "Widget"), []);

    private static VBUserDefinedType Point()
    {
        var uri = new Uri("file://rdcore-test#Point");
        return new VBUserDefinedType(new VBUserDefinedTypeMemberSymbol(uri, uri, "Point", ScopeKind.Module, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public), []);
    }

    private static VBEnumType Colour() => new(new VBEnumMemberSymbol(Root, Root, "Colour", ScopeKind.Module, SymbolKindExt.Enum, VBUnknownType.TypeInfo,
        SourceRange.Empty, SourceRange.Empty, AccessModifier.Public));

    public static IEnumerable<object?[]> Types() =>
    [
        [VBLongType.TypeInfo, DeclaredTypeKind.Intrinsic, false],
        [VBStringType.TypeInfo, DeclaredTypeKind.Intrinsic, false],
        [VBVariantType.TypeInfo, DeclaredTypeKind.Variant, false],
        [VBEmptyType.TypeInfo, DeclaredTypeKind.Variant, false],
        [VBObjectType.TypeInfo, DeclaredTypeKind.Object, false],
        [Widget(), DeclaredTypeKind.Class, false],
        [Point(), DeclaredTypeKind.UserDefinedType, false],
        [Colour(), DeclaredTypeKind.Enum, false],
        [new VBResizableArrayType(Widget()), DeclaredTypeKind.Class, true],
        [new VBFixedSizeArrayType(VBLongType.TypeInfo), DeclaredTypeKind.Intrinsic, true],
        [VBUnknownType.TypeInfo, null, false],
        [null, null, false],
    ];

    [TestMethod]
    [DynamicData(nameof(Types))]
    public void TheKindOfADeclaredType_IsWhatAValueOfItIs(VBType? type, DeclaredTypeKind? kind, bool isArray)
        => Assert.AreEqual((kind, isArray), DeclaredTypeKinds.Of(type));

    private static VBEnumType EnumNamedLongPtr() => new(new VBEnumMemberSymbol(Root, Root, "LongPtr", ScopeKind.Module, SymbolKindExt.Enum,
        VBUnknownType.TypeInfo, SourceRange.Empty, SourceRange.Empty, AccessModifier.Public));

    public static IEnumerable<object?[]> LongPtrs() =>
    [
        [VBLongLongType.LongPtr, true],
        [VBLongType.LongPtr, true],
        [VBLongLongType.TypeInfo, false],
        [VBLongType.TypeInfo, false],
        [VBVariantType.TypeInfo, false],
        [new VBResizableArrayType(VBLongLongType.LongPtr), true],
        [new VBFixedSizeArrayType(VBLongType.LongPtr), true],
        [new VBResizableArrayType(VBLongLongType.TypeInfo), false],
        [EnumNamedLongPtr(), false],
        [VBUnknownType.TypeInfo, null],
        [new VBResizableArrayType(VBUnknownType.TypeInfo), null],
        [null, null],
    ];

    // MS-VBAL §2.2: the alias is told from the type it stands for, and from a type of the project that has its name.
    [TestMethod]
    [DynamicData(nameof(LongPtrs))]
    public void ADeclaredType_IsLongPtrWhenItOrItsElementsAreDeclaredSo(VBType? type, bool? isLongPtr)
        => Assert.AreEqual(isLongPtr, DeclaredTypeKinds.IsLongPtr(type));

    public static IEnumerable<object?[]> Names() =>
    [
        [VBLongType.TypeInfo, "Long"],
        [Widget(), "Widget"],
        [new VBResizableArrayType(Widget()), "Widget"],
        [new VBFixedSizeArrayType(VBLongType.TypeInfo), "Long"],
        [null, null],
    ];

    // one convention on the wire: an array is named as its elements' type, and whether it is an array travels apart, as a symbol descriptor names it.
    [TestMethod]
    [DynamicData(nameof(Names))]
    public void TheNameOfADeclaredType_IsThatOfItsElementsForAnArray(VBType? type, string? name)
        => Assert.AreEqual(name, DeclaredTypeKinds.NameOf(type));

    private static VBClassType ClassOf(string library, string name, bool ofSourceProject = false)
        => new((VBClassModuleSymbol)new VBClassModuleSymbol(Root, Root, name)
            .With(SymbolProperties.Library, library)
            .With(SymbolProperties.OfSourceProject, ofSourceProject), []);

    public static IEnumerable<object?[]> Libraries() =>
    [
        [ClassOf("Scripting", "Dictionary"), "Scripting"],
        [ClassOf("Common", "Configuration", ofSourceProject: true), "Common"],
        [new VBResizableArrayType(ClassOf("Common", "Configuration", ofSourceProject: true)), "Common"],
        [Widget(), null],
        [Colour(), null],
        [Point(), null],
        [VBLongType.TypeInfo, null],
        [VBUnknownType.TypeInfo, null],
        [null, null],
    ];

    [TestMethod]
    [DynamicData(nameof(Libraries))]
    public void TheLibraryOfADeclaredType_IsThatOfItsClass(VBType? type, string? library)
        => Assert.AreEqual(library, DeclaredTypeKinds.LibraryOf(type));

    [TestMethod]
    [DataRow("Long", false, "Long", DisplayName = "a Long")]
    [DataRow("Widget", true, "Widget()", DisplayName = "an array of a class")]
    public void ADeclaredTypeThatTravels_IsWrittenAsAFunctionsResultWritesIt(string name, bool isArray, string written)
        => Assert.AreEqual(written, DeclaredTypeKinds.Written(name, isArray));

    // MS-VBAL §5.2.3.1.3: declared with bounds is fixed-size, declared with an empty list of them is resizable.
    [TestMethod]
    [DataRow(true, true, DisplayName = "a fixed-size array")]
    [DataRow(false, true, DisplayName = "a resizable array")]
    [DataRow(false, false, DisplayName = "a type that is no array")]
    public void AnExpressionsFact_TravelsWithWhetherItsDeclaredTypeIsAFixedSizeArray(bool isFixedSize, bool isArray)
    {
        VBType type = isFixedSize ? new VBFixedSizeArrayType(Point()) : isArray ? new VBResizableArrayType(Point()) : Point();
        var fact = new ExpressionFact(new SyntaxNodeId("/Module1.bas", [2, 0]), new SourceLocation(Root, SourceRange.Empty), type,
            ExpressionClassification.Variable, null, default);

        var read = PlatformJson.Deserialize<ExpressionFactDto>(PlatformJson.Serialize(ExpressionFactDto.From(fact)));

        Assert.AreEqual((isArray, isFixedSize), (read.IsArray, read.IsFixedSize));
        Assert.AreEqual(isFixedSize, DeclaredTypeKinds.IsFixedSize(type));
    }

    [TestMethod]
    public void AnExpressionsFact_TravelsWithTheKindOfItsDeclaredType()
    {
        var fact = new ExpressionFact(new SyntaxNodeId("/Module1.bas", [2, 0]), new SourceLocation(Root, SourceRange.Empty), new VBResizableArrayType(Point()),
            ExpressionClassification.Variable, null, default);

        var dto = ExpressionFactDto.From(fact);

        Assert.AreEqual("Point", dto.DeclaredType);
        Assert.AreEqual(DeclaredTypeKind.UserDefinedType, dto.TypeKind);
        Assert.IsTrue(dto.IsArray);
        var read = PlatformJson.Deserialize<ExpressionFactDto>(PlatformJson.Serialize(dto));
        Assert.AreEqual("Point", read.DeclaredType);
        Assert.AreEqual(DeclaredTypeKind.UserDefinedType, read.TypeKind);
        Assert.IsTrue(read.IsArray);
    }
}
