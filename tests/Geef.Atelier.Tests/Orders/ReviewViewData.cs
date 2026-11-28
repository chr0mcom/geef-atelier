using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;

namespace Geef.Atelier.Tests.Orders;

/// <summary>Reports of invented texts with review rounds, for the tests of what a person sees about them.</summary>
internal static class ReviewViewData
{
    public static readonly IReadOnlyList<ReportReviewer> AllAnswered =
    [
        new("Automatic checks", "answered", null),
        new("Fact check", "answered", "m"),
        new("Your rules and the purpose", "answered", "m"),
        new("A critical first reader", "failed", null),
    ];

    public static ReportRubric Rubric(params ReportCriterion[] criteria) => new("Notice", "Neighbours", "They know when the party starts.",
        RubricOrigin.Advisor, criteria.Length > 0 ? criteria :
        [
            new("C1", CriterionKind.Explicit, "Says the party is on Saturday.", "party on Saturday", false, CriterionVerdictValues.Met),
            new("C2", CriterionKind.Derived, "Says where the party is.", null, false, CriterionVerdictValues.Violated),
        ], ["Nobody knows the time."], ["Say the day first."], null, 0);

    public static ReportRound Round(int iteration, int version, RoundKind kind, string decision, IReadOnlyList<ReportReviewer>? reviewers = null,
        int blocking = 0, int hints = 0, IReadOnlyList<string>? changes = null, IReadOnlyList<string>? reasons = null, int resolved = 0,
        int stillThere = 0, bool revisionFailed = false, string? editorNote = null) =>
        new(iteration, version, kind, reviewers ?? AllAnswered, blocking, hints, 0, decision, reasons ?? [], changes ?? [], resolved, stillThere, 0, 0,
            revisionFailed, editorNote);

    public static ReportStyle Style(StylePassState state = StylePassState.Applied, string? reason = null, int attempts = 1, int before = 120, int after = 100) =>
        new(state, reason, "m", null, null, attempts, 1, 0, before, after, 1, 0, null, [], [], ["An old closing line."], ["We bake the bread ourselves."], []);

    public static IReadOnlyList<ReportRound> DefaultRounds() =>
    [
        Round(1, 1, RoundKind.Draft, "first", blocking: 1, hints: 2),
        Round(2, 2, RoundKind.Revision, "accepted", changes: ["Add where the party is."], resolved: 1,
            reasons: ["1 earlier point was fixed, or the passage it was about is gone."], editorNote: "The place is missing."),
        Round(3, 2, RoundKind.StylePass, "style_applied", reviewers:
        [new("Checks of the final edit", "answered", null), new("Comparison with the checked text", "answered", "m")]),
    ];

    public static RunReportReview Review(IReadOnlyList<ReportRound>? rounds = null, ReportRubric? rubric = null, ReportStyle? style = null,
        int delivered = 2, int? checkedIn = null) =>
        new(rubric ?? Rubric(), rounds ?? DefaultRounds(), 2, delivered, ReviewStopReason.Clean, true,
            [new(FindingSource.Requirements, "C2", "The place is missing.", null, "the place", FindingImpact.High)],
            [new(FindingSource.Reader, null, "The end sounds abrupt.", "See you.", null, FindingImpact.Low)],
            [new("A greeting would help.", PlanDiscardReasons.NotWorthAChange, "The note is short on purpose.")],
            style ?? Style(), 12, 1000, new Dictionary<string, string>(), checkedIn, NotResolvedMore: 2);

    public static RunReport Report(RunReportReview? review = null) =>
        new(3, "direct", OrderConstraints.None, [], [], [], 3, 3, Review: review ?? Review());
}
