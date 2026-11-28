using Geef.Atelier.Core.Domain;
using Geef.Sdk;
using Geef.Sdk.Results;
using Geef.Sdk.Runtime;

namespace Geef.Atelier.Infrastructure.Pipeline;

/// <summary>Outcome of a finished pipeline run and the number of the iteration whose text was delivered.</summary>
/// <param name="Outcome">What the run delivered.</param>
/// <param name="Iteration">Delivered iteration, or <c>null</c> when no text was delivered.</param>
internal sealed record DeliveredOutcome(RunOutcome Outcome, int? Iteration);

/// <summary>Derives <see cref="DeliveredOutcome"/> from the SDK result of a run that returned normally.</summary>
internal static class DeliveredOutcomeExtensions
{
    /// <summary>
    /// The delivered iteration is <see cref="FinalizedDocument.DeliveredIteration"/> when the finalizer names it. Otherwise converged
    /// runs deliver their last iteration and non-converged runs the best-effort iteration the SDK finalised. A non-converged run with
    /// an empty text delivers nothing.
    /// </summary>
    public static DeliveredOutcome ToDeliveredOutcome(this GeefPipelineResult<FinalizedDocument> result)
    {
        if (result.Success)
            return new DeliveredOutcome(RunOutcome.Converged,
                result.Output?.DeliveredIteration ?? result.History.Records.LastOrDefault()?.Iteration ?? result.TotalIterations);

        if (string.IsNullOrWhiteSpace(result.Output?.Markdown))
            return new DeliveredOutcome(RunOutcome.Failed, null);

        return new DeliveredOutcome(RunOutcome.DeliveredWithOpenPoints, result.Output.DeliveredIteration ?? result.History.BestEffortIteration());
    }

    /// <summary>
    /// Mirrors the SDK's best-effort selection (<c>GeefPipelineRunner.SelectBestIteration</c>): fewest rejected
    /// reviews, most recent iteration as tie-breaker. Must follow the SDK if that rule ever changes.
    /// </summary>
    public static int? BestEffortIteration(this IterationHistory history) =>
        history.Records
            .OrderBy(r => r.EvaluationResult.Reviews.Count(rv => rv.Decision == ReviewDecision.Rejected))
            .ThenByDescending(r => r.Iteration)
            .Select(r => (int?)r.Iteration)
            .FirstOrDefault();
}
