#pragma warning disable CS9113
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Sdk.Context;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Style;

/// <summary>
/// The comparison of the checked text with the edited text. Needs the <see cref="StyleGuardResult"/> of the round: it compares the
/// changed sections without a violation and records the <see cref="FidelityResult"/>; with none to compare it answers
/// <see cref="ReviewDecision.NotApplicable"/> without a call and records nothing.
/// </summary>
internal sealed class FidelityReviewer(
    ReviewerProfile profile,
    IRoleCaller caller,
    IStyleLedger ledger,
    ReviewOptions review,
    StylePassOptions style,
    ILogger<FidelityReviewer> logger) : IReviewer
{
    /// <inheritdoc/>
    public string Name => SystemCrew.FidelityReviewName;

    /// <inheritdoc/>
    public int Priority => 0;

    /// <inheritdoc/>
    public Task<ReviewResult> ReviewAsync(IRunContext context, CancellationToken cancellationToken) => throw new NotImplementedException();
}
