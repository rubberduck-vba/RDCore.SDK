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

    /// <summary>
    /// Whether a parameter is the implicit <c>Me</c> of a class member: the receiver the call gives implicitly, its parameter 0 (<see cref="VBParameterSymbol.IsImplicitMe"/>).
    /// </summary>
    /// <param name="parameter">A parameter of a member.</param>
    public static bool IsMe(VBParameterSymbol parameter) => parameter.IsImplicitMe;

    /// <summary>
    /// The parameters a call's arguments are matched to: <paramref name="parameters"/> without the implicit <c>Me</c>, which the call gives and no argument is for.
    /// </summary>
    /// <param name="parameters">The parameters of a member, <see cref="Of"/> or a list taken from it.</param>
    public static ImmutableArray<VBParameterSymbol> WithoutMe(ImmutableArray<VBParameterSymbol> parameters)
        => parameters is [var first, ..] && IsMe(first) ? parameters.RemoveAt(0) : parameters;

    /// <inheritdoc cref="WithoutMe(ImmutableArray{VBParameterSymbol})"/>
    public static IEnumerable<VBParameterSymbol> WithoutMe(IEnumerable<VBParameterSymbol> parameters) => parameters.Where(parameter => !IsMe(parameter));
}
