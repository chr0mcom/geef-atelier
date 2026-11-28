using System.Globalization;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;

namespace Geef.Atelier.Application.Orders;

public static partial class OrderCheckLines
{
    /// <summary>Heading over the plan of the planning advisor.</summary>
    public const string PlanHeading = "The plan";

    /// <summary>Label of the folded part with what the planning advisor said.</summary>
    public const string PlanDetailsLabel = "What the planning advisor said";

    /// <summary>Heading over the rounds.</summary>
    public const string RoundsHeading = "The checks, step by step";

    /// <summary>Lead of the changes the writer was asked for.</summary>
    public const string AskedOfWriterLead = "What the writer was asked to change";

    /// <summary>Label of the folded part with what the revision advisor said.</summary>
    public const string AdvisorNoteLabel = "What the revision advisor said about the draft before";

    /// <summary>Label of the folded part with the reasons of a decision.</summary>
    public const string ReasonsLabel = "Why";

    /// <summary>Mark of the round whose draft the delivered text comes from.</summary>
    public const string DeliveredMark = "You received this draft.";

    /// <summary>Like <see cref="DeliveredMark"/> when the final style edit changed the wording of it afterwards.</summary>
    public const string DeliveredThenEditedMark = "You received this draft, after the final style edit below.";

    public const string StillOpenHeading = "These points are still open";
    public const string NotResolvedHeading = "Points raised but not resolved";
    public const string NotFollowedHeading = "Suggestions that were not followed";
    public const string MorePointsOne = "1 more is not listed here.";
    public const string MorePointsFormat = "{0} more are not listed here.";

    public const string StyleHeading = "The final style edit";
    public const string RemovedHeading = "The final style edit removed";
    public const string RemovedFactsHeading = "Passages the fact check had flagged that were removed by the final edit";
    public const string NotesAboutRemovedHeading = "Notes of the writer that mention text the final edit removed";

    public const string PlanFallback = "The planning step could not be completed, so the text was checked against the rules found in your request only.";
    public const string PlanNothing = "The planning step found no explicit points in your request.";
    public const string PlanNoExplicitOne = "Your request set no explicit points. The plan listed 1 point that fits this kind of text.";
    public const string PlanNoExplicitFormat = "Your request set no explicit points. The plan listed {0} points that fit this kind of text.";
    public const string PlanPointsOne = "The plan listed 1 point to check, in your own words.";
    public const string PlanPointsFormat = "The plan listed {0} points to check, {1} of them in your own words.";
    public const string PlanDroppedOne = "1 more proposed point was left out as a repeat or because the plan was full.";
    public const string PlanDroppedFormat = "{0} more proposed points were left out as repeats or because the plan was full.";

    /// <summary>A word band worked out from minutes or pages; <c>{0}</c> says how.</summary>
    public const string PlanLengthDerivedFormat =
        "Length: {0}. This is an assumption, so it never blocks a text on its own. When the checked text is within this range, the final style edit has to keep it there.";

    /// <summary>A length with limits the person stated; <c>{0}</c> are the limits.</summary>
    public const string PlanLengthStatedFormat =
        "Length: you asked for {0}. While the drafts are checked, 5 % more or less is accepted, and a miss never blocks a text on its own. When the checked text is within that, the final style edit must not take it outside your limits, or further outside them.";

    /// <summary>A single figure the person named; <c>{0}</c> is the figure with its unit.</summary>
    public const string PlanLengthFigureFormat =
        "Length: you named {0}. 5 % more or less is accepted, also after the final style edit, and a miss never blocks a text on its own.";

    /// <summary>For stored reports that hold only the sentence about the assumption.</summary>
    public const string PlanLengthFormat = "Length: {0}. This is an assumption, so it never blocks a text on its own.";

