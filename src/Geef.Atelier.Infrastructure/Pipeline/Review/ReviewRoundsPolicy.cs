using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Sdk.Policies;
using Geef.Sdk.Results;
using Geef.Sdk.Runtime;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>
/// The convergence policy of a run with review rounds: <see cref="RoundPlanner.Decide"/> says what the next iteration does (stored with
/// <see cref="ReviewLedger.SetNext"/>), and at the end <see cref="OutcomeRule"/> says whether the run converged, whatever the reason the
/// revision loop stopped. A run that did not converge gets the fixed sentence of its stop reason. A run that only caught up the style
/// edit keeps the outcome of the run it caught up. Besides the next step and the end it writes nothing, can be asked again, and never
/// throws: an error ends the run with the best version.
/// </summary>
internal sealed class ReviewRoundsPolicy(
    ReviewLedger ledger,
    ReviewOptions review,
    StylePassOptions style,
    DirectOptions direct,
    ILogger<ReviewRoundsPolicy> logger) : IConvergencePolicy
{
    /// <summary>Sentence of a run that wrote every allowed version and still has open points.</summary>
    public const string MaxVersionsMessage = "Some points were still open after the last revision.";

    /// <summary>Sentence of a run whose revisions stopped improving the text.</summary>
    public const string NoProgressMessage = "Two revisions in a row did not improve the text, so the best version so far was kept.";

    /// <summary>Sentence of a run that ran out of time or calls, or whose revision could not be written.</summary>
    public const string LimitMessage = "The time or work limit was reached before all open points were resolved.";

    /// <summary>Sentence of a run whose checks could not all be carried out.</summary>
    public const string NotCheckedMessage = "Not all checks could be carried out, so this text counts as not fully checked.";

    /// <inheritdoc/>
    public ConvergenceDecision Evaluate(IterationHistory history, EvaluationAggregate currentAggregate, TimeSpan elapsed)
    {
        try
        {
            return Decide(history.Count);
        }
        catch (Exception ex)
        {
            logger.LogError("Run {RunId}: the next step could not be decided; the best version is delivered: {Error}",
                ledger.RunId, ex.ToRedactedLogText());
            return Abandon();
        }
    }

    /// <summary>Whether both the first round and the round of the best version had enough reviewers answering.</summary>
    internal static bool FullyChecked(ReviewLedger ledger) =>
        ledger.Champion is { } champion && Enough(ledger.AnsweredIn(1)) && Enough(ledger.AnsweredIn(champion.Iteration));

    private static bool Enough(IReadOnlySet<FindingSource> answered) =>
        OutcomeRule.IsConverged([], [], answered, answered);

    private ConvergenceDecision Decide(int iterations)
    {
        if (ledger.Delivered is null && ledger.Rounds.LastOrDefault() is { Kind: RoundKind.StylePass } latest
            && ledger.StyleRoundFor(latest.Iteration)?.Settlement is null)
            DeliverChecked(StylePassReasons.Service);

        if (ledger.Delivered is null)
        {
            var state = ledger.ToRoundState(iterations, ledger.Elapsed, ledger.StyleUnavailable is null);
            var plan = RoundPlanner.Decide(state, review, style, direct);
            ledger.SetNext(plan);
            if (plan.Next != NextStep.Finish)
                return ConvergenceDecision.Continue;
        }
        else
        {
            ledger.SetNext(new RoundPlan(NextStep.Finish, null));
        }

        return Finish();
    }

    private ConvergenceDecision Finish()
    {
        if (ledger.Delivered is null)
            DeliverChecked(ledger.StyleUnavailable ?? StylePassReasons.Time);

        if (Converged())
        {
            ledger.SetStopMessage(null);
            return ConvergenceDecision.Approved;
        }

        var reason = ledger.Predecessor is { RestyleOnly: true, Report.Review: { } earlier } ? earlier.Stop : ledger.Stop;
        var (decision, message) = reason switch
        {
            ReviewStopReason.MaxVersions => (ConvergenceDecision.StopMaxAttemptsReached, MaxVersionsMessage),
            ReviewStopReason.NoProgress => (ConvergenceDecision.StopStagnant, NoProgressMessage),
            ReviewStopReason.Budget or ReviewStopReason.RevisionFailed => (ConvergenceDecision.StopTimeBudgetReached, LimitMessage),
            _ => (ConvergenceDecision.AbortReviewerUnavailable, NotCheckedMessage),
        };
        ledger.SetStopMessage(message);
        return decision;
    }

    private bool Converged()
    {
        if (ledger.Predecessor is { RestyleOnly: true } caughtUp)
            return caughtUp.Converged;
        return ledger.Champion is { } champion
            && OutcomeRule.IsConverged(ledger.OpenFindings(champion.Iteration), ledger.VerdictsFor(champion.Iteration),
                ledger.AnsweredIn(1), ledger.AnsweredIn(champion.Iteration), ledger.Rubric);
    }

    private void DeliverChecked(string reason)
    {
        if (ledger.Champion is { } champion)
            ledger.SetDelivered(new DeliveredText(champion.Text, champion.Iteration, StylePassState.NotApplied, reason));
    }

    private ConvergenceDecision Abandon()
    {
        try
        {
            if (ledger.Delivered is null)
                DeliverChecked(ledger.StyleUnavailable ?? StylePassReasons.Service);
            ledger.SetNext(new RoundPlan(NextStep.Finish, ReviewStopReason.Budget));
            ledger.SetStopMessage(LimitMessage);
        }
        catch (Exception ex)
        {
            logger.LogError("Run {RunId}: the best version could not be stored: {Error}", ledger.RunId, ex.ToRedactedLogText());
        }

        return ConvergenceDecision.StopTimeBudgetReached;
    }
}
