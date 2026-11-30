namespace Geef.Atelier.Core.Domain.Crew;

/// <summary>
/// Strategy for orchestrating reviewer execution within a single pipeline iteration.
/// Maps to a concrete <c>IEvaluationStrategy</c> implementation in the infrastructure layer. The values are stored as numbers in the
/// snapshot of a run, so each keeps its number.
/// </summary>
public enum EvaluationStrategy
{
    /// <summary>All reviewers run concurrently; all findings are collected. Default.</summary>
    Parallel = 0,

    /// <summary>The stages of a run with review rounds; the pipeline factory of the direct path treats it as <see cref="Parallel"/>.</summary>
    Staged = 4,
}
