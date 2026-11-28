#pragma warning disable CS9113
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Infrastructure.Pipeline.Direct.FactCheck;
using Geef.Sdk.Context;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;

/// <summary>
/// Wraps the checks without a model (<paramref name="source"/> <see cref="FindingSource.Checks"/>, adds the derived length) or the
/// fact check (<see cref="FindingSource.Facts"/>, reads its round from <paramref name="factChecks"/>) and records the result in the
/// ledger. The wrapped reviewer stays unchanged. A failure is recorded and then thrown on.
/// </summary>
internal sealed class LedgerRecordingReviewer(
    IReviewer inner,
    FindingSource source,
    ReviewLedger ledger,
    FactCheckLedger? factChecks,
    ILogger<LedgerRecordingReviewer> logger) : IReviewer
{
    /// <inheritdoc/>
    public string Name => throw new NotImplementedException();

    /// <inheritdoc/>
    public int Priority => throw new NotImplementedException();

    /// <inheritdoc/>
    public Task<ReviewResult> ReviewAsync(IRunContext context, CancellationToken cancellationToken) => throw new NotImplementedException();
}
