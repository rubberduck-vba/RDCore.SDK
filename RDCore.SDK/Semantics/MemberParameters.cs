using RDCore.SDK.Model;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using System.Collections.Immutable;

namespace RDCore.SDK.Semantics;

/// <summary>
/// The parameters of a member symbol, read in one place, and the Me of a class member.
/// </summary>
public static class MemberParameters
{
    /// <summary>
    /// The parameters a member symbol declares (MS-VBAL §5.3.1.5), in order, a class member's implicit Me, its parameter 0, included.
    /// </summary>
    /// <param name="member">
    /// A <c>Sub</c>, <c>Function</c>, <c>Property Get</c>, <c>Property Let</c>, <c>Property Set</c>, <c>Declare</c> or <c>Event</c>, or any other member.
    /// </param>
    /// <returns>The parameters of <paramref name="member"/>; empty for a member that declares none, such as a field or a constant.</returns>
    public static ImmutableArray<VBParameterSymbol> Of(VBTypeMemberSymbol member)
        => member switch
        {
            VBReturningMemberSymbol returning => returning.Parameters,
            VBProcedureMemberSymbol procedure => procedure.Parameters,
            VBEventMemberSymbol declaredEvent => declaredEvent.Parameters,
            _ => [],
        };

    // the receiver every member of a class has as its Me, a parameter by reference that the call gives implicitly.
    internal static bool IsMe(VBParameterSymbol parameter)
        => parameter.Name == Tokens.Me && parameter.ParameterKind == ParameterKind.ImplicitByRef;
}
