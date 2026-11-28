using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Sdk.Context;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;

/// <summary>The review of the critical first reader; first check and recheck.</summary>
internal sealed class ReaderReviewer(
    ReviewerProfile profile,
    IRoleCaller caller,
    ReviewLedger ledger,
    ReviewOptions options,
    ILogger<ReaderReviewer> logger) : IReviewer
{
    /// <summary>Category of every finding of this reviewer.</summary>
    public const string FindingCategory = "reader-check";

    /// <inheritdoc/>
    public string Name => SystemCrew.ReaderReviewName;

    /// <inheritdoc/>
    public int Priority => 0;

    /// <inheritdoc/>
    public async Task<ReviewResult> ReviewAsync(IRunContext context, CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var iteration = ReviewerResults.Iteration(context);
        var onlyFirstProvider = ledger.ReviewFor(iteration, FindingSource.Reader) is { State: ReviewerState.Failed };
        string? model = null;
        try
        {
            var draft = ReviewerResults.Draft(context);
            var constraints = context.TryGet(AtelierContextKeys.OrderConstraints, out var c) && c is not null ? c : OrderConstraints.None;
            var (earlier, changed, _, change) = ReviewerResults.Comparison(context, ledger, iteration, FindingSource.Reader, draft);
            var rubric = ledger.Rubric ?? RubricRules.Fallback(change);

            ledger.RecordPromptVersion(ReviewToolNames.ReadAsRecipient, ReaderReviewPrompts.Version);
            var answer = await caller.CallAsync(
                new RoleCall(
                    new RoleProfile(profile.Name, profile.DisplayName, profile.Description, profile.Provider, profile.Model,
                        profile.MaxTokens, ModelSlot.ReaderReviewer),
                    ModelSlot.ReaderReviewer, ReaderReviewPrompts.System,
                    ReaderReviewPrompts.User(rubric, constraints, draft, changed, earlier), ReaderReviewPrompts.Tool,
                    profile.MaxTokens ?? ReaderReviewPrompts.MaxTokens, options.ReviewerReasoningEffort,
                    options.RoleTimeout, options.RoleFallbackTimeout, iteration, ActorType.Reviewer, AllowFallback: !onlyFirstProvider),
                ReaderReviewPrompts.Parse, cancellationToken);
            model = answer.Model;
            if (answer.Value is null)
                throw new ReviewUnavailableException($"The reader review could not be completed ({answer.ErrorCode}).");

            var outcome = FindingAcceptance.FromReader(answer.Value, rubric, draft, iteration);
            var recorded = ledger.RecordReview(new ReviewRecord(iteration, Name, FindingSource.Reader, ReviewerState.Answered, model,
                outcome.Findings, [], ReviewerResults.AskedAbout(outcome.Earlier, earlier), outcome.Counters));
            return ReviewerResults.Answered(Name, FindingCategory, recorded, started);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning("The reader review of iteration {Iteration} failed: {Error}", iteration, ex.ToRedactedLogText());
            ledger.RecordReview(ReviewerResults.Empty(iteration, Name, FindingSource.Reader, ReviewerState.Failed, model));
            throw;
        }
    }
}
