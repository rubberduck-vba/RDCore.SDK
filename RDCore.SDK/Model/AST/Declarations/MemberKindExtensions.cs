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
}
