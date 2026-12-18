using RDCore.SDK.Model.AST.Abstract;
using System.Collections.Immutable;

namespace RDCore.SDK.Extensibility.Annotations;

/// <summary>
/// An annotation of the code read against its declaration (<see cref="AnnotationDeclaration.Bind"/>, <see cref="AnnotationCatalogue.Bind"/>): each argument
/// passed to its parameter and read by the kind the parameter takes, and every way the arguments differ from the declaration.
/// </summary>
/// <remarks>
/// The arguments go to the parameters by position; an argument after the last parameter goes to it when it repeats, and is superfluous otherwise. A
/// consumer reads them by parameter (<see cref="ArgumentOf"/>, <see cref="ArgumentsOf"/>) only when they match the declaration (<see cref="IsValid"/>), and
/// reports each mismatch otherwise (<see cref="Mismatches"/>). A tool that works on what is written, mismatches included, reads <see cref="Arguments"/>.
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

        var mismatches = ImmutableArray.CreateBuilder<AnnotationArgumentMismatch>();
        for (var index = Arguments.Length; index < declaration.MinArguments; index++)
        {
            mismatches.Add(new(AnnotationArgumentMismatchKind.Missing, parameters[index], null, annotation.SourceLocation.Range));
        }

        foreach (var argument in Arguments.Where(argument => !argument.MatchesKind))
        {
            mismatches.Add(argument.Parameter is null
                ? new(AnnotationArgumentMismatchKind.Superfluous, null, argument, argument.Range)
                : new(AnnotationArgumentMismatchKind.WrongKind, argument.Parameter, argument, argument.Range));
        }

        Mismatches = mismatches.ToImmutable();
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
    /// Every way the arguments differ from the declaration: a missing argument for each parameter that is not optional and has none, in the order of the
    /// parameters, then each argument that is superfluous or of the wrong kind, in the order they are written. Empty when they match.
    /// </summary>
    public ImmutableArray<AnnotationArgumentMismatch> Mismatches { get; }

    /// <summary>
    /// Whether the arguments match the declaration: none is missing, superfluous or of the wrong kind (<see cref="Mismatches"/> is empty).
    /// </summary>
    public bool IsValid => Mismatches.IsEmpty;

    /// <summary>
    /// The argument of a parameter that does not repeat.
    /// </summary>
    /// <param name="parameter">The name of the parameter, as the declaration writes it (<see cref="AnnotationParameter.Name"/>); case matters.</param>
    /// <returns>The argument; <see langword="null"/> when the parameter is optional and its argument is left out.</returns>
    /// <exception cref="ArgumentException">
    /// The declaration has no parameter of that name, or the parameter repeats, whose arguments <see cref="ArgumentsOf"/> gives.
    /// </exception>
    /// <exception cref="InvalidOperationException">The arguments do not match the declaration (<see cref="IsValid"/>).</exception>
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
    /// <param name="parameter">The name of the parameter, as the declaration writes it (<see cref="AnnotationParameter.Name"/>); case matters.</param>
    /// <exception cref="ArgumentException">The declaration has no parameter of that name.</exception>
    /// <exception cref="InvalidOperationException">The arguments do not match the declaration (<see cref="IsValid"/>).</exception>
    public ImmutableArray<AnnotationArgument> ArgumentsOf(string parameter) => ArgumentsAt(PositionOf(parameter));

    // the arguments passed to the parameter at a position: the one written there, and every one after it when it repeats (it is the last: the declaration
    // is well-formed, which Bind requires).
    private ImmutableArray<AnnotationArgument> ArgumentsAt(int position)
    {
        if (!IsValid)
        {
            throw new InvalidOperationException(
                $"The arguments of '@{Annotation.Name} do not match its declaration ({Mismatches.Length} mismatch(es)): report its Mismatches instead.");
        }

        return Declaration.Parameters[position].Repeats ? Arguments[Math.Min(position, Arguments.Length)..]
            : position < Arguments.Length ? [Arguments[position]]
            : [];
    }

    private int PositionOf(string parameter)
        => Array.FindIndex(Declaration.Parameters, declared => string.Equals(declared.Name, parameter, StringComparison.Ordinal)) is var position and >= 0
            ? position
            : throw new ArgumentException($"'@{Declaration.Name} has no parameter named '{parameter}'.", nameof(parameter));
}
