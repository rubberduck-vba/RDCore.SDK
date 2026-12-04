using NSubstitute;
using RDCore.SDK.Extensibility.Libraries;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Types;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Bindings;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Libraries;
using RDCore.SDK.Runtime.Shared;

namespace RDCore.Tests.Extensibility;

/// <summary>
/// A call to a library's provider read through <see cref="ExtensionCall"/>, on the members of a library read as the platform reads one: its target, its
/// receiver, its arguments as their parameters declare them, and the errors it raises through the library's runtime.
/// </summary>
[TestClass]
public sealed class ExtensionCallTests
{
    private static readonly Uri Root = new("file:///c:/ws/");
    private static readonly SourceLocation Site = new(new Uri("file:///c:/ws/Module1.bas"), new SourceRange(new(3, 4), new(3, 20)));

    private static readonly string Library = $$"""
        {
          "formatVersion": {{LibraryJson.CurrentFormatVersion}},
          "name": "Acme",
          "classes": [
            {
              "name": "Widget",
              "members": [ { "name": "Resize", "parameters": [ { "name": "Width", "type": "Long" }, { "name": "Label", "isOptional": true } ] } ]
            }
          ],
          "modules": [
            {
              "name": "Factory",
              "members": [
                { "name": "Make", "type": "Widget", "parameters": [ { "name": "Name", "type": "String" }, { "name": "Size", "isOptional": true } ] },
                { "name": "Use", "parameters": [ { "name": "Item", "type": "Object" } ] }
              ]
            }
          ]
        }
        """;

    private static readonly IReadOnlyDictionary<string, VBTypeMemberSymbol> Members = new LibrarySymbolReader(Root, true).Read([LibraryJson.Read(Library)])
        .SelectMany(symbol => symbol is VBClassModuleSymbol { Members: var members } ? [.. members] : new[] { symbol })
        .OfType<VBTypeMemberSymbol>()
        .ToDictionary(member => member.Name);

    private readonly IExtensionRuntime _runtime = Substitute.For<IExtensionRuntime>();
    private readonly IRuntimeSymbolResolver _resolver = Substitute.For<IRuntimeSymbolResolver>();

    private ExtensionCall Call(string member, params IRuntimeValue[] arguments)
        => new(new ExternalCallRequest(Members[member], arguments, Site), _resolver, _runtime);

    [TestMethod]
    public void TheTarget_IsTheMemberTheLibrarysKeyNames()
        => Assert.AreEqual(new ExternalLibraryTarget("Acme", "Widget", "Resize", MemberKind.Method), Call("Resize").Target);

    [TestMethod]
    public void TheParameters_AreTheMembersInTheArgumentsPositions_AClassMembersMeFirst()
    {
        CollectionAssert.AreEqual(new[] { "Me", "Width", "Label" }, Call("Resize").Parameters.Select(parameter => parameter.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "Name", "Size" }, Call("Make").Parameters.Select(parameter => parameter.Name).ToArray());
    }

    [TestMethod]
    public void AClassMembersReceiver_IsItsFirstArgument_AndAModulesProcedureHasNone()
    {
        IRuntimeValue receiver = new VBRuntimeValue<VBRuntimeObjectId>(new VBRuntimeObjectId());

        Assert.AreEqual(receiver, Call("Resize", receiver, new VBLongValue(3).RuntimeValue).Receiver);
        Assert.IsNull(Call("Make", new VBStringValue("x").RuntimeValue).Receiver);
    }

    [TestMethod]
    public void AnArgument_IsReadAsItsParameterDeclaresIt_AndAVariantAsTheValueItHolds()
    {
        var call = Call("Make", new VBStringValue("x").RuntimeValue, new VBVariantValue(new VBLongValue(3)).RuntimeValue);

        Assert.AreEqual("x", ((VBStringValue)call.Value(0)!).Value);
        Assert.AreEqual(3, ((VBLongValue)call.Value(1)!).Value);
    }

    // MS-VBAL §5.6.9.5: "1" = 1 compares two Variants as Variants, which a String and a Long are not; a provider that compares is given the Variant.
    [TestMethod]
    public void AVariantArgument_AsItsParameterDeclaresIt_IsTheVariant()
    {
        var call = Call("Make", new VBStringValue("x").RuntimeValue, new VBVariantValue(new VBLongValue(3)).RuntimeValue);

        var declared = call.Declared(1);

        Assert.IsInstanceOfType<VBVariantValue>(declared);
        Assert.AreEqual(3, ((VBLongValue)((VBVariantValue)declared).TypedValue).Value);
        Assert.AreEqual("x", ((VBStringValue)call.Declared(0)!).Value);
        Assert.IsNull(call.Declared(2), "no parameter");
    }

