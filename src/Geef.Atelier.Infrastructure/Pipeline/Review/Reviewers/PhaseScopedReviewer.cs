using Geef.Atelier.Core.Domain.Review;
using Geef.Sdk.Context;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;

/// <summary>
/// Wraps a reviewer of one <paramref name="phase"/>. It answers <see cref="ReviewDecision.NotApplicable"/> without calling
/// <paramref name="inner"/> when the round of the current iteration is of the other phase (then it records nothing), when the text of
/// a revision or repair equals its base text, or when only the style edit is caught up; in the two last cases it records a
/// <see cref="ReviewerState.NotApplicable"/> record for <paramref name="source"/> when there is one. A draft is always checked, also
/// one taken over word for word from an earlier version. Name and priority are those of <paramref name="inner"/>.
/// </summary>
internal sealed class PhaseScopedReviewer(IReviewer inner, ReviewPhase phase, ReviewLedger ledger, FindingSource? source) : IReviewer
{
    /// <inheritdoc/>
    public string Name => inner.Name;

    /// <inheritdoc/>
    public int Priority => inner.Priority;

    /// <inheritdoc/>
    public Task<ReviewResult> ReviewAsync(IRunContext context, CancellationToken cancellationToken)
    {
        var iteration = ReviewerResults.Iteration(context);
        var round = ledger.RoundFor(iteration);
        if ((round?.Kind == RoundKind.StylePass) != (phase == ReviewPhase.Style))
            return NotApplicable();

        var unchanged = round is { Kind: RoundKind.Revision or RoundKind.Repair }
            && string.Equals(ReviewerResults.Draft(context), round.BaseText, StringComparison.Ordinal);
        if (phase == ReviewPhase.Check && (ledger.RestyleOnly || unchanged))
        {
            if (source is { } own)
                ledger.RecordReview(ReviewerResults.Empty(iteration, Name, own, ReviewerState.NotApplicable));
            return NotApplicable();
        }

        return inner.ReviewAsync(context, cancellationToken);
    }

    private Task<ReviewResult> NotApplicable() => Task.FromResult(new ReviewResult
    {
        ReviewerName = Name,
        Decision = ReviewDecision.NotApplicable,
        Findings = [],
        Duration = TimeSpan.Zero,
    });
}
