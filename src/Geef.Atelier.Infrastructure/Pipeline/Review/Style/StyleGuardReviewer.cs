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
/// For an attempt that was not answered it returns <see cref="ReviewDecision.NotApplicable"/> and records nothing.
/// </summary>
internal sealed class StyleGuardReviewer(StylePassOptions options, IStyleLedger ledger, ILogger<StyleGuardReviewer> logger) : IReviewer
{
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
        var violations = sections.SelectMany(section => StyleGuard.Compare(section, attempt.Constraints, options)).ToList();
        ledger.RecordStyleGuard(iteration, new StyleGuardResult(sections, violations));
        logger.LogInformation("Style checks in iteration {Iteration}: {Sections} sections, violations {Violations}.",
            iteration, sections.Count, string.Join(",", violations.Select(v => v.Category)));

        return Task.FromResult(StyleReviewResults.Result(Name,
            violations.Count == 0 ? ReviewDecision.Approved : ReviewDecision.Rejected,
            [.. violations.Select(v => StyleReviewResults.Violation(Name, v))], watch.Elapsed));
    }
}
