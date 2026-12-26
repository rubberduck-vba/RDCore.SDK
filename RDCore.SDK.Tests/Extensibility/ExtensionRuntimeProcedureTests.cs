using System.Diagnostics.CodeAnalysis;
using RDCore.SDK.Extensibility.Libraries;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Types.Abstract;
using RDCore.SDK.Model.Values.Abstract;
using RDCore.SDK.Model.Values.Intrinsic;
using RDCore.SDK.Model.Values.Runtime;
using RDCore.SDK.Runtime.Shared;

namespace RDCore.Tests.Extensibility;

/// <summary>
/// <see cref="IExtensionRuntime.TryGetProcedure"/> of a host that does not say.
/// </summary>
[TestClass]
public sealed class ExtensionRuntimeProcedureTests
{
    // a host written before the member: it has the interface's own body.
    private sealed class HostThatDoesNotSay : IExtensionRuntime
    {
        public IExtensionComparison Compare => throw new NotSupportedException();

        public IExtensionJson Json => throw new NotSupportedException();

        public RuntimeSemanticsEvaluationResult LetCoerce(VBTypedValue value, VBType type) => throw new NotSupportedException();

        public VBObjectValue Wrap(object handle, string className, Action<object>? released = null) => throw new NotSupportedException();

        public bool TryUnwrap<T>(IRuntimeValue value, [NotNullWhen(true)] out T? handle) where T : class => throw new NotSupportedException();

        public VBTypedValue Hold(object handle, VBTypedValue value) => throw new NotSupportedException();

        public RuntimeSemanticsEvaluationResult Error(int number, SourceLocation location, string verbose) => throw new NotSupportedException();

        public RuntimeSemanticsEvaluationResult Error(int number, string? description, string? source, SourceLocation location, string verbose)
            => throw new NotSupportedException();

        public void Report(string kind, string? message, SourceLocation callSite) => throw new NotSupportedException();
    }

    [TestMethod]
    public void AHostThatDoesNotSay_AnswersThatThereIsNoProcedure()
    {
        IExtensionRuntime runtime = new HostThatDoesNotSay();

        Assert.IsFalse(runtime.TryGetProcedure(new VBStringValue("Factories.Clock"), out var procedure));
        Assert.IsNull(procedure);
    }
}
