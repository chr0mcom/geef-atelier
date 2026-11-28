#pragma warning disable CS9113
using Geef.Atelier.Core.Domain.Review;
using Geef.Sdk.Context;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;

/// <summary>
/// Wraps a reviewer of one <paramref name="phase"/>. It answers <see cref="ReviewDecision.NotApplicable"/> without calling
/// <paramref name="inner"/> when the round of the current iteration is of the other phase (then it records nothing), when the text of
/// a check round equals its base text, or when only the style edit is caught up; in the two last cases it records a
/// <see cref="ReviewerState.NotApplicable"/> record for <paramref name="source"/> when there is one. Name and priority are those of
/// <paramref name="inner"/>.
/// </summary>
internal sealed class PhaseScopedReviewer(IReviewer inner, ReviewPhase phase, ReviewLedger ledger, FindingSource? source) : IReviewer
{
    /// <inheritdoc/>
    public string Name => throw new NotImplementedException();

    /// <inheritdoc/>
    public int Priority => throw new NotImplementedException();

    /// <inheritdoc/>
    public Task<ReviewResult> ReviewAsync(IRunContext context, CancellationToken cancellationToken) => throw new NotImplementedException();
}
