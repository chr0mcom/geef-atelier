#pragma warning disable CS9113
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Crew.Profiles;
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
    /// <inheritdoc/>
    public string Name => SystemCrew.ReaderReviewName;

    /// <inheritdoc/>
    public int Priority => 0;

    /// <inheritdoc/>
    public Task<ReviewResult> ReviewAsync(IRunContext context, CancellationToken cancellationToken) => throw new NotImplementedException();
}
