using System.Diagnostics;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Sdk.Context;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Style;

/// <summary>
/// The comparison of the checked text with the edited text. Needs the <see cref="StyleGuardResult"/> of the round: it compares the
/// changed sections without a violation and records the <see cref="FidelityResult"/>; with none to compare it answers
/// <see cref="ReviewDecision.NotApplicable"/> without a call and records nothing. When neither the model nor its substitute gives a
/// usable answer, or the answer cannot be checked, it records a failed comparison and answers
/// <see cref="ReviewDecision.Failed"/>, so the edit is never used unchecked.
/// </summary>
internal sealed class FidelityReviewer(
    ReviewerProfile profile,
    IRoleCaller caller,
    IStyleLedger ledger,
    ReviewOptions review,
    StylePassOptions style,
    ILogger<FidelityReviewer> logger) : IReviewer
{
    /// <summary>Output limit of the comparison when the profile sets none.</summary>
    public const int DefaultMaxTokens = 8192;

    private static readonly ReviewRubric NoRubric = new(string.Empty, null, string.Empty, string.Empty, [], false, null, [], [],
        RubricOrigin.Fallback);

    /// <inheritdoc/>
    public string Name => SystemCrew.FidelityReviewName;

    /// <inheritdoc/>
    public int Priority => 0;

    /// <inheritdoc/>
    public async Task<ReviewResult> ReviewAsync(IRunContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var watch = Stopwatch.StartNew();
        var iteration = StyleReviewResults.Iteration(context);
        if (ledger.StyleRoundFor(iteration) is not { Attempt.Outcome: StyleCallOutcome.Answered, Guard: { } guard } round)
            return StyleReviewResults.Result(Name, ReviewDecision.NotApplicable, [], watch.Elapsed);

        var rejected = guard.Violations.Select(v => v.Section).ToHashSet();
        var compared = guard.Sections.Where(s => !rejected.Contains(s.Index) && !SameWording(s.Original, s.Edited)).ToList();
        if (compared.Count == 0)
            return StyleReviewResults.Result(Name, ReviewDecision.NotApplicable, [], watch.Elapsed);

        string? model = null;
        try
        {
            var rubric = ledger.Rubric ?? NoRubric;
            var mustKeep = rubric.Criteria.Where(c => c.Kind == CriterionKind.Explicit).ToList();
            ledger.RecordPromptVersion(ReviewToolNames.CompareEdit, FidelityPrompts.Version);

            var call = new RoleCall(
                new RoleProfile(profile.Name, profile.DisplayName, profile.Description, profile.Provider, profile.Model,
                    profile.MaxTokens, ModelSlot.FidelityReviewer),
                ModelSlot.FidelityReviewer,
                FidelityPrompts.System,
                FidelityPrompts.User(compared, mustKeep),
                FidelityPrompts.Tool,
                profile.MaxTokens ?? DefaultMaxTokens,
                string.IsNullOrWhiteSpace(review.ReviewerReasoningEffort) ? null : review.ReviewerReasoningEffort,
                review.RoleTimeout,
                review.RoleFallbackTimeout,
                iteration,
                ActorType.Reviewer);
            var result = await caller.CallAsync(call, FidelityPrompts.Parse, cancellationToken);
            model = result.Model;

            if (result.Value is not { } answer)
            {
                logger.LogWarning("Fidelity comparison in iteration {Iteration} failed ({Code}, {Calls} calls).",
                    iteration, result.ErrorCode, result.Calls);
                return Failed(iteration, model, watch);
            }

            var (violations, disclosed, dropped, unverifiable) = FidelityFindingFilter.Apply(answer.Differences, compared, round.Attempt.Original,
                rubric, round.Attempt.Constraints.KeepOrDrop, style);
            ledger.RecordFidelity(iteration, new FidelityResult(false, violations, disclosed, dropped, model, unverifiable));
            logger.LogInformation(
                "Fidelity comparison in iteration {Iteration}: {Sections} sections, {Proposed} reported, violations {Violations}, {Disclosed} disclosed, {Dropped} dropped.",
                iteration, compared.Count, answer.Differences.Count, string.Join(",", violations.Select(v => v.Category)),
                disclosed.Count, dropped);

            return StyleReviewResults.Result(Name,
                violations.Count == 0 ? ReviewDecision.Approved : ReviewDecision.Rejected,
                [
                    .. violations.Select(v => StyleReviewResults.Violation(Name, v)),
                    .. disclosed.Select(d => StyleReviewResults.Disclosure(Name, d)),
                ],
                watch.Elapsed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError("Fidelity comparison in iteration {Iteration} could not be completed: {Error}", iteration,
                ex.ToRedactedLogText());
            return Failed(iteration, model, watch);
        }
    }

    private ReviewResult Failed(int iteration, string? model, Stopwatch watch)
    {
        ledger.RecordFidelity(iteration, new FidelityResult(true, [], [], 0, model));
        return StyleReviewResults.Result(Name, ReviewDecision.Failed, [], watch.Elapsed);
    }

    private static bool SameWording(string a, string b) =>
        string.Equals(a.Replace("\r\n", "\n", StringComparison.Ordinal).Trim(),
            b.Replace("\r\n", "\n", StringComparison.Ordinal).Trim(), StringComparison.Ordinal);
}
