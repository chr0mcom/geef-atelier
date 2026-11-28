using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Sdk.Advisors;
using Geef.Sdk.Context;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Advisors;

/// <summary>
/// Advisor before the first draft: works out the rubric and stores it in the ledger, the substitute rubric when it fails. In a run
/// that only catches up the style edit it takes the rubric of the earlier report without a call. Never throws except for the
/// cancellation of the run.
/// </summary>
internal sealed class StrategyAdvisor(
    RoleProfile profile,
    IRoleCaller caller,
    ReviewLedger ledger,
    ReviewOptions options,
    IRunWarningSink warnings,
    Guid runId,
    ILogger<StrategyAdvisor> logger) : IAdvisor
{
    /// <inheritdoc/>
    public string Name => profile.Name;

    /// <inheritdoc/>
    public AdvisorKind Kind => AdvisorKind.Strategic;

    /// <inheritdoc/>
    public async Task<AdvisorResponse> ConsultAsync(AdvisorQuery query, IRunContext context, CancellationToken cancellationToken)
    {
        string? change = null;
        try
        {
            change = context.TryGet(AtelierContextKeys.RevisionHint, out var hint) && !string.IsNullOrWhiteSpace(hint) ? hint : null;
            if (ledger.Predecessor is { RestyleOnly: true } earlier)
            {
                ledger.SetRubric(RubricRules.FromReport(earlier.Report?.Review?.Rubric));
                return new AdvisorResponse
                {
                    AdviceText = string.Empty,
                    Confidence = AdvisorConfidence.Medium,
                    Outcome = AdvisorOutcome.Success,
                };
            }

            var iteration = context.TryGet(GeefKeys.CurrentIteration, out var current) && current > 0 ? current : 1;
            var material = context.GetRequired(AtelierContextKeys.FactMaterial);
            var constraints = context.TryGet(AtelierContextKeys.OrderConstraints, out var c) && c is not null ? c : OrderConstraints.None;

            ledger.RecordPromptVersion(ReviewToolNames.ReviewRubric, StrategyAdvisorPrompts.Version);
            var result = await caller.CallAsync(
                new RoleCall(profile, ModelSlot.StrategicAdvisor, StrategyAdvisorPrompts.System,
                    StrategyAdvisorPrompts.User(material, constraints, change, options), StrategyAdvisorPrompts.Tool,
                    profile.MaxTokens ?? StrategyAdvisorPrompts.MaxTokens, options.AdvisorReasoningEffort,
                    options.AdvisorTimeout, options.AdvisorFallbackTimeout, iteration, ActorType.Advisor),
                StrategyAdvisorPrompts.Parse, cancellationToken);

            if (result.Value is { } proposed)
            {
                var rubric = RubricRules.Verify(proposed, material, constraints, change, options);
                ledger.SetRubric(rubric);
                return new AdvisorResponse
                {
                    AdviceText = $"The standard for the text has {rubric.Criteria.Count} points.",
                    Confidence = AdvisorConfidence.Medium,
                    Outcome = AdvisorOutcome.Success,
                };
            }

            logger.LogWarning("Run {RunId}: the planning step failed ({Code}); the substitute standard is used.", runId, result.ErrorCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError("Run {RunId}: the planning step failed; the substitute standard is used: {Error}", runId, ex.ToRedactedLogText());
        }

        return await FailAsync(change, cancellationToken);
    }

    private async Task<AdvisorResponse> FailAsync(string? change, CancellationToken ct)
    {
        try
        {
            ledger.SetRubric(RubricRules.Fallback(change));
        }
        catch (Exception ex)
        {
            logger.LogError("Run {RunId}: the substitute standard could not be stored: {Error}", runId, ex.ToRedactedLogText());
        }

        try
        {
            await warnings.ReportAsync(runId, RunWarningSources.Advisor, RunWarningCodes.AdvisorPlanFailed, ReviewWarningMessages.PlanFailed, ct: ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError("Run {RunId}: a warning could not be stored: {Error}", runId, ex.ToRedactedLogText());
        }

        return new AdvisorResponse
        {
            AdviceText = ReviewWarningMessages.PlanFailed,
            Confidence = AdvisorConfidence.Uncertain,
            Outcome = AdvisorOutcome.InfrastructureFailure,
        };
    }
}
