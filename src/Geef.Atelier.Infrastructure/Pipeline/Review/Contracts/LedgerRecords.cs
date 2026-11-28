using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>Which rounds a reviewer takes part in.</summary>
internal enum ReviewPhase
{
    /// <summary>Draft, revision and repair rounds.</summary>
    Check = 0,

    /// <summary>Style rounds.</summary>
    Style = 1,
}

/// <summary>Whether a reviewer of a check round answered.</summary>
internal enum ReviewerState { Answered = 0, Failed = 1, NotApplicable = 2 }

/// <summary>
/// The result of one reviewer in one check round. Every call of a recording reviewer records exactly one of these, also when it
/// failed (then without findings); a later record for the same iteration and source replaces the earlier one. <see cref="Verdicts"/>
/// come from the requirements review only, <see cref="Earlier"/> from the requirements and the reader review.
/// </summary>
internal sealed record ReviewRecord(int Iteration, string Reviewer, FindingSource Source, ReviewerState State, string? Model,
    IReadOnlyList<ReviewFinding> Findings, IReadOnlyList<CriterionVerdict> Verdicts,
    IReadOnlyDictionary<string, FindingStatus> Earlier, FindingCounters Counters);

/// <summary>
/// One iteration. <see cref="Version"/> is the number of the written version (<c>1…</c>); a style round and a failed revision carry
/// the number of the version they started from. <see cref="Text"/> is the text of the iteration (for a failed revision the unchanged
/// base text, for a style round the complete answer of the style editor or, without one, the base text),
/// <see cref="BaseText"/> the text the writer or editor was given. <see cref="DecisionCode"/> is one of
/// <see cref="IterationDecisionCodes"/> once the round is closed.
/// </summary>
internal sealed record ReviewRoundRecord(int Iteration, RoundKind Kind, int Version, string Text, string? BaseText,
    WriterNotesSplit? Notes, RevisionPlan? Plan, IReadOnlyList<DraftCheckResult> Checks, IReadOnlyList<ReviewRecord> Reviews,
    RecheckResult? Recheck, string? DecisionCode, bool RevisionFailed);

/// <summary>A revision that was not adopted, for the next plan of the iteration advisor.</summary>
internal sealed record RejectedRevision(int Iteration, RevisionPlan Plan, RecheckResult Result, string Text);

/// <summary>
/// What the run delivers. <see cref="Iteration"/> is the iteration the delivered version belongs to (the style iteration when the
/// style edit was used in full or in part, otherwise the best version).
/// </summary>
internal sealed record DeliveredText(string Text, int Iteration, StylePassState StyleState, string? StyleReason);

/// <summary>
/// The earlier version a run starts from, if any: its <see cref="Version"/> in the order and its report.
/// <see cref="StyleDelivered"/> says that its style edit was applied in full, in part or without change;
/// <see cref="RestyleOnly"/> that only the style edit is caught up, so no reviewer of a check round runs. For such a run
/// <see cref="Converged"/> says that the earlier run passed all checks, <see cref="Text"/> is its delivered text,
/// <see cref="Revision"/> that it changed a version before it and <see cref="ChangedText"/> the text of that version;
/// <see cref="StyleDelivered"/> then refers to that version, whose text the caught-up one builds on.
/// </summary>
internal sealed record ReviewPredecessor(int? Version, RunReport? Report, bool StyleDelivered, bool RestyleOnly,
    bool Converged = false, string? Text = null, bool Revision = false, string? ChangedText = null);
