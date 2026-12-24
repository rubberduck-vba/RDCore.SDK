using RDCore.SDK.Model.AST.Abstract;
using RDCore.SDK.Model.Source;
using System.Collections.Immutable;

namespace RDCore.SDK.Extensibility.Annotations;

/// <summary>
/// An annotation of the code read against its declaration (<see cref="AnnotationDeclaration.Bind"/>, <see cref="AnnotationCatalogue.Bind"/>): each argument
/// passed to its parameter and read by the kind the parameter takes, and every way the arguments differ from the declaration.
/// </summary>
/// <remarks>
/// The arguments go to the parameters by position; an argument after the last parameter goes to it when it repeats, and is superfluous otherwise. A
/// superfluous argument is ignored: it is listed (<see cref="Mismatches"/>), for an editor to point at, and the annotation is valid without it. The
/// arguments written without parentheses after an annotation that declares no parameter are leftover text instead. A consumer reads the arguments by
/// parameter (<see cref="ArgumentOf"/>, <see cref="ArgumentsOf"/>) only when the annotation is valid (<see cref="IsValid"/>), and reports each of its
/// <see cref="Errors"/> otherwise. A tool that works on what is written, mismatches included, reads <see cref="Arguments"/>.
/// <para>
/// A comment after an annotation starts with a colon (<strong>RD-VBAL §3.0.1.1.1</strong>). Text left over without one makes the annotation invalid,
/// whatever its arguments are (<see cref="AnnotationArgumentMismatchKind.LeftoverText"/>).
/// </para>
/// </remarks>
public sealed class BoundAnnotation
{
    internal BoundAnnotation(AnnotationTriviaNode annotation, AnnotationDeclaration declaration)
    {
        Annotation = annotation;
        Declaration = declaration;
        var parameters = declaration.Parameters;
        Arguments = [.. annotation.Children.Select((node, index) => new AnnotationArgument(index, node,
            index < parameters.Length ? parameters[index] : parameters is [.., { Repeats: true } last] ? last : null))];

        // what follows the name of an annotation that declares no parameter is its argument list only in parentheses; else it is text left over.
        var areArgumentsLeftover = parameters.Length == 0 && !annotation.HasParentheses && !Arguments.IsEmpty;

        var mismatches = ImmutableArray.CreateBuilder<AnnotationArgumentMismatch>();
        foreach (var argument in Arguments)
        {
            if (argument.Parameter is null)
            {
                if (!areArgumentsLeftover)
                {
                    mismatches.Add(new(AnnotationArgumentMismatchKind.Superfluous, null, argument, argument.Range));
                }
            }
            else if (argument.IsLeftOut)
            {
                // a gap in a repeated list is a hole the consumer reads by position; a gap where a required parameter is, is a missing argument.
                if (!argument.Parameter.IsOptional && !argument.Parameter.Repeats)
                {
                    mismatches.Add(new(AnnotationArgumentMismatchKind.Missing, argument.Parameter, argument, argument.Range));
                }
            }
            else if (!argument.MatchesKind)
            {
                mismatches.Add(new(AnnotationArgumentMismatchKind.WrongKind, argument.Parameter, argument, argument.Range));
            }
        }

        // one mismatch for all the text left over, where it starts: the arguments are before what is left over after the line's last annotation.
        SourceRange? leftover = areArgumentsLeftover
            ? new SourceRange(Arguments[0].Range.Start, Arguments[^1].Range.End)
            : annotation.Leftover?.Range;
        if (leftover is { } text)
        {
            mismatches.Add(new(AnnotationArgumentMismatchKind.LeftoverText, null, null, text));
        }

        for (var index = Arguments.Length; index < declaration.MinArguments; index++)
        {
            mismatches.Add(new(AnnotationArgumentMismatchKind.Missing, parameters[index], null, annotation.SourceLocation.Range));
        }

        Mismatches = mismatches.ToImmutable();
        Errors = [.. Mismatches.Where(mismatch => mismatch.Kind is not AnnotationArgumentMismatchKind.Superfluous)];
    }

    /// <summary>
    /// The annotation, as the parser reads it.
    /// </summary>
    public AnnotationTriviaNode Annotation { get; }

    /// <summary>
    /// Its declaration.
    /// </summary>
    public AnnotationDeclaration Declaration { get; }

    /// <summary>
    /// Every argument, in the order it is written, each with its parameter and whether it is of the kind the parameter takes.
    /// </summary>
    public ImmutableArray<AnnotationArgument> Arguments { get; }

