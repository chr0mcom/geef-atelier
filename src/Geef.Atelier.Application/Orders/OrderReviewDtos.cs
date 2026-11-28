using Geef.Atelier.Core.Domain.Review;

namespace Geef.Atelier.Application.Orders;

/// <summary>
/// What a person sees about the checks of a text with review rounds, in the order it happened: the plan of the planning advisor,
/// every round with every check by name and state, what stayed open or was not followed, and the final style edit. Built only by
/// <see cref="OrderCheckLines.Review"/>, so that web and MCP say the same. <see cref="CheckedInLine"/> is set for a version that only
/// caught up the style edit: the plan and the rounds are then those of the earlier version. <see cref="HiddenNote"/> is set when the
/// texts that may repeat the About me details of the person are left out because the viewer is not that person.
/// <see cref="Facts"/> holds the numbers and states behind the sentences, for answers that are read by programs.
/// </summary>
public sealed record OrderReviewView(
    OrderReviewPlan? Plan,
    IReadOnlyList<OrderReviewRound> Rounds,
    string? CheckedInLine,
    IReadOnlyList<OrderReviewPoint> StillOpen,
    IReadOnlyList<OrderReviewPoint> NotResolved,
    int NotResolvedMore,
    IReadOnlyList<OrderReviewNotFollowed> NotFollowed,
    int NotFollowedMore,
    OrderStyleEditView StyleEdit,
    string? HiddenNote = null,
    OrderReviewFacts? Facts = null);

/// <summary>
/// The numbers and states of the review rounds. <see cref="StyleEditReason"/> is the fixed plain-English reason why the final style
/// edit was not used, otherwise <c>null</c>. <see cref="RewordedOutsideChange"/> counts the passages the final style edit reworded
/// outside a requested change. <see cref="ModelCalls"/> counts the model calls of the new roles of the run.
/// </summary>
public sealed record OrderReviewFacts(
    int VersionsWritten,
    int DeliveredVersion,
    bool FullyChecked,
    ReviewStopReason Stop,
    StylePassState StyleEdit,
    string? StyleEditReason,
    int RewordedOutsideChange,
    int WordsBeforeStyleEdit,
    int WordsAfterStyleEdit,
    int ModelCalls);

/// <summary>
/// The plan the text was checked against. <see cref="Summary"/> says how many points it has; the other texts are what the planning
/// advisor wrote, in the language of the request. <see cref="LengthNote"/> states the assumption behind a length worked out from
/// minutes or pages.
/// </summary>
public sealed record OrderReviewPlan(
    string Summary,
    string? TextType,
    string? Reader,
    string? Purpose,
    IReadOnlyList<OrderReviewCriterion> Points,
    IReadOnlyList<string> Risks,
    IReadOnlyList<string> Advice,
    string? LengthNote,
    string? DroppedNote)
{
    /// <summary>True when there is something to show besides the summary and the length note.</summary>
    public bool HasDetails => !string.IsNullOrWhiteSpace(TextType) || !string.IsNullOrWhiteSpace(Reader)
        || !string.IsNullOrWhiteSpace(Purpose) || Points.Count > 0 || Risks.Count > 0 || Advice.Count > 0;
}

/// <summary>
/// One point of the plan with its result for the delivered text; <see cref="VerdictKey"/> is one of
/// <see cref="Core.Domain.Review.CriterionVerdictValues"/>. <see cref="InYourWords"/> marks a point asked for in so many words.
/// </summary>
public sealed record OrderReviewCriterion(string Requirement, bool InYourWords, string? Quote, string VerdictKey, string VerdictLabel);

/// <summary>
/// One round: the first version, a revision, a repair or the final style edit. <see cref="Checks"/> lists every check of the round by
/// name with its state. <see cref="Reasons"/> say why a version was or was not used. <see cref="AskedOfWriter"/> are the changes the
/// writer was asked for; whether they worked is only said by <see cref="RecheckLine"/>. <see cref="AdvisorNote"/> is what the revision
/// advisor said about the version before. <see cref="IsDeliveredVersion"/> marks the round whose version the delivered text comes from.
/// </summary>
public sealed record OrderReviewRound(
    int Iteration,
    string Title,
    string KindKey,
    string? DecisionKey,
    IReadOnlyList<OrderReviewCheck> Checks,
    string? FoundLine,
    string? RecheckLine,
    string? OutcomeLine,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<string> AskedOfWriter,
    string? AdvisorNote,
    bool IsDeliveredVersion);

/// <summary>A check of a round; <see cref="StateKey"/> is <c>answered</c>, <c>failed</c> or <c>not_applicable</c>.</summary>
public sealed record OrderReviewCheck(string Name, string StateKey, string StateLabel);

/// <summary>A point that is open or was not resolved, with the check that raised it and the passage it is about.</summary>
public sealed record OrderReviewPoint(string SourceName, string Problem, string? Excerpt, string? Missing);

/// <summary>A suggestion the revision advisor did not follow, why, and what it said.</summary>
public sealed record OrderReviewNotFollowed(string Problem, string Why, string? Reason);

/// <summary>
/// The final style edit. <see cref="StateKey"/> is <c>applied</c>, <c>partly_applied</c>, <c>applied_no_change</c>, <c>not_used</c>
/// (it was tried and not used) or <c>not_done</c> (it never ran). <see cref="Lines"/> are the fixed sentences about it;
/// <see cref="WordsLine"/> always gives the number of words before and after it.
/// </summary>
public sealed record OrderStyleEditView(
    string StateKey,
    string StateLabel,
    IReadOnlyList<string> Lines,
    string WordsLine,
    string? FirstVersionLine,
    string? HeadingsLine,
    IReadOnlyList<string> Removed,
    IReadOnlyList<string> RemovedFacts,
    IReadOnlyList<string> NotesAboutRemovedText);