    public const string VerdictMet = "Met";
    public const string VerdictMetBeforeEdit = "Met before the final edit; the passage that showed it was changed";
    public const string VerdictViolated = "Not met";
    public const string VerdictUnclear = "Unclear";
    public const string VerdictNotJudged = "Not judged";

    public const string CheckAnswered = "completed";
    public const string CheckFailed = "could not be completed";
    public const string CheckNotRun = "not carried out";

    public const string RoundFirst = "First draft";
    public const string RoundRevisionFormat = "Draft {0}: revised";
    public const string RoundRepairFormat = "Draft {0}: repaired";
    public const string RoundNoNewVersion = "No new draft";
    public const string RoundStyle = "Final style edit";
    public const string RoundStyleAgain = "Final style edit, second try";

    public const string FoundNothing = "The checks found nothing that needed a change.";
    public const string FoundNothingCompleted = "The checks that were completed found nothing that needed a change.";
    public const string FoundBlockingOne = "1 point had to be fixed";
    public const string FoundBlockingFormat = "{0} points had to be fixed";
    public const string FoundHintOne = "1 suggestion";
    public const string FoundHintFormat = "{0} suggestions";
    public const string FoundLeadFormat = "Found: {0}.";
    public const string FoundUnverifiedOne = " 1 more note could not be matched to the text and was not counted.";
    public const string FoundUnverifiedFormat = " {0} more notes could not be matched to the text and were not counted.";

    public const string RecheckLeadFormat = "Compared with the best draft before it: {0}.";
    public const string RecheckResolvedNone = "no earlier point fixed";
    public const string RecheckResolvedOne = "1 earlier point fixed or no longer in the text";
    public const string RecheckResolvedFormat = "{0} earlier points fixed or no longer in the text";
    public const string RecheckStillFormat = "{0} still there";
    public const string RecheckUnknownFormat = "{0} could not be checked again";
    public const string RecheckNewOne = "1 new point in the changed passages";
    public const string RecheckNewFormat = "{0} new points in the changed passages";

    public const string OutcomeFirst = "This is the first checked draft. A later one replaces it only when the checks judge it better.";
    public const string OutcomeAccepted = "The checks judged this draft better, so it replaced the best draft before it.";
    public const string OutcomeRejected = "This draft was not used. The best draft before it was kept.";
    public const string OutcomeRepair = "Something got worse in this draft, so it was not used as it was. A targeted repair was the next step.";
    public const string OutcomeUnconfirmed = "This draft could not be checked again, so it was not used. The last fully checked draft was kept.";
    public const string OutcomeSameText = "The revision left the text as it was.";
    public const string OutcomeRevisionFailed = "The revision could not be written, so the best draft before it was kept.";
    public const string OutcomeNothingWritten = "No new draft was written in this step.";
    public const string OutcomeStyleApplied = "The edited wording was used.";
    public const string OutcomeStylePartly = "The edited wording was used for part of the text only.";
    public const string OutcomeStyleNoChange = "The edit returned the text unchanged.";
    public const string OutcomeStyleRetry = "This try was not used. The edit was tried a second time.";
    public const string OutcomeStyleNotUsed = "This edit was not used.";
    public const string OutcomeStyleNotUsedFormat = "This edit was not used: {0}.";

    public const string WhyNotWorthAChange = "Not worth a change";
    public const string WhyOutranked = "Left out in favour of more important points";
    public const string WhyNotAddressed = "Not taken up by the revision plan";

    public const string StyleLabelApplied = "Used";
    public const string StyleLabelPartly = "Used in part";
    public const string StyleLabelNoChange = "No change";
    public const string StyleLabelNotUsed = "Not used";
    public const string StyleLabelNotDone = "Not done";

    public const string WordsBeforeAfterFormat = "Words before the final edit: {0}. In the text you received: {1}.";
    public const string WordsOnlyCheckedFormat = "Words in the checked text: {0}. In the text you received: {1}.";
    public const string FirstVersionWordsFormat = "The first version you received had {0} words.";
    public const string HeadingsRemovedOne = "The final style edit removed 1 heading.";
    public const string HeadingsRemovedFormat = "The final style edit removed {0} headings.";

