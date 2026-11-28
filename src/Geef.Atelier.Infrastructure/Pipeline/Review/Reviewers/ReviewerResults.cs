using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;
using Geef.Sdk.Context;
using Geef.Sdk.Results;
using FindingSeverity = Geef.Sdk.Results.FindingSeverity;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;

/// <summary>A model reviewer of the review rounds could not complete its check; the SDK isolates it as failed.</summary>
internal sealed class ReviewUnavailableException(string message) : Exception(message);

/// <summary>What the model reviewers and wrappers of the review rounds share: records in the ledger and results for the SDK.</summary>
internal static class ReviewerResults
{
    /// <summary>The iteration of <paramref name="context"/>.</summary>
    public static int Iteration(IRunContext context) =>
        context.TryGet(GeefKeys.CurrentIteration, out var current) && current > 0 ? current : 1;

    /// <summary>The text under review.</summary>
    public static string Draft(IRunContext context) =>
        context.TryGet(AtelierContextKeys.CurrentDraft, out var draft) ? draft ?? string.Empty : string.Empty;

    /// <summary>A record without findings, for a reviewer that failed or did not apply.</summary>
    public static ReviewRecord Empty(int iteration, string reviewer, FindingSource source, ReviewerState state, string? model = null) =>
        new(iteration, reviewer, source, state, model, [], [], new Dictionary<string, FindingStatus>(), FindingCounters.None);

    /// <summary>
    /// What a recheck, or the first round of a run that changes an earlier version, compares with: the earlier findings of
    /// <paramref name="source"/> that are open on the best version, the changed paragraphs (<c>null</c> for a first draft), the
    /// earlier text and the change asked for.
    /// </summary>
    public static (IReadOnlyList<ReviewFinding> Earlier, IReadOnlyList<string>? Changed, string? EarlierText, string? Change) Comparison(
        IRunContext context, ReviewLedger ledger, int iteration, FindingSource source, string draft)
    {
        var change = context.TryGet(AtelierContextKeys.RevisionHint, out var hint) && !string.IsNullOrWhiteSpace(hint) ? hint : null;
        var seed = change is not null && context.TryGet(AtelierContextKeys.SeedDraft, out var s) && !string.IsNullOrWhiteSpace(s) ? s : null;
        if (ledger.Champion is { } champion && champion.Iteration < iteration)
        {
            var earlier = ledger.OpenFindings(champion.Iteration).Where(f => f.Source == source).ToList();
            return (earlier, ReviewPromptText.ChangedParagraphs(champion.Text, draft), seed, change);
        }
        return ([], seed is null ? null : ReviewPromptText.ChangedParagraphs(seed, draft), seed, change);
    }

    /// <summary>The entries of <paramref name="reported"/> about findings that were asked about.</summary>
    public static IReadOnlyDictionary<string, FindingStatus> AskedAbout(
        IReadOnlyDictionary<string, FindingStatus> reported, IReadOnlyList<ReviewFinding> earlier) =>
        reported.Where(r => earlier.Any(f => f.Id == r.Key)).ToDictionary(r => r.Key, r => r.Value, StringComparer.Ordinal);

    /// <summary>The finding as the SDK stores it: an error when it blocks, otherwise information.</summary>
    public static Finding ToSdk(ReviewFinding finding, string reviewer, string category)
    {
        var metadata = new Dictionary<string, object> { [FactFindingMetadata.Code] = finding.Code };
        if (!string.IsNullOrWhiteSpace(finding.Excerpt))
            metadata[FactFindingMetadata.Quote] = finding.Excerpt;
        return new Finding
        {
            ReviewerName = reviewer,
            Fingerprint = finding.Fingerprint,
            Message = finding.Problem,
            Severity = finding.Disposition == FindingDisposition.Blocking ? FindingSeverity.Error : FindingSeverity.Info,
            Category = category,
            ArtifactReference = "draft",
            Metadata = WithDisposition(metadata, finding),
        };
    }

    /// <summary><paramref name="finding"/> with the disposition, impact and criterion of <paramref name="own"/> in its metadata.</summary>
    public static Finding Annotated(Finding finding, ReviewFinding own) =>
        finding with
        {
            Metadata = WithDisposition(
                finding.Metadata?.ToDictionary(m => m.Key, m => m.Value) ?? new Dictionary<string, object>(), own),
        };

    /// <summary>The result of an answered model reviewer: rejected when a finding blocks.</summary>
    public static ReviewResult Answered(string reviewer, string category, IReadOnlyList<ReviewFinding> findings, DateTimeOffset started) => new()
    {
        ReviewerName = reviewer,
        Decision = findings.Any(f => f.Disposition == FindingDisposition.Blocking) ? ReviewDecision.Rejected : ReviewDecision.Approved,
        Findings = findings.Select(f => ToSdk(f, reviewer, category)).ToList(),
        Duration = DateTimeOffset.UtcNow - started,
    };

    private static Dictionary<string, object> WithDisposition(Dictionary<string, object> metadata, ReviewFinding finding)
    {
        metadata[ReviewFindingMetadata.Disposition] = finding.Disposition.ToString();
        metadata[ReviewFindingMetadata.Impact] = finding.Impact.ToString();
        if (!string.IsNullOrWhiteSpace(finding.CriterionId))
            metadata[ReviewFindingMetadata.Criterion] = finding.CriterionId;
        return metadata;
    }
}
