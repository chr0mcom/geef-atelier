using Geef.Atelier.Core.Domain.Review;

namespace Geef.Atelier.Core.Domain.Reports;

/// <summary>
/// The part of a run report about the review rounds and the final style edit. <see cref="CheckedInVersion"/> is set for a run that only
/// caught up the style edit: the checks and rounds are those made for that version of the order. <see cref="NotResolvedMore"/> and
/// <see cref="NotFollowedMore"/> count the points left out of the lists by their limits.
/// </summary>
public sealed record RunReportReview(ReportRubric? Rubric, IReadOnlyList<ReportRound> Rounds, int VersionsWritten,
    int DeliveredVersion, ReviewStopReason Stop, bool FullyChecked, IReadOnlyList<ReportPoint> Open,
    IReadOnlyList<ReportPoint> NotResolved, IReadOnlyList<ReportNotFollowed> NotFollowed, ReportStyle Style,
    int ModelCalls, long InputChars, IReadOnlyDictionary<string, string> PromptVersions, int? CheckedInVersion = null,
    int NotResolvedMore = 0, int NotFollowedMore = 0);

/// <summary>
/// The rubric as the report shows it. <see cref="LektoratTextsorte"/>, <see cref="StructureFixed"/> and <see cref="Length"/> are kept so
/// that a run that only catches up the style edit can give it the same conditions.
/// </summary>
public sealed record ReportRubric(string TextType, string Reader, string Purpose, RubricOrigin Origin,
    IReadOnlyList<ReportCriterion> Criteria, IReadOnlyList<string> Risks, IReadOnlyList<string> Advice,
    string? LengthAssumption, int Dropped, string? LektoratTextsorte = null, bool StructureFixed = false, DerivedLength? Length = null);

/// <summary>A criterion with its verdict (<see cref="CriterionVerdictValues"/>).</summary>
public sealed record ReportCriterion(string Id, CriterionKind Kind, string Requirement, string? Quote, bool Downgraded,
    string Verdict);

/// <summary>
/// One iteration; <see cref="Decision"/> is one of <see cref="IterationDecisionCodes"/>. <see cref="RevisionFailed"/> says that the
/// writer could not write this revision, so that no version came of it. <see cref="EditorNote"/> is what the iteration advisor said
/// about the version it planned from, only when the advisor itself answered (never for a substitute or a repair plan).
/// </summary>
public sealed record ReportRound(int Iteration, int Version, RoundKind Kind, IReadOnlyList<ReportReviewer> Reviewers,
    int Blocking, int Hints, int Unverified, string? Decision, IReadOnlyList<string> Reasons, IReadOnlyList<string> Changes,
    int Resolved, int StillThere, int Unknown, int NewAgainst, bool RevisionFailed = false, string? EditorNote = null);

/// <summary>A reviewer of a round; <see cref="State"/> is <c>answered</c>, <c>failed</c> or <c>not_applicable</c>.</summary>
public sealed record ReportReviewer(string Name, string State, string? Model);

/// <summary>A point that is open or was not resolved.</summary>
public sealed record ReportPoint(FindingSource Source, string? CriterionId, string Problem, string? Excerpt,
    string? Missing, FindingImpact Impact);

/// <summary>A suggestion the editor did not follow, with its reason.</summary>
public sealed record ReportNotFollowed(string Problem, string ReasonKind, string Reason);

/// <summary>
/// The final style edit. <see cref="UnverifiedDifferences"/> counts differences the comparison reported about a used edit that could
/// not be checked against the text, so that it cannot be said that no fact changed.
/// </summary>
public sealed record ReportStyle(StylePassState State, string? Reason, string Model, string? Provider, decimal? CostUsd,
    int Attempts, int Sections, int SectionsReverted, int WordsBefore, int WordsAfter, int HeadingsRemoved,
    int RewordedOutsideChange, string? Classification, IReadOnlyList<string> Auflagen,
    IReadOnlyList<ReportStyleViolation> Violations, IReadOnlyList<string> Removed, IReadOnlyList<string> FactsRemovedByEdit,
    IReadOnlyList<string> NotesAboutRemovedText, int UnverifiedDifferences = 0);

/// <summary>A violation of one attempt of the style edit.</summary>
public sealed record ReportStyleViolation(string Category, string? Original, string? Found, int Attempt);
