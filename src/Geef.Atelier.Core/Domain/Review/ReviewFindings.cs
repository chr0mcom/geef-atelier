using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.FactCheck;

namespace Geef.Atelier.Core.Domain.Review;

/// <summary>
/// One finding of a reviewer. The rules return findings with the id <see cref="UnassignedId"/>; the ledger of the run gives each its
/// id (<c>F1…</c>) when it is recorded. <see cref="Round"/> is the iteration that raised it, <see cref="Code"/> the check code, fact
/// code or reviewer code of the finding.
/// </summary>
public sealed record ReviewFinding(string Id, int Round, FindingSource Source, string Code, string? CriterionId,
    string? Excerpt, string? Excerpt2, string? Missing, string Problem, string? Suggestion, FindingImpact Impact,
    FindingDisposition Disposition, string Fingerprint, bool CheckPoint = false, bool SentToWriter = false)
{
    /// <summary>Id of a finding that the ledger has not recorded yet.</summary>
    public const string UnassignedId = "";
}

/// <summary>
/// Verdict about one criterion on one version; <see cref="Verdict"/> is one of <see cref="CriterionVerdictValues"/>,
/// <see cref="EvidenceExcerpt"/> the passage of the text that was found for it, if any.
/// </summary>
public sealed record CriterionVerdict(string CriterionId, string Verdict, string? EvidenceExcerpt);

/// <summary>What the code left out of an answer: quotes it could not find, entries over a cap and unusable entries.</summary>
public sealed record FindingCounters(int Unverified = 0, int OverCap = 0, int Dropped = 0)
{
    /// <summary>Nothing left out.</summary>
    public static FindingCounters None { get; } = new();
}

/// <summary>
/// Result of the requirements review after the code checked it. <see cref="Rubric"/> includes the criteria added from
/// <c>extra</c>; <see cref="Verdicts"/> has one entry per criterion of that rubric (<c>not_judged</c> when the answer has none);
/// <see cref="Earlier"/> holds only the <c>earlier</c> entries of the answer that count (the substitute from a verdict is applied by
/// <see cref="AcceptanceRule"/>).
/// </summary>
public sealed record RequirementsOutcome(ReviewRubric Rubric, IReadOnlyList<ReviewFinding> Findings,
    IReadOnlyList<CriterionVerdict> Verdicts, IReadOnlyDictionary<string, FindingStatus> Earlier, FindingCounters Counters);

/// <summary>Result of the reader review after the code checked it; <see cref="Earlier"/> as in <see cref="RequirementsOutcome"/>.</summary>
public sealed record ReaderOutcome(IReadOnlyList<ReviewFinding> Findings, IReadOnlyDictionary<string, FindingStatus> Earlier,
    FindingCounters Counters, string WouldAct, string FirstReaction);

/// <summary>Decides what each reviewer result becomes.</summary>
public static class FindingAcceptance
{
    /// <summary>The checks without a model of a run with review rounds: the checks of the direct path plus the derived length.</summary>
    public static IReadOnlyList<DraftCheckResult> Checks(string text, OrderConstraints constraints, bool revision, DerivedLength? length) =>
        throw new NotImplementedException();

    /// <summary>The findings from the results of the checks without a model.</summary>
    public static IReadOnlyList<ReviewFinding> FromChecks(IReadOnlyList<DraftCheckResult> results, int round) =>
        throw new NotImplementedException();

    /// <summary>The findings from the open findings of the fact check in <paramref name="mode"/>; none in the modes the ledger ignores.</summary>
    public static IReadOnlyList<ReviewFinding> FromFacts(IReadOnlyList<FactFinding> open, FactCheckMode mode, int round) =>
        throw new NotImplementedException();

    /// <summary>The findings and verdicts from the answer of the requirements review about <paramref name="text"/>.</summary>
    public static RequirementsOutcome FromRequirements(RequirementsAnswer answer, ReviewRubric rubric, string text,
        FactMaterial material, bool filesIncluded, int round) => throw new NotImplementedException();

    /// <summary>The findings from the answer of the reader review about <paramref name="text"/>.</summary>
    public static ReaderOutcome FromReader(ReaderAnswer answer, ReviewRubric rubric, string text, int round) =>
        throw new NotImplementedException();
}
