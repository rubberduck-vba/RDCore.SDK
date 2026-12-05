using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using System.Collections.Immutable;

namespace RDCore.SDK.Semantics;

/// <summary>
/// The locals of a member symbol, read in one place, as <see cref="MemberParameters"/> reads its parameters.
/// </summary>
public static class MemberLocals
{
    /// <summary>
    /// The variables and constants a member symbol declares in its body, in order (<strong>MS-VBAL §5.4.3.1</strong> for the <c>Dim</c> and
    /// <c>Static</c> variables, <strong>§5.4.3.2</strong> for the <c>Const</c> constants).
    /// </summary>
    /// <remarks>
    /// A member's parameters are not among them: <see cref="MemberParameters.Of"/> reads those.
    /// </remarks>
    /// <param name="member">
    /// A <c>Sub</c>, <c>Function</c>, <c>Property Get</c>, <c>Property Let</c> or <c>Property Set</c>, or any other member.
    /// </param>
    /// <returns>
    /// The locals of <paramref name="member"/>; empty for a member that has no body, such as a field, a constant, a <c>Declare</c> or an <c>Event</c>.
    /// </returns>
    public static ImmutableArray<BoundTypedSymbol> Of(VBTypeMemberSymbol member)
        => member switch
        {
            VBReturningMemberSymbol returning => returning.Locals,
            VBProcedureMemberSymbol procedure => procedure.Locals,
            _ => [],
        };
}