    /// <summary>
    /// Every way the arguments differ from the declaration: each argument that is superfluous, of the wrong kind, or left out before a written one (a gap,
    /// <c>'@Annotation , "b"</c>) where the parameter is required and does not repeat, in the order they are written; then the text left over, once, where
    /// it starts; then a missing argument for each required parameter after the last argument written, in the order of the parameters. Empty when they
    /// match.
    /// </summary>
    public ImmutableArray<AnnotationArgumentMismatch> Mismatches { get; }

    /// <summary>
    /// The mismatches that make the annotation invalid (<see cref="IsValid"/>): each missing argument, each argument of the wrong kind and the text left
    /// over, in the order of <see cref="Mismatches"/>, superfluous arguments left out (they are ignored). Empty when the arguments can be read.
    /// </summary>
    /// <remarks>
    /// A consumer that refuses an invalid annotation reports these; an editor that points at every difference reports <see cref="Mismatches"/>.
    /// </remarks>
    public ImmutableArray<AnnotationArgumentMismatch> Errors { get; }

    /// <summary>
    /// Whether the arguments can be read by parameter: none is missing or of the wrong kind, and no text is left over (<see cref="Errors"/> is empty). A
    /// superfluous argument is ignored: it is a mismatch an editor can report, and the annotation is still valid.
    /// </summary>
    public bool IsValid => Errors.IsEmpty;

    /// <summary>
    /// The argument of a parameter that does not repeat.
    /// </summary>
    /// <param name="parameter">The name of the parameter, as the declaration writes it (<see cref="AnnotationParameter.Name"/>); case matters.</param>
    /// <returns>
    /// The argument; <see langword="null"/> when the parameter is optional and its argument is not written, or is left out before a written one
    /// (<c>'@Service , "Transient"</c> has no name).
    /// </returns>
    /// <exception cref="ArgumentException">
    /// The declaration has no parameter of that name, or the parameter repeats, whose arguments <see cref="ArgumentsOf"/> gives.
    /// </exception>
    /// <exception cref="InvalidOperationException">The annotation is not valid (<see cref="IsValid"/>).</exception>
    public AnnotationArgument? ArgumentOf(string parameter)
    {
        var position = PositionOf(parameter);
        if (Declaration.Parameters[position].Repeats)
        {
            throw new ArgumentException($"Parameter '{parameter}' of '@{Declaration.Name} repeats: read its arguments with ArgumentsOf.", nameof(parameter));
        }

        return ArgumentsAt(position) is [var argument] ? argument : null;
    }

    /// <summary>
    /// The arguments of a parameter, in the order they are written: the list of one that repeats; one argument, or none when it is optional and left out, for
    /// one that does not.
    /// </summary>
    /// <remarks>
    /// A list keeps each argument left out between two written ones as a hole, so that each value keeps its position: <c>'@TestCase 1, , 3</c> gives three
    /// arguments, the second one left out (<see cref="AnnotationArgument.IsLeftOut"/>), whose value accessors throw.
    /// </remarks>
    /// <param name="parameter">The name of the parameter, as the declaration writes it (<see cref="AnnotationParameter.Name"/>); case matters.</param>
    /// <exception cref="ArgumentException">The declaration has no parameter of that name.</exception>
    /// <exception cref="InvalidOperationException">The annotation is not valid (<see cref="IsValid"/>).</exception>
    public ImmutableArray<AnnotationArgument> ArgumentsOf(string parameter) => ArgumentsAt(PositionOf(parameter));

    // the arguments passed to the parameter at a position: the one written there, and every one after it when it repeats (it is the last: the declaration
    // is well-formed, which Bind requires).
    private ImmutableArray<AnnotationArgument> ArgumentsAt(int position)
    {
        if (!IsValid)
        {
            throw new InvalidOperationException(
                $"An argument of '@{Annotation.Name} is missing or of the wrong kind, or text is left over after it: report its Errors instead.");
        }

        return Declaration.Parameters[position].Repeats ? Arguments[Math.Min(position, Arguments.Length)..]
            : position < Arguments.Length && !Arguments[position].IsLeftOut ? [Arguments[position]]
            : [];
    }

    private int PositionOf(string parameter)
        => Array.FindIndex(Declaration.Parameters, declared => string.Equals(declared.Name, parameter, StringComparison.Ordinal)) is var position and >= 0
            ? position
            : throw new ArgumentException($"'@{Declaration.Name} has no parameter named '{parameter}'.", nameof(parameter));
}
