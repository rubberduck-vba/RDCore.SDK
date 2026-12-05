using RDCore.SDK.Model;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using System.Collections.Immutable;

namespace RDCore.SDK.Semantics;

/// <summary>
/// The parameters of a member symbol, read in one place.
/// </summary>
public static class MemberParameters
{
    /// <summary>
    /// The parameters a member symbol declares, in order (<strong>MS-VBAL §5.3.1.5</strong>; an <c>Event</c>'s, <strong>§5.2.4.3</strong>).
    /// </summary>
    /// <remarks>
    /// Only the <c>Sub</c>, <c>Function</c> or <c>Property</c> of a class has the implicit <c>Me</c>, as its parameter 0, which is by reference and which the
    /// call gives: an <c>Event</c> never has it, nor does a <c>Declare</c>. That parameter is the SDK's model of the receiver, not one of
    /// MS-VBAL's parameter lists.
    /// </remarks>
    /// <param name="member">
    /// A <c>Sub</c>, <c>Function</c>, <c>Property Get</c>, <c>Property Let</c>, <c>Property Set</c>, <c>Declare</c> or <c>Event</c>, or any other member.
    /// </param>
    /// <returns>
    /// The parameters of <paramref name="member"/>; empty for a member that has no parameter list, such as a field or a constant. A class <c>Sub</c> that
    /// declares none returns its <c>Me</c> alone.
    /// </returns>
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
