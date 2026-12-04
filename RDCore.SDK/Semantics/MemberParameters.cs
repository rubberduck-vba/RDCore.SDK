using RDCore.SDK.Model;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;

namespace RDCore.SDK.Semantics;

// the parameters of a member and the Me of a class member, read in one place.
internal static class MemberParameters
{
    // every parameter of a member that has them, a class member's Me included; none for a member that is not a procedure.
    internal static IReadOnlyList<VBParameterSymbol> Of(VBTypeMemberSymbol member)
        => member switch
        {
            VBReturningMemberSymbol returning => returning.Parameters,
            VBProcedureMemberSymbol procedure => procedure.Parameters,
            _ => [],
        };

    // the receiver every member of a class has as its Me, a parameter by reference that the call gives implicitly.
    internal static bool IsMe(VBParameterSymbol parameter)
        => parameter.Name == Tokens.Me && parameter.ParameterKind == ParameterKind.ImplicitByRef;
}
