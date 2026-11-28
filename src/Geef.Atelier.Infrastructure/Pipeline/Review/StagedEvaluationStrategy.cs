using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Infrastructure.Pipeline.Direct;
using Geef.Atelier.Infrastructure.Pipeline.Direct.FactCheck;
using Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;
using Geef.Sdk.Context;
using Geef.Sdk.Events;
using Geef.Sdk.Policies;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>
/// The evaluation of a run with review rounds. A check round runs every reviewer side by side (the gates limit the calls); in a
/// recheck a model reviewer that failed with both providers gets a third attempt at the end of the round when the budget allows it.
/// The round is then closed: the first version becomes the best one, later versions are judged by <see cref="AcceptanceRule"/>. A
/// style round runs the checks without a model, then the comparison, then settles the round (<see cref="StyleRoundSettlement"/>).
/// Every closed round is announced with <see cref="RoundDecidedEvent"/>, which reaches the event sink after the execution of the
/// iteration. Errors of its own never end the run.
/// </summary>
internal sealed class StagedEvaluationStrategy(
    ReviewLedger ledger,
    StyleRoundSettlement settlement,
    IRunWarningSink warnings,
    IGeefEventSink events,
    Guid runId,
    ILogger<StagedEvaluationStrategy> logger) : IEvaluationStrategy
{
    private static readonly (string Reviewer, FindingSource Source, ModelSlot Slot)[] ModelReviewers =
    [
        (SourceFactCheckReviewer.ReviewerName, FindingSource.Facts, ModelSlot.FactReviewer),
        (SystemCrew.RequirementsReviewName, FindingSource.Requirements, ModelSlot.RequirementsReviewer),
        (SystemCrew.ReaderReviewName, FindingSource.Reader, ModelSlot.ReaderReviewer),
    ];

    /// <inheritdoc/>
    public async Task<EvaluationAggregate> ExecuteAsync(IReadOnlyList<IReviewer> reviewers, IRunContext context,
        CancellationToken cancellationToken = default)
    {
        var iteration = ReviewerResults.Iteration(context);
        var round = ledger.RoundFor(iteration);
        var results = round?.Kind == RoundKind.StylePass
            ? await StyleRoundAsync(reviewers, context, iteration, cancellationToken)
            : await CheckRoundAsync(reviewers, context, iteration, cancellationToken);

        if (ledger.RoundFor(iteration) is { DecisionCode: { } decision } closed)
        {
            try
            {
                await events.PublishAsync(new RoundDecidedEvent(runId.ToString(), iteration, closed.Kind, decision, DateTimeOffset.UtcNow),
                    cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError("Run {RunId}: the decision of iteration {Iteration} could not be published: {Error}",
                    runId, iteration, ex.ToRedactedLogText());
            }
        }

        return new EvaluationAggregate { Reviews = results };
    }

    private async Task<List<ReviewResult>> CheckRoundAsync(IReadOnlyList<IReviewer> reviewers, IRunContext context, int iteration,
        CancellationToken ct)
    {
        var results = (await Task.WhenAll(reviewers.Select(r => r.ReviewAsync(context, ct)))).ToList();
        try
        {
            await ThirdAttemptsAsync(reviewers, results, context, iteration, ct);
            await CloseCheckRoundAsync(context, iteration, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError("Run {RunId}: the check round of iteration {Iteration} could not be evaluated: {Error}",
                runId, iteration, ex.ToRedactedLogText());
            Abandon(iteration);
        }

        return results;
    }

    private async Task ThirdAttemptsAsync(IReadOnlyList<IReviewer> reviewers, List<ReviewResult> results, IRunContext context,
        int iteration, CancellationToken ct)
    {
        if (!IsRecheck(iteration))
            return;

        var again = new List<int>();
        foreach (var (name, source, slot) in ModelReviewers)
        {
            if (ledger.ReviewFor(iteration, source) is { State: ReviewerState.Failed } && ledger.TimeLeft(slot) > LlmFactChecker.ProxyTimeoutMargin)
                again.AddRange(Enumerable.Range(0, reviewers.Count).Where(i => reviewers[i].Name == name));
        }
        if (again.Count == 0)
            return;

        logger.LogWarning("Run {RunId}: {Count} reviewer(s) of iteration {Iteration} failed; each gets one more attempt.",
            runId, again.Count, iteration);
        var repeated = await Task.WhenAll(again.Select(i => reviewers[i].ReviewAsync(context, ct)));
        for (var k = 0; k < again.Count; k++)
            results[again[k]] = repeated[k];
    }

    private bool IsRecheck(int iteration) =>
        ledger.RoundFor(iteration) is { Kind: RoundKind.Revision or RoundKind.Repair, RevisionFailed: false } round
        && !ledger.IsWithoutRevision(iteration)
        && ledger.Champion is { } champion && champion.Iteration < iteration
        && !string.Equals(round.Text, round.BaseText, StringComparison.Ordinal);

    private async Task CloseCheckRoundAsync(IRunContext context, int iteration, CancellationToken ct)
    {
        var round = ledger.RoundFor(iteration) ?? throw new InvalidOperationException($"Iteration {iteration} has no round.");
        if (round.RevisionFailed || ledger.IsWithoutRevision(iteration) || ledger.Champion is not { } champion || champion.Iteration >= iteration)
        {
            ledger.CloseCheckRound(iteration, null);
            return;
        }

        var asked = context.TryGet(AtelierContextKeys.OrderConstraints, out var constraints) && constraints is not null
            ? constraints.Length
            : null;
        var result = AcceptanceRule.Decide(ledger.RecheckInputFor(iteration) with { Length = asked ?? ledger.Rubric?.Length?.Band });
        ledger.CloseCheckRound(iteration, result);
        logger.LogInformation("Run {RunId}: iteration {Iteration} decided {Decision}.", runId, iteration, result.Decision);
        if (result.Decision == RoundDecision.Unconfirmed)
        {
            await warnings.ReportAsync(runId, RunWarningSources.Review, RunWarningCodes.NotRechecked, ReviewWarningMessages.NotRechecked,
                iteration, ct);
        }
    }

    private void Abandon(int iteration)
    {
        try
        {
            if (ledger.RoundFor(iteration) is { DecisionCode: not null })
                return;
            var first = ledger.Champion is null;
            ledger.CloseCheckRound(iteration, first
                ? null
                : new RecheckResult(RoundDecision.Rejected, new Dictionary<string, FindingStatus>(), [], [], [],
                    ["The checks of this draft could not be evaluated, so it was not used."]));
        }
        catch (Exception ex)
        {
            logger.LogError("Run {RunId}: the check round of iteration {Iteration} could not be closed: {Error}",
                runId, iteration, ex.ToRedactedLogText());
        }
    }

    private async Task<List<ReviewResult>> StyleRoundAsync(IReadOnlyList<IReviewer> reviewers, IRunContext context, int iteration,
        CancellationToken ct)
    {
        var results = new ReviewResult[reviewers.Count];
        var ordered = Enumerable.Range(0, reviewers.Count).Where(i => !IsStyleReviewer(reviewers[i].Name)).ToList();
        var others = await Task.WhenAll(ordered.Select(i => reviewers[i].ReviewAsync(context, ct)));
        for (var k = 0; k < ordered.Count; k++)
            results[ordered[k]] = others[k];

        foreach (var name in new[] { SystemCrew.StyleGuardName, SystemCrew.FidelityReviewName })
        {
            for (var i = 0; i < reviewers.Count; i++)
            {
                if (reviewers[i].Name == name)
                    results[i] = await reviewers[i].ReviewAsync(context, ct);
            }
        }

        try
        {
            settlement.Settle(context, iteration);
        }
        catch (Exception ex)
        {
            logger.LogError("Run {RunId}: the style edit of iteration {Iteration} could not be settled; it is not used: {Error}",
                runId, iteration, ex.ToRedactedLogText());
            settlement.Abandon(iteration);
        }

        return [.. results];
    }

    private static bool IsStyleReviewer(string name) => name is SystemCrew.StyleGuardName or SystemCrew.FidelityReviewName;
}
