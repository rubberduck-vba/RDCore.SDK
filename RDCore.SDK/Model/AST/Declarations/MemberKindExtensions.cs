namespace RDCore.SDK.Model.AST.Declarations;

/// <summary>
/// What a <see cref="MemberKind"/> says of the member it describes.
/// </summary>
public static class MemberKindExtensions
{
    /// <summary>
    /// Whether a member is a procedure written in the module: a <c>Sub</c>, a <c>Function</c>, or a <c>Property Get</c>, <c>Let</c> or <c>Set</c>
    /// (<strong>MS-VBAL §5.3.1</strong>). A <c>Declare</c> statement is not one: its procedure has no body in the module.
    /// </summary>
    /// <param name="kind">The kind of the member.</param>
    /// <returns><see langword="true"/> for a procedure with a body in the module.</returns>
    public static bool IsProcedure(this MemberKind kind)
        => kind is MemberKind.Procedure or MemberKind.Function or MemberKind.PropertyGet or MemberKind.PropertyLet or MemberKind.PropertySet;

    /// <summary>
    /// Whether a member is one of the procedures of a property: a <c>Property Get</c>, a <c>Property Let</c> or a <c>Property Set</c>
    /// (<strong>MS-VBAL §5.3.1</strong>). A <c>Sub</c>, a <c>Function</c>, a <c>Declare</c> statement and an <c>Event</c> are not one.
    /// </summary>
    /// <param name="kind">The kind of the member.</param>
    /// <returns><see langword="true"/> for an accessor of a property.</returns>
    public static bool IsProperty(this MemberKind kind) => kind is MemberKind.PropertyGet or MemberKind.PropertyLet or MemberKind.PropertySet;

    /// <summary>
    /// The rank of an accessor of a property (<strong>MS-VBAL §5.3.1</strong>) in the order the diagnostic for misplaced accessors (RDC00319) asks its
    /// accessors to be written in: <c>Property Get</c> first, then <c>Property Let</c>, then <c>Property Set</c>. MS-VBA accepts them in any order; the
    /// refactoring that moves an accessor keeps this one.
    /// </summary>
    /// <param name="kind">The kind of the member.</param>
    /// <returns>
    /// <c>0</c> for a <c>Get</c>, <c>1</c> for a <c>Let</c>, <c>2</c> for a <c>Set</c>; <see langword="null"/> for any other kind of member.
    /// </returns>
    public static int? AccessorRank(this MemberKind kind) => kind switch
    {
        MemberKind.PropertyGet => 0,
        MemberKind.PropertyLet => 1,
        MemberKind.PropertySet => 2,
        _ => null,
    };
}
