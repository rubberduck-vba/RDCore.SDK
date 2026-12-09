using NSubstitute;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Shared;

namespace RDCore.Tests.Runtime;

[TestClass]
public sealed class ExternalCallProviderTests
{
    // a provider that says what its members reach, and says nothing of arguments.
    private sealed class OneCategoryProvider(ExecutionCategory category) : IExternalCallProvider
    {
        public bool CanDispatch(ExternalCallRequest request) => true;

        public ExecutionCategory CategoryOf(ExternalCallRequest request) => category;

        public RuntimeSemanticsEvaluationResult Dispatch(ExternalCallRequest request, IRuntimeSymbolResolver resolver) => throw new NotSupportedException();
    }

    // a call decided with its arguments, by a provider that decides its members by themselves: as the member is decided.
    [TestMethod]
    public void AProviderThatSaysNothingOfArguments_DecidesACallWithThem_AsItDecidesTheMember()
    {
        IExternalCallProvider provider = new OneCategoryProvider(ExecutionCategory.Registry);
        var request = new ExternalCallRequest(ClassLifecycleInterface.Initialize, []);

        Assert.AreEqual(ExecutionCategory.Registry, provider.CategoryOf(request, Substitute.For<IRuntimeSymbolResolver>()));
        Assert.IsFalse(provider.CategoryDependsOnArguments(request.Member));
    }
}
