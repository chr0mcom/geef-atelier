using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Sdk.Advisors;
using Geef.Sdk.Context;
using Geef.Sdk.Events;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Advisors;

/// <summary>
/// Advisor before every execution: when the ledger plans a revision (<c>Next</c> is <c>Revise</c>) it publishes
/// <see cref="RevisionRoundStartedEvent"/> to <paramref name="events"/>, plans the revision and records the plan for that iteration;
/// otherwise (and before a repair) it answers without a call. Never throws except for the cancellation of the run.
/// </summary>
internal sealed class IterationAdvisor(
    RoleProfile profile,
    IRoleCaller caller,
    ReviewLedger ledger,
    ReviewOptions options,
    IRunWarningSink warnings,
    IGeefEventSink events,
    Guid runId,
    ILogger<IterationAdvisor> logger) : IAdvisor
{
    /// <inheritdoc/>
    public string Name => profile.Name;

    /// <inheritdoc/>
    public AdvisorKind Kind => AdvisorKind.Critical;

    /// <inheritdoc/>
    public async Task<AdvisorResponse> ConsultAsync(AdvisorQuery query, IRunContext context, CancellationToken cancellationToken)
    {
        var iteration = 1;
        IReadOnlyList<ReviewFinding> points = [];
        var forbidPlaceholders = false;
        try
        {
            if (ledger.Next?.Next != NextStep.Revise)
                return Answer(string.Empty);

            iteration = context.GetRequired(GeefKeys.CurrentIteration);
            await AnnounceAsync(iteration, cancellationToken);

            var constraints = context.TryGet(AtelierContextKeys.OrderConstraints, out var c) && c is not null ? c : OrderConstraints.None;
            forbidPlaceholders = constraints.ForbidPlaceholders;
            var basis = ledger.WritingBase ?? throw new InvalidOperationException("A revision needs a version to start from.");
            points = Points(basis.Iteration);
            if (points.Count == 0)
            {
                ledger.RecordPlan(iteration, EmptyPlan(fallback: false));
                return Answer(string.Empty);
            }

            var change = context.TryGet(AtelierContextKeys.RevisionHint, out var hint) && !string.IsNullOrWhiteSpace(hint) ? hint : null;
            var material = context.GetRequired(AtelierContextKeys.FactMaterial);
            var rubric = ledger.Rubric ?? RubricRules.Fallback(change);

            ledger.RecordPromptVersion(ReviewToolNames.PlanRevision, IterationAdvisorPrompts.Version);
            var result = await caller.CallAsync(
                new RoleCall(profile, ModelSlot.IterationAdvisor, IterationAdvisorPrompts.System,
                    IterationAdvisorPrompts.User(material, constraints, rubric, basis.Text, points, ledger.LastRejected, change),
                    IterationAdvisorPrompts.Tool, profile.MaxTokens ?? IterationAdvisorPrompts.MaxTokens, options.EditorReasoningEffort,
                    options.RoleTimeout, options.RoleFallbackTimeout, iteration, ActorType.Advisor),
                IterationAdvisorPrompts.Parse, cancellationToken);

            if (result.Value is { } proposed)
            {
                var plan = RevisionPlanRules.Complete(proposed, points, forbidPlaceholders);
                ledger.RecordPlan(iteration, plan);
                return Answer($"The revision plan has {plan.Changes.Count} points.");
            }

            logger.LogWarning("Run {RunId}: the editing step of iteration {Iteration} failed ({Code}).", runId, iteration, result.ErrorCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError("Run {RunId}: the editing step of iteration {Iteration} failed: {Error}", runId, iteration, ex.ToRedactedLogText());
        }

        return await FailAsync(iteration, points, forbidPlaceholders, cancellationToken);
    }

    private static AdvisorResponse Answer(string advice) => new()
    {
        AdviceText = advice,
        Confidence = AdvisorConfidence.Medium,
        Outcome = AdvisorOutcome.Success,
    };

    private static RevisionPlan EmptyPlan(bool fallback) => new(string.Empty, [], [], [], PlanLengths.Same, Fallback: fallback);

    private IReadOnlyList<ReviewFinding> Points(int basis)
    {
        var tried = ledger.Findings.Where(f => f.SentToWriter).Select(f => f.Fingerprint).ToHashSet(StringComparer.Ordinal);
        var lowestImpact = ledger.VersionsWritten <= 1 ? FindingImpact.Low : FindingImpact.Medium;
        return ledger.OpenFindings(basis)
            .Where(f => f.CheckPoint
                ? !f.SentToWriter && !tried.Contains(f.Fingerprint)
                : f.Disposition == FindingDisposition.Blocking || f.Impact >= lowestImpact)
            .ToList();
    }

    private async Task AnnounceAsync(int iteration, CancellationToken ct)
    {
        try
        {
            await events.PublishAsync(new RevisionRoundStartedEvent(runId.ToString(), iteration, DateTimeOffset.UtcNow), ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError("Run {RunId}: the start of a revision could not be published: {Error}", runId, ex.ToRedactedLogText());
        }
    }

    private async Task<AdvisorResponse> FailAsync(int iteration, IReadOnlyList<ReviewFinding> points, bool forbidPlaceholders, CancellationToken ct)
    {
        try
        {
            ledger.RecordPlan(iteration, RevisionPlanRules.FromBlockingOnly(points, forbidPlaceholders));
        }
        catch (Exception ex)
        {
            logger.LogError("Run {RunId}: no substitute plan could be built: {Error}", runId, ex.ToRedactedLogText());
            ledger.RecordPlan(iteration, EmptyPlan(fallback: true));
        }

        try
        {
            await warnings.ReportAsync(runId, RunWarningSources.Advisor, RunWarningCodes.AdvisorEditFailed, ReviewWarningMessages.EditFailed, iteration, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError("Run {RunId}: a warning could not be stored: {Error}", runId, ex.ToRedactedLogText());
        }

        return new AdvisorResponse
        {
            AdviceText = ReviewWarningMessages.EditFailed,
            Confidence = AdvisorConfidence.Uncertain,
            Outcome = AdvisorOutcome.InfrastructureFailure,
        };
    }
}