    public const string ReviewHiddenNote =
        "Some details of the checks are hidden here because they may repeat the About me details of the person who ordered this text.";

    /// <summary>
    /// The view of the review rounds of <paramref name="report"/>, or <c>null</c> for a report without them. With
    /// <paramref name="hideDetails"/> the texts that may repeat the About me details are left out. <paramref name="firstVersionWords"/>
    /// is the length of the first delivered version of the order, given only for a version that changed an earlier one.
    /// </summary>
    public static OrderReviewView? Review(RunReport report, bool hideDetails = false, int? firstVersionWords = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (report.Review is not { } review)
            return null;

        var rounds = ReviewRounds(review, hideDetails);
        return new OrderReviewView(
            Plan(review, hideDetails),
            rounds,
            review.CheckedInVersion is { } version ? string.Format(CultureInfo.InvariantCulture, CheckedInVersionFormat, version) : null,
            hideDetails ? [] : [.. review.Open.Select(Point)],
            hideDetails ? [] : [.. review.NotResolved.Select(Point)],
            hideDetails ? 0 : review.NotResolvedMore,
            hideDetails ? [] : [.. review.NotFollowed.Select(NotFollowedPoint)],
            hideDetails ? 0 : review.NotFollowedMore,
            StyleView(review, hideDetails, firstVersionWords),
            hideDetails ? ReviewHiddenNote : null,
            Facts(review));
    }

    private static OrderReviewFacts Facts(RunReportReview review) => new(
        review.VersionsWritten,
        review.DeliveredVersion,
        review.FullyChecked,
        review.Stop,
        review.Style.State,
        review.Style.State == StylePassState.NotApplied ? StyleReason(review.Style.Reason) : null,
        review.Style.RewordedOutsideChange,
        review.Style.WordsBefore,
        review.Style.WordsAfter,
        review.ModelCalls);

    private static string StyleReason(string? code) => KnownStyleReason(code) ?? StyleReasonUnknown;

    /// <summary>The summary line of the plan: how many points it has and how many of them the person asked for in so many words.</summary>
    public static string PlanSummary(ReportRubric rubric)
    {
        ArgumentNullException.ThrowIfNull(rubric);
        if (rubric.Origin == RubricOrigin.Fallback)
            return PlanFallback;
        var all = rubric.Criteria.Count;
        var own = rubric.Criteria.Count(IsInYourWords);
        if (all == 0)
            return PlanNothing;
        if (own == 0)
            return all == 1 ? PlanNoExplicitOne : string.Format(CultureInfo.InvariantCulture, PlanNoExplicitFormat, all);
        return all == 1 ? PlanPointsOne : string.Format(CultureInfo.InvariantCulture, PlanPointsFormat, all, own);
    }

    /// <summary>The name of the check that raises findings of <paramref name="source"/>.</summary>
    public static string SourceName(FindingSource source) => source switch
    {
        FindingSource.Checks => SystemCrew.DeterministicChecksProfile.DisplayName,
        FindingSource.Facts => SystemCrew.SourceFactCheckProfile.DisplayName,
        FindingSource.Requirements => SystemCrew.RequirementsReviewProfile.DisplayName,
        _ => SystemCrew.ReaderReviewProfile.DisplayName,
    };

    private static bool IsInYourWords(ReportCriterion criterion) =>
        criterion.Kind == CriterionKind.Explicit && !string.IsNullOrWhiteSpace(criterion.Quote);

