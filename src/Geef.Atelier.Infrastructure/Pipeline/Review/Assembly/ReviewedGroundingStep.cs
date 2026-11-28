using Geef.Atelier.Application.Runs;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Core.Persistence;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Assembly;

/// <summary>
/// The grounding step of a run with review rounds: <paramref name="inner"/> first, then what the ledger needs before the first advisor
/// runs: whether the run ends with the style edit, and the earlier version it starts from (so that a run that only catches up the style
/// edit makes no planning call).
/// </summary>
internal sealed class ReviewedGroundingStep(
    IGroundingStep inner,
    RunEntity run,
    IServiceScopeFactory scopes,
    IStylePassAvailability availability,
    ReviewLedger ledger,
    ILogger<ReviewedGroundingStep> logger) : IGroundingStep
{
    /// <inheritdoc/>
    public async Task<GroundingResult> RunAsync(string input, CancellationToken cancellationToken)
    {
        var result = await inner.RunAsync(input, cancellationToken);
        ledger.SetStyleAvailability(UnavailableReason());
        if (run.ParentRunId is { } parentId && await PredecessorAsync(parentId, cancellationToken) is { } predecessor)
            ledger.SetPredecessor(predecessor);
        return result;
    }

    private string? UnavailableReason()
    {
        try
        {
            var reason = availability.UnavailableReason;
            if (reason is not null)
                logger.LogWarning("Run {RunId}: this run ends without the final style edit ({Reason}).", run.Id, reason);
            return reason;
        }
        catch (Exception ex)
        {
            logger.LogError("Run {RunId}: whether the style edit is set up could not be checked; it is tried: {Error}", run.Id, ex.ToRedactedLogText());
            return null;
        }
    }

    private async Task<ReviewPredecessor?> PredecessorAsync(Guid parentId, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var runs = scope.ServiceProvider.GetRequiredService<IRunRepository>();
            if (await runs.GetByIdAsync(parentId, ct) is not { } parent)
                return null;

            var report = RunReportJson.TryParse(parent.ReportJson);
            var restyle = run.CatchesUpStyleEditOnly(parent);
            var revision = restyle && report is { Revision: true };
            var styled = StyleDelivered(report);
            if (restyle)
            {
                var before = revision && parent.ParentRunId is { } grandParent ? await runs.GetByIdAsync(grandParent, ct) : null;
                styled = StyleDelivered(RunReportJson.TryParse(before?.ReportJson));
            }

            return new ReviewPredecessor(parent.OrderVersion, report, styled, restyle,
                restyle && parent.Outcome == RunOutcome.Converged, parent.FinalText, revision, revision ? parent.SeedDraftText : null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogError("Run {RunId}: the earlier version could not be read, so the text goes through every check: {Error}",
                run.Id, ex.ToRedactedLogText());
            return null;
        }
    }

    private static bool StyleDelivered(RunReport? report) =>
        report?.Review?.Style.State is StylePassState.Applied or StylePassState.PartlyApplied or StylePassState.AppliedNoChange;
}
