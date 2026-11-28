using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Infrastructure.Pipeline.Direct;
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
    public string Name => inner.Name;

    /// <inheritdoc/>
    public int Priority => inner.Priority;

    /// <inheritdoc/>
    public async Task<ReviewResult> ReviewAsync(IRunContext context, CancellationToken cancellationToken)
    {
        var iteration = ReviewerResults.Iteration(context);
        try
        {
            var result = await inner.ReviewAsync(context, cancellationToken);
            return source == FindingSource.Facts ? RecordFacts(result, iteration) : RecordChecks(result, context, iteration);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning("The check {Reviewer} of iteration {Iteration} failed: {Error}", Name, iteration, ex.ToRedactedLogText());
            ledger.RecordReview(ReviewerResults.Empty(iteration, Name, source, ReviewerState.Failed, factChecks?.For(iteration)?.Model));
            throw;
        }
    }

    private ReviewResult RecordChecks(ReviewResult result, IRunContext context, int iteration)
    {
        var constraints = context.TryGet(AtelierContextKeys.OrderConstraints, out var c) && c is not null ? c : OrderConstraints.None;
        var revision = context.TryGet(AtelierContextKeys.RevisionHint, out var hint) && !string.IsNullOrWhiteSpace(hint);
        var checks = FindingAcceptance.Checks(ReviewerResults.Draft(context), constraints, revision, ledger.Rubric?.Length);
        ledger.RecordChecks(iteration, checks);
        Record(iteration, FindingAcceptance.FromChecks(checks, iteration), model: null, ReviewerState.Answered);

        ReviewFinding? Own(DraftCheckResult check) => FindingAcceptance.FromChecks([check], iteration).FirstOrDefault();

        var findings = result.Findings
            .Select(f => checks.FirstOrDefault(r => r.Message == f.Message && Equals(f.Metadata?.GetValueOrDefault(FactFindingMetadata.Code), r.Code))
                is { } check && Own(check) is { } own ? ReviewerResults.Annotated(f, own) : f)
            .ToList();
        findings.AddRange(checks.Where(r => r.Code == DraftCheckCodes.DerivedLength).Select(Own).OfType<ReviewFinding>()
            .Select(f => ReviewerResults.ToSdk(f, Name, DeterministicChecksReviewer.FindingCategory)));
        return result with { Findings = findings };
    }

    private ReviewResult RecordFacts(ReviewResult result, int iteration)
    {
        var round = factChecks?.For(iteration)
            ?? throw new InvalidOperationException("The fact check recorded no round.");
        Record(iteration, FindingAcceptance.FromFacts(round.Open, round.Mode, iteration), round.Model,
            round.Status == FactRoundStatus.Off ? ReviewerState.NotApplicable : ReviewerState.Answered);

        var findings = result.Findings
            .Select(f => round.Open.FirstOrDefault(o => Equals(f.Metadata?.GetValueOrDefault(FactFindingMetadata.Id), o.Id)) is { } fact
                && FindingAcceptance.FromFacts([fact], round.Mode, iteration).FirstOrDefault() is { } own
                    ? ReviewerResults.Annotated(f, own)
                    : f)
            .ToList();
        return result with { Findings = findings };
    }

    private void Record(int iteration, IReadOnlyList<ReviewFinding> findings, string? model, ReviewerState state) =>
        ledger.RecordReview(ReviewerResults.Empty(iteration, Name, source, state, model) with { Findings = findings });
}
