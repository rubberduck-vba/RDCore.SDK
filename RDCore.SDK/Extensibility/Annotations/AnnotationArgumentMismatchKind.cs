namespace RDCore.SDK.Extensibility.Annotations;

/// <summary>
/// How an annotation's arguments differ from what its declaration says (<see cref="AnnotationArgumentMismatch.Kind"/>).
/// </summary>
public enum AnnotationArgumentMismatchKind
{
    /// <summary>
    /// A parameter that is not optional has no argument: <c>'@KeptMachine</c>, whose key is required, or a gap before a written argument where such a
    /// parameter is (<c>'@ModuleAttribute , 0</c>). A gap in a repeated list is not a mismatch: it is a hole (<see cref="BoundAnnotation.ArgumentsOf"/>).
    /// </summary>
    Missing,

    /// <summary>
    /// An argument comes after the last parameter, which does not repeat: <c>"Admins"</c> of <c>'@Authorize("", "Admins")</c>, whose one parameter is the
    /// policy. It is ignored, as the rest of a comment is: the annotation is still valid (<see cref="BoundAnnotation.IsValid"/>), and the policy is <c>""</c>.
    /// </summary>
    Superfluous,

    /// <summary>
    /// An argument is not written as its parameter takes it (<see cref="AnnotationParameter.Takes"/>, <see cref="AnnotationArgument.MatchesKind"/>):
    /// <c>42</c> of <c>'@Authorize 42</c>, a number where the policy is a text, which is a string or a name.
    /// </summary>
    WrongKind,
}