    private static OrderReviewPlan? Plan(RunReportReview review, bool hideDetails)
    {
        if (review.Rubric is not { } rubric)
            return null;
        var lengthNote = LengthNote(rubric);
        var dropped = rubric.Dropped switch
        {
            <= 0 => null,
            1 => PlanDroppedOne,
            var n => string.Format(CultureInfo.InvariantCulture, PlanDroppedFormat, n),
        };
        return hideDetails
            ? new OrderReviewPlan(PlanSummary(rubric), null, null, null, [], [], [], lengthNote, dropped)
            : new OrderReviewPlan(PlanSummary(rubric), NullIfBlank(rubric.TextType), NullIfBlank(rubric.Reader), NullIfBlank(rubric.Purpose),
                [.. rubric.Criteria.Select(c => new OrderReviewCriterion(c.Requirement, IsInYourWords(c), c.Quote, c.Verdict, VerdictLabel(c.Verdict)))],
                [.. rubric.Risks.Where(r => !string.IsNullOrWhiteSpace(r))],
                [.. rubric.Advice.Where(a => !string.IsNullOrWhiteSpace(a))],
                lengthNote, dropped);
    }

    private static string? LengthNote(ReportRubric rubric)
    {
        if (rubric.Length is not { Band: { } band } length)
        {
            return string.IsNullOrWhiteSpace(rubric.LengthAssumption)
                ? null
                : string.Format(CultureInfo.InvariantCulture, PlanLengthFormat, rubric.LengthAssumption);
        }

        if (band.Kind == LengthKind.FixedBand)
            return string.Format(CultureInfo.InvariantCulture, PlanLengthDerivedFormat, length.Describe());

        var unit = band.Unit == LengthUnit.Words ? "words" : "characters";
        string Number(int value) => value.ToString("N0", CultureInfo.InvariantCulture);
        return (band.Min, band.Max) switch
        {
            ({ } min, { } max) when min == max => string.Format(CultureInfo.InvariantCulture, PlanLengthFigureFormat, $"{Number(min)} {unit}"),
            ({ } min, { } max) => string.Format(CultureInfo.InvariantCulture, PlanLengthStatedFormat, $"{Number(min)}–{Number(max)} {unit}"),
            ({ } min, null) => string.Format(CultureInfo.InvariantCulture, PlanLengthStatedFormat, $"at least {Number(min)} {unit}"),
            (null, { } max) => string.Format(CultureInfo.InvariantCulture, PlanLengthStatedFormat, $"at most {Number(max)} {unit}"),
            _ => null,
        };
    }

    private static string VerdictLabel(string verdict) => verdict switch
    {
        CriterionVerdictValues.Met => VerdictMet,
        CriterionVerdictValues.MetBeforeEdit => VerdictMetBeforeEdit,
        CriterionVerdictValues.Violated => VerdictViolated,
        CriterionVerdictValues.Unclear => VerdictUnclear,
        _ => VerdictNotJudged,
    };

    private static List<OrderReviewRound> ReviewRounds(RunReportReview review, bool hideDetails)
    {
        var source = review.CheckedInVersion is null
            ? review.Rounds
            : [.. review.Rounds.Where(r => r.Kind != RoundKind.StylePass)];
        var deliveredBase = source.LastOrDefault(r => r.Kind != RoundKind.StylePass && r.Version == review.DeliveredVersion
            && r.Decision is IterationDecisionCodes.First or IterationDecisionCodes.Accepted);

        var rounds = new List<OrderReviewRound>();
        var versions = new HashSet<int>();
        var styleRounds = 0;
        for (var index = 0; index < source.Count; index++)
        {
            var round = source[index];
            var style = round.Kind == RoundKind.StylePass;
            var written = !style && !round.RevisionFailed && round.Version > 0 && versions.Add(round.Version);
            if (style)
                styleRounds++;
            var title = style ? styleRounds > 1 ? RoundStyleAgain : RoundStyle
                : round.Kind == RoundKind.Draft ? RoundFirst
                : !written ? RoundNoNewVersion
                : string.Format(CultureInfo.InvariantCulture, round.Kind == RoundKind.Repair ? RoundRepairFormat : RoundRevisionFormat, round.Version);
            var retried = style && source.Skip(index + 1).Any(r => r.Kind == RoundKind.StylePass);
            var delivered = ReferenceEquals(round, deliveredBase);

            rounds.Add(new OrderReviewRound(
                round.Iteration,
                title,
                KindKey(round.Kind),
                round.Decision,
                [.. round.Reviewers.Select(r => new OrderReviewCheck(r.Name, r.State, CheckState(r.State)))],
                style || (!written && round.Kind != RoundKind.Draft) ? null : Found(round),
                !style && written && round.Kind != RoundKind.Draft ? Recheck(round) : null,
                Outcome(round, written, retried),
                style || round.Decision is IterationDecisionCodes.First or IterationDecisionCodes.Unchanged
                    ? []
                    : [.. round.Reasons.Where(r => !string.IsNullOrWhiteSpace(r))],
                hideDetails ? [] : [.. round.Changes.Where(c => !string.IsNullOrWhiteSpace(c))],
                hideDetails ? null : NullIfBlank(round.EditorNote),
                delivered));
        }

        return rounds;
    }

