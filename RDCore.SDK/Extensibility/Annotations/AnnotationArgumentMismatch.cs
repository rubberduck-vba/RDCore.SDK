using RDCore.SDK.Model.Source;

namespace RDCore.SDK.Extensibility.Annotations;

/// <summary>
/// A way an annotation's arguments differ from what its declaration says (<see cref="BoundAnnotation.Mismatches"/>), for a consumer to report as its own
/// error or diagnostic.
/// </summary>
/// <param name="Kind">How the arguments differ.</param>
/// <param name="Parameter">
/// The parameter: the one with no argument (<see cref="AnnotationArgumentMismatchKind.Missing"/>), or the one the argument is passed to
/// (<see cref="AnnotationArgumentMismatchKind.WrongKind"/>); <see langword="null"/> for a superfluous argument, which no parameter takes, and for leftover
/// text (<see cref="AnnotationArgumentMismatchKind.LeftoverText"/>).
/// </param>
/// <param name="Argument">
/// The argument: the superfluous one, the one of the wrong kind, or the gap of a missing one left out before a written one
/// (<see cref="AnnotationArgument.IsLeftOut"/>); <see langword="null"/> for a missing argument after the last one written, and for leftover text.
/// </param>
/// <param name="Range">
/// Where to report it: the argument's range, a gap's included; the leftover text's; or the whole annotation's for a missing argument after the last one
/// written, which is written nowhere.
/// </param>
public sealed record class AnnotationArgumentMismatch(
    AnnotationArgumentMismatchKind Kind, AnnotationParameter? Parameter, AnnotationArgument? Argument, SourceRange Range);
