namespace RDCore.SDK.Extensibility.Annotations;

/// <summary>
/// How an annotation's arguments differ from what its declaration says (<see cref="AnnotationArgumentMismatch.Kind"/>).
/// </summary>
public enum AnnotationArgumentMismatchKind
{
    /// <summary>
    /// A parameter that is not optional has no argument: <c>'@KeptMachine</c>, whose key is required.
    /// </summary>
    Missing,

    /// <summary>
    /// An argument comes after the last parameter, which does not repeat: <c>"Admins"</c> of <c>'@Authorize("", "Admins")</c>, whose one parameter is the
    /// policy.
    /// </summary>
    Superfluous,

    /// <summary>
    /// An argument is not written as its parameter takes it (<see cref="AnnotationParameter.Takes"/>, <see cref="AnnotationArgument.MatchesKind"/>):
    /// <c>Admins</c> of <c>'@Authorize Admins</c>, a name where the policy is a string.
    /// </summary>
    WrongKind,
}