    private static string KindKey(RoundKind kind) => kind switch
    {
        RoundKind.Draft => "draft",
        RoundKind.Revision => "revision",
        RoundKind.Repair => "repair",
        _ => "style",
    };

    private static string CheckState(string state) => state switch
    {
        AnsweredState => CheckAnswered,
        FailedState => CheckFailed,
        _ => CheckNotRun,
    };

    private const string FailedState = "failed";

    private static string? Found(ReportRound round)
    {
        if (!round.Reviewers.Any(r => r.State == AnsweredState))
            return null;
        var parts = new List<string>();
        if (round.Blocking > 0)
            parts.Add(round.Blocking == 1 ? FoundBlockingOne : string.Format(CultureInfo.InvariantCulture, FoundBlockingFormat, round.Blocking));
        if (round.Hints > 0)
            parts.Add(round.Hints == 1 ? FoundHintOne : string.Format(CultureInfo.InvariantCulture, FoundHintFormat, round.Hints));
        var line = parts.Count > 0
            ? string.Format(CultureInfo.InvariantCulture, FoundLeadFormat, string.Join(" and ", parts))
            : round.Reviewers.Any(r => r.State == FailedState) ? FoundNothingCompleted : FoundNothing;
        return line + round.Unverified switch
        {
            <= 0 => string.Empty,
            1 => FoundUnverifiedOne,
            var n => string.Format(CultureInfo.InvariantCulture, FoundUnverifiedFormat, n),
        };
    }

    private static string? Recheck(ReportRound round)
    {
        if (round.Decision is not (IterationDecisionCodes.Accepted or IterationDecisionCodes.Rejected or IterationDecisionCodes.Repair
            or IterationDecisionCodes.Unconfirmed))
            return null;
        var parts = new List<string>
        {
            round.Resolved switch
            {
                0 => RecheckResolvedNone,
                1 => RecheckResolvedOne,
                var n => string.Format(CultureInfo.InvariantCulture, RecheckResolvedFormat, n),
            },
        };
        if (round.StillThere > 0)
            parts.Add(string.Format(CultureInfo.InvariantCulture, RecheckStillFormat, round.StillThere));
        if (round.Unknown > 0)
            parts.Add(string.Format(CultureInfo.InvariantCulture, RecheckUnknownFormat, round.Unknown));
        if (round.NewAgainst > 0)
            parts.Add(round.NewAgainst == 1 ? RecheckNewOne : string.Format(CultureInfo.InvariantCulture, RecheckNewFormat, round.NewAgainst));
        return string.Format(CultureInfo.InvariantCulture, RecheckLeadFormat, string.Join(", ", parts));
    }