    [TestMethod]
    public void AVariantThatHoldsAVariant_IsTheValueAtTheEndOfThem()
    {
        var nested = new VBVariantValue(new VBVariantValue(new VBLongValue(3)));

        Assert.AreEqual(3, ((VBLongValue)Call("Make", new VBStringValue("x").RuntimeValue, nested.RuntimeValue).Value(1)!).Value);
    }

    [TestMethod]
    public void AnOmittedArgument_AndAPositionWithNoParameter_AreNoValue()
    {
        // an Optional Variant parameter the caller omits is given a Variant that holds Missing, as every Variant argument is given.
        var call = Call("Make", new VBStringValue("x").RuntimeValue, new VBVariantValue(VBMissingValue.Missing).RuntimeValue);

        Assert.IsNull(call.Value(1), "omitted");
        Assert.IsNull(call.Value(2), "no parameter");
        Assert.IsNull(call.Coerce(1, VBLongType.TypeInfo), "nothing to coerce");
    }

    // MS-VBAL §5.3.1.11: a ByRef argument is the variable, and the call reads it.
    [TestMethod]
    public void AnArgumentPassedByReference_IsTheValueOfItsVariable()
    {
        var reference = new VBRuntimeReference(new MemoryAddress(42));
        _resolver.TryRead(reference, Arg.Any<VBType?>(), out Arg.Any<IBindingHandle?>()).Returns(read =>
        {
            read[2] = new ValueBindingHandle(new VBRuntimeValue<string>("in the variable"));
            return true;
        });

        Assert.AreEqual("in the variable", ((VBStringValue)Call("Make", reference).Value(0)!).Value);
    }

    // MS-VBAL §5.5.1.2: a value of another type is let-coerced by the runtime, as the code that calls the library coerces; one of the type is itself.
    [TestMethod]
    public void AnArgumentOfAnotherType_IsLetCoercedByTheLibrarysRuntime()
    {
        var text = new VBStringValue("7");
        var coerced = RuntimeSemanticsEvaluationResult.Success(new VBLongValue(7));
        _runtime.LetCoerce(Arg.Is<VBTypedValue>(value => IsSeven(value)), VBLongType.TypeInfo).Returns(coerced);
        var call = Call("Resize", new VBRuntimeValue<VBRuntimeObjectId>(new VBRuntimeObjectId()), new VBLongValue(3).RuntimeValue,
            new VBVariantValue(text).RuntimeValue);

        Assert.AreEqual(coerced, call.Coerce(2, VBLongType.TypeInfo));
        Assert.AreEqual(3, ((VBLongValue)call.Coerce(1, VBLongType.TypeInfo)!.Value.Result!).Value);
        _runtime.Received(1).LetCoerce(Arg.Any<VBTypedValue>(), Arg.Any<VBType>());
    }

    private static bool IsSeven(VBTypedValue value) => value is VBStringValue { Value: "7" };

    [TestMethod]
    public void AnObjectArgument_IsUnwrappedByTheLibrarysRuntime_AndNothingIsNoHandle()
    {
        var identity = new VBRuntimeObjectId();
        var widget = new object();
        _runtime.TryUnwrap(new VBRuntimeValue<VBRuntimeObjectId>(identity), out Arg.Any<object?>()).Returns(unwrap =>
        {
            unwrap[1] = widget;
            return true;
        });

        Assert.IsTrue(Call("Use", new VBObjectValue(identity).RuntimeValue).TryHandle<object>(0, out var handle));
        Assert.AreSame(widget, handle);
        Assert.IsFalse(Call("Use", VBObjectValue.Nothing.RuntimeValue).TryHandle<object>(0, out var none));
        Assert.IsNull(none);
        _runtime.Received(1).TryUnwrap(Arg.Any<IRuntimeValue>(), out Arg.Any<object?>());
    }

    [TestMethod]
    public void AnInvalidArgument_IsError5_AndAMemberTheProviderDoesNotHave_Error438_EachRaisedByTheRuntimeWithTheCall()
    {
        var call = Call("Make", new VBStringValue("x").RuntimeValue);
        var invalid = RuntimeSemanticsEvaluationResult.Success(new VBStringValue("error 5"));
        var unsupported = RuntimeSemanticsEvaluationResult.Success(new VBStringValue("error 438"));
        _runtime.Error(5, Site, $"{call.Request.Describe()}: the name is empty").Returns(invalid);
        _runtime.Error(438, Site, call.Request.Describe()).Returns(unsupported);

        Assert.AreEqual(invalid, call.InvalidArgument("the name is empty"));
        Assert.AreEqual(unsupported, call.NotSupported());
    }
}
