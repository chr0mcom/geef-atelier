using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;

namespace Geef.Atelier.Web.Display;

/// <summary>
/// What the technical run page shows about one iteration of a run with review rounds: what it did and whether its version is used,
/// the part of the report about its round, and for each finding how the code rated it and where it stands at the end.
/// </summary>
public sealed record ReviewIterationDisplay(
    string Label,
    bool NotUsed,
    OrderReviewRound? Round,
    IReadOnlyDictionary<Guid, string> FindingNotes);

/// <summary>Builds <see cref="ReviewIterationDisplay"/> for the technical run page.</summary>
public static class ReviewRunDisplay
{
    public const string DraftLabel = "first version";
    public const string TakenOverLabel = "earlier text, taken over";
    public const string StillOpen = "still open in the delivered text";
    public const string NotResolved = "raised, not resolved";
    public const string NotFollowed = "not followed";
    public const string Blocking = "had to be fixed";
    public const string Hint = "suggestion";
    public const string Unverified = "not matched to the text, not counted";

    /// <summary>
    /// The display of <paramref name="iteration"/>. The rounds of <paramref name="report"/> belong to the iterations of this run only
    /// when the run did not only catch up the style edit (<see cref="RunReportReview.CheckedInVersion"/>).
    /// </summary>
    public static ReviewIterationDisplay For(IterationEntity iteration, IReadOnlyList<FindingEntity> findings, RunReport? report,
        OrderReviewView? view, bool catchUp)
    {
        ArgumentNullException.ThrowIfNull(iteration);
        ArgumentNullException.ThrowIfNull(findings);
        var review = report?.Review;
        var ownRounds = review is { CheckedInVersion: null };
        var round = ownRounds ? view?.Rounds.FirstOrDefault(r => r.Iteration == iteration.IterationNumber) : null;
        catchUp = catchUp || review?.CheckedInVersion is not null;
        return new ReviewIterationDisplay(
            Label(iteration.Kind, iteration.Decision, catchUp),
            iteration.Decision is IterationDecisionCodes.Rejected or IterationDecisionCodes.Repair or IterationDecisionCodes.Unconfirmed
                or IterationDecisionCodes.StyleNotUsed,
            round,
            findings.ToDictionary(f => f.Id, f => Note(f, ownRounds ? review : null)));
    }

    /// <summary>The label of an iteration from its stored kind and decision.</summary>
    public static string Label(string? kind, string? decision, bool catchUp)
    {
        if (kind == nameof(RoundKind.StylePass))
        {
            return decision switch
            {
                IterationDecisionCodes.StyleApplied => "style edit, used",
                IterationDecisionCodes.StylePartly => "style edit, used in part",
                IterationDecisionCodes.StyleNoChange => "style edit, no change",
                IterationDecisionCodes.StyleNotUsed => "style edit, not used",
                _ => "style edit, being checked",
            };
        }

        if (kind == nameof(RoundKind.Draft))
            return catchUp ? TakenOverLabel : DraftLabel;

        var version = kind == nameof(RoundKind.Repair) ? "repaired version" : "revised version";
        return decision switch
        {
            IterationDecisionCodes.Accepted => version + ", used",
            IterationDecisionCodes.Rejected => version + ", not used",
            IterationDecisionCodes.Repair => version + ", not used as it was",
            IterationDecisionCodes.Unconfirmed => version + ", not re-checked",
            IterationDecisionCodes.Unchanged => "no new version",
            _ => version + ", being checked",
        };
    }

    private static string Note(FindingEntity finding, RunReportReview? review)
    {
        var rating = finding.Disposition switch
        {
            nameof(FindingDisposition.Blocking) => Blocking,
            nameof(FindingDisposition.Hint) => Hint,
            nameof(FindingDisposition.Unverified) => Unverified,
            _ => string.Empty,
        };
        var state = review is null ? null
            : review.Open.Any(p => Same(p.Problem, finding.Message)) ? StillOpen
            : review.NotFollowed.Any(p => Same(p.Problem, finding.Message)) ? NotFollowed
            : review.NotResolved.Any(p => Same(p.Problem, finding.Message)) ? NotResolved
            : null;
        return string.Join(" · ", new[] { rating, state }.Where(s => !string.IsNullOrEmpty(s)));
    }

    private static bool Same(string reported, string message) =>
        string.Equals(reported, message, StringComparison.Ordinal)
        || reported.EndsWith('…') && message.StartsWith(reported[..^1], StringComparison.Ordinal);
}
