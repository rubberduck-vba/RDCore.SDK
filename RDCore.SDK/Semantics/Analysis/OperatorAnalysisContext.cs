using RDCore.SDK.Runtime;
using RDCore.SDK.Runtime.Shared;

namespace RDCore.SDK.Semantics.Analysis;

/// <summary>
/// Encapsulates the context of an <c>Analyze</c> operation as the results of its successive steps.
/// </summary>
/// <param name="EffectiveTypeResult">
/// The outcome of <em>determining the effective type</em> of the operation, the <strong>first step</strong> of the evaluation process.
/// </param>
/// <param name="EvaluationResult">
/// The outcome of <em>evaluating the result</em> in the current execution context, which is the <strong>third and last step</strong>
/// of the evaluation process.
/// </param>
/// <param name="Comparison">How the operation compares <c>String</c> values where it is analyzed (<strong>MS-VBAL 5.6.9.5</strong>).</param>
public readonly record struct OperatorAnalysisContext(
    DetermineOperatorEffectiveTypeResult EffectiveTypeResult,
    RuntimeSemanticsEvaluationResult EvaluationResult,
    StringComparisonRules Comparison = default)
{ }
