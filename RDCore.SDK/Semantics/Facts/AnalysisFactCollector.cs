using RDCore.SDK.Model.Errors.Abstract;
using RDCore.SDK.Model.Types.Abstract;
using System.Collections.Immutable;

namespace RDCore.SDK.Semantics.Facts;

/// <summary>
/// An <see cref="IAnalysisObserver"/> that keeps the facts it is told of, to hand them over as the <see cref="RuntimeFacts"/> of a procedure.
/// </summary>
/// <remarks>
/// <para>
/// A fact is kept once: an instruction that the evaluation arrives at again (a <c>For</c> loop's counter is evaluated by its opener and by its
/// <c>Next</c>) states the same fact about the same code, and the same fact twice is not two facts.
/// </para>
/// <para>
/// Two facts that differ only in that one names a type <c>LongPtr</c> and the other the type it is an alias of (<strong>MS-VBAL §2.2</strong>) are the
/// same fact. The one kept is where the first was told, and each of its types is the <c>LongPtr</c> when either fact names it so
/// (<see cref="DeclaredTypeKinds.IsLongPtr"/>).
/// </para>
/// <para>
/// Not thread-safe, like the analysis it observes.
/// </para>
/// </remarks>
public sealed class AnalysisFactCollector : IAnalysisObserver
{
    private readonly UniqueFacts<ConversionFact> _conversions = new((held, told) => held with
    {
        Source = LongPtrOf(held.Source, told.Source),
        Destination = LongPtrOf(held.Destination, told.Destination),
    });

    private readonly UniqueFacts<OperatorFact> _operations = new((held, told) => held with
    {
        EffectiveType = LongPtrOf(held.EffectiveType, told.EffectiveType),
    });

    private readonly UniqueFacts<StatementFact> _statements = new((held, told) => held is CaseClauseStatementFact clause && told is CaseClauseStatementFact same
        ? clause with
        {
            ComparedIn = LongPtrOf(clause.ComparedIn, same.ComparedIn),
            SpecifiedEffectiveType = LongPtrOf(clause.SpecifiedEffectiveType, same.SpecifiedEffectiveType),
        }
        : held);

    // an error has no type.
    private readonly UniqueFacts<VBErrorInfo> _errors = new((held, _) => held);

    /// <inheritdoc/>
    public void OnConversion(ConversionFact fact) => _conversions.Add(fact);

    /// <inheritdoc/>
    public void OnOperation(OperatorFact fact) => _operations.Add(fact);

    /// <inheritdoc/>
    public void OnStatement(StatementFact fact) => _statements.Add(fact);

    /// <inheritdoc/>
    public void OnError(VBErrorInfo error) => _errors.Add(error);

    /// <summary>
    /// The facts told of since the last time this was called, and forgets them.
    /// </summary>
    /// <param name="isFullyAnalyzed">Whether the code the facts are about was evaluated in full.</param>
    public RuntimeFacts Take(bool isFullyAnalyzed)
        => new(_conversions.Take(), _operations.Take(), _statements.Take(), _errors.Take(), isFullyAnalyzed);

    // of two equal types, the one that says LongPtr, if one does.
    private static T LongPtrOf<T>(T held, T told) where T : VBType? => DeclaredTypeKinds.IsLongPtr(told) == true ? told : held;

    // the facts of one kind, in the order they were first told of. merge makes the fact to keep of the one held and an equal one told later: a fact equal to
    // both, so that its place stays the one it is found by.
    private sealed class UniqueFacts<TFact>(Func<TFact, TFact, TFact> merge) where TFact : notnull
    {
        private readonly List<TFact> _facts = [];
        private readonly Dictionary<TFact, int> _places = [];

        public void Add(TFact fact)
        {
            if (_places.TryGetValue(fact, out var place))
            {
                _facts[place] = merge(_facts[place], fact);
            }
            else
            {
                _places.Add(fact, _facts.Count);
                _facts.Add(fact);
            }
        }

        public ImmutableArray<TFact> Take()
        {
            var facts = ImmutableArray.CreateRange(_facts);
            _facts.Clear();
            _places.Clear();
            return facts;
        }
    }
}