    private static string? Outcome(ReportRound round, bool written, bool retried) => round.Decision switch
    {
        IterationDecisionCodes.First => OutcomeFirst,
        IterationDecisionCodes.Accepted => OutcomeAccepted,
        IterationDecisionCodes.Rejected => OutcomeRejected,
        IterationDecisionCodes.Repair => OutcomeRepair,
        IterationDecisionCodes.Unconfirmed => OutcomeUnconfirmed,
        IterationDecisionCodes.Unchanged => round.RevisionFailed ? OutcomeRevisionFailed : written ? OutcomeSameText : OutcomeNothingWritten,
        IterationDecisionCodes.StyleApplied => OutcomeStyleApplied,
        IterationDecisionCodes.StylePartly => OutcomeStylePartly,
        IterationDecisionCodes.StyleNoChange => OutcomeStyleNoChange,
        IterationDecisionCodes.StyleNotUsed => retried ? OutcomeStyleRetry
            : round.Reasons.Select(KnownStyleReason).FirstOrDefault(r => r is not null) is { } reason
                ? string.Format(CultureInfo.InvariantCulture, OutcomeStyleNotUsedFormat, reason)
                : OutcomeStyleNotUsed,
        _ => round.RevisionFailed ? OutcomeRevisionFailed : null,
    };

    private static string? KnownStyleReason(string? code) => code switch
    {
        StylePassReasons.SwitchedOff => StyleReasonSwitchedOff,
        StylePassReasons.NotConfigured => StyleReasonNotConfigured,
        StylePassReasons.Credit => StyleReasonCredit,
        StylePassReasons.Service => StyleReasonService,
        StylePassReasons.Time => StyleReasonTime,
        StylePassReasons.Rejected => StyleReasonRejected,
        StylePassReasons.Unverified => StyleReasonUnverified,
        _ => null,
    };

    private static OrderReviewPoint Point(ReportPoint point) =>
        new(SourceName(point.Source), point.Problem, NullIfBlank(point.Excerpt), NullIfBlank(point.Missing));

    private static OrderReviewNotFollowed NotFollowedPoint(ReportNotFollowed entry) => new(
        entry.Problem,
        entry.ReasonKind switch
        {
            PlanDiscardReasons.NotWorthAChange => WhyNotWorthAChange,
            PlanDiscardReasons.Outranked => WhyOutranked,
            _ => WhyNotAddressed,
        },
        entry.ReasonKind == PlanDiscardReasons.NotAddressed ? null : NullIfBlank(entry.Reason));

    private static OrderStyleEditView StyleView(RunReportReview review, bool hideDetails, int? firstVersionWords)
    {
        var style = review.Style;
        var used = style.State is StylePassState.Applied or StylePassState.PartlyApplied;
        var (key, label) = style.State switch
        {
            StylePassState.Applied => ("applied", StyleLabelApplied),
            StylePassState.PartlyApplied => ("partly_applied", StyleLabelPartly),
            StylePassState.AppliedNoChange => ("applied_no_change", StyleLabelNoChange),
            _ when style.Attempts == 0 => ("not_done", StyleLabelNotDone),
            _ => ("not_used", StyleLabelNotUsed),
        };
        return new OrderStyleEditView(
            key,
            label,
            [.. StyleEdit(review)],
            string.Format(CultureInfo.InvariantCulture, style.Attempts == 0 ? WordsOnlyCheckedFormat : WordsBeforeAfterFormat,
                style.WordsBefore, style.WordsAfter),
            firstVersionWords is { } first ? string.Format(CultureInfo.InvariantCulture, FirstVersionWordsFormat, first) : null,
            !used || style.HeadingsRemoved <= 0 ? null
                : style.HeadingsRemoved == 1 ? HeadingsRemovedOne
                : string.Format(CultureInfo.InvariantCulture, HeadingsRemovedFormat, style.HeadingsRemoved),
            used && !hideDetails ? style.Removed : [],
            used && !hideDetails ? style.FactsRemovedByEdit : [],
            used && !hideDetails ? style.NotesAboutRemovedText : []);
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
