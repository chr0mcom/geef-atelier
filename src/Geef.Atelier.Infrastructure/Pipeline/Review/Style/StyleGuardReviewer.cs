using System.Diagnostics;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Sdk.Context;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Style;

/// <summary>
/// The checks of a style round without a model: builds the sections of the attempt, checks each and records the
/// <see cref="StyleGuardResult"/>. Runs before the fidelity comparison. The checks of the assembled text belong to the settlement.
/// For an attempt that was not answered it returns <see cref="ReviewDecision.NotApplicable"/> and records nothing. All sections
/// together get <paramref name="timeLimit"/> (default <see cref="DefaultTimeLimit"/>); past it nothing is recorded, so the edit counts as
/// unverified. The cancellation of the run is observed between sections.
/// </summary>
internal sealed class StyleGuardReviewer(StylePassOptions options, IStyleLedger ledger, ILogger<StyleGuardReviewer> logger,
    TimeSpan? timeLimit = null) : IReviewer
{
    /// <summary>Time all checks of one edit together may take.</summary>
    public static readonly TimeSpan DefaultTimeLimit = TimeSpan.FromSeconds(30);

    /// <inheritdoc/>
    public string Name => SystemCrew.StyleGuardName;

    /// <inheritdoc/>
    public int Priority => 0;

    /// <inheritdoc/>
    public Task<ReviewResult> ReviewAsync(IRunContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var watch = Stopwatch.StartNew();
        var iteration = StyleReviewResults.Iteration(context);
        if (ledger.StyleRoundFor(iteration)?.Attempt is not { Outcome: StyleCallOutcome.Answered } attempt)
            return Task.FromResult(StyleReviewResults.Result(Name, ReviewDecision.NotApplicable, [], watch.Elapsed));

        var sections = StyleSplitter.Sections(attempt.OriginalPieces, attempt.EditedPieces);
        var violations = new List<StyleViolation>();
        foreach (var section in sections)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (watch.Elapsed > (timeLimit ?? DefaultTimeLimit))
            {
                logger.LogWarning("Style checks in iteration {Iteration} did not finish in time; the edit counts as unverified.", iteration);
                return Task.FromResult(StyleReviewResults.Result(Name, ReviewDecision.Failed, [], watch.Elapsed));
            }
            violations.AddRange(StyleGuard.Compare(section, attempt.Constraints, options, cancellationToken));
        }
        ledger.RecordStyleGuard(iteration, new StyleGuardResult(sections, violations));
        logger.LogInformation("Style checks in iteration {Iteration}: {Sections} sections, violations {Violations}.",
            iteration, sections.Count, string.Join(",", violations.Select(v => v.Category)));

        return Task.FromResult(StyleReviewResults.Result(Name,
            violations.Count == 0 ? ReviewDecision.Approved : ReviewDecision.Rejected,
            [.. violations.Select(v => StyleReviewResults.Violation(Name, v))], watch.Elapsed));
    }
}
