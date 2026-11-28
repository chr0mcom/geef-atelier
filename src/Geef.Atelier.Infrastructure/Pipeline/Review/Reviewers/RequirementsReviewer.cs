using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Infrastructure.Pipeline.Direct.FactCheck;
using Geef.Sdk.Context;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;

/// <summary>The review of whether the text does what was asked; first check and recheck.</summary>
internal sealed class RequirementsReviewer(
    ReviewerProfile profile,
    IRoleCaller caller,
    ReviewLedger ledger,
    ReviewOptions options,
    DirectOptions direct,
    ILogger<RequirementsReviewer> logger) : IReviewer
{
    /// <summary>Category of every finding of this reviewer.</summary>
    public const string FindingCategory = "requirements-check";

    /// <inheritdoc/>
    public string Name => SystemCrew.RequirementsReviewName;

    /// <inheritdoc/>
    public int Priority => 0;

    /// <inheritdoc/>
    public async Task<ReviewResult> ReviewAsync(IRunContext context, CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var iteration = ReviewerResults.Iteration(context);
        var onlyFirstProvider = ledger.ReviewFor(iteration, FindingSource.Requirements) is { State: ReviewerState.Failed };
        string? model = null;
        try
        {
            var draft = ReviewerResults.Draft(context);
            var material = context.GetRequired(AtelierContextKeys.FactMaterial);
            var constraints = context.TryGet(AtelierContextKeys.OrderConstraints, out var c) && c is not null ? c : OrderConstraints.None;
            var (earlier, changed, earlierText, change) = ReviewerResults.Comparison(context, ledger, iteration, FindingSource.Requirements, draft);
            var rubric = ledger.Rubric ?? RubricRules.Fallback(change);
            var scoped = SourceFactCheckReviewer.Scoped(material, draft, direct.FactCheckMaxMaterialChars);
            var coverage = material.Files.Count > 0 || DraftCheckEvaluator.CountWords(draft) >= options.CoverageFromWords;

            ledger.RecordPromptVersion(ReviewToolNames.CheckRequirements, RequirementsReviewPrompts.Version);
            var answer = await caller.CallAsync(
                new RoleCall(
                    new RoleProfile(profile.Name, profile.DisplayName, profile.Description, profile.Provider, profile.Model,
                        profile.MaxTokens, ModelSlot.RequirementsReviewer),
                    ModelSlot.RequirementsReviewer, RequirementsReviewPrompts.System,
                    RequirementsReviewPrompts.User(scoped, constraints, rubric, draft, coverage, earlier, changed, earlierText, change),
                    RequirementsReviewPrompts.Tool, profile.MaxTokens ?? RequirementsReviewPrompts.MaxTokens, options.ReviewerReasoningEffort,
                    options.RoleTimeout, options.RoleFallbackTimeout, iteration, ActorType.Reviewer, AllowFallback: !onlyFirstProvider),
                RequirementsReviewPrompts.Parse, cancellationToken);
            model = answer.Model;
            if (answer.Value is null)
                throw new ReviewUnavailableException($"The requirements review could not be completed ({answer.ErrorCode}).");

            var outcome = FindingAcceptance.FromRequirements(answer.Value, rubric, draft, material,
                scoped.Scope == FactCheckScope.Full, iteration, constraints.Length ?? rubric.Length?.Band);
            ledger.SetRubric(outcome.Rubric);
            var recorded = ledger.RecordReview(new ReviewRecord(iteration, Name, FindingSource.Requirements, ReviewerState.Answered, model,
                outcome.Findings, outcome.Verdicts, ReviewerResults.AskedAbout(outcome.Earlier, earlier), outcome.Counters));
            return ReviewerResults.Answered(Name, FindingCategory, recorded, started);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning("The requirements review of iteration {Iteration} failed: {Error}", iteration, ex.ToRedactedLogText());
            ledger.RecordReview(ReviewerResults.Empty(iteration, Name, FindingSource.Requirements, ReviewerState.Failed, model));
            throw;
        }
    }
}
