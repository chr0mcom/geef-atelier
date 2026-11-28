using Geef.Atelier.Core.Domain.Checks;

namespace Geef.Atelier.Core.Domain.Review;

/// <summary>
/// Everything the acceptance rule needs about a recheck. <see cref="BaseText"/>, <see cref="BaseChecks"/> and <see cref="Earlier"/>
/// belong to the best version. <see cref="Reported"/> holds what the model reviewers said about earlier findings (finding id to
/// state); the states of findings of the checks and of the fact check are worked out by the rule itself from the checks, the text and
/// <see cref="Answered"/>. <see cref="NewVerdicts"/> are the verdicts of the requirements review about the new version, the
/// substitute for a missing report. <see cref="WritingBaseText"/> is the text the writer was given when that is not the best version
/// (a repair); a new text equal to it counts as unchanged, <c>null</c> means <see cref="BaseText"/>. <see cref="RepairUsed"/> is true
/// when no repair is possible: this line already had one, or no written version is left.
/// </summary>
public sealed record RecheckInput(string BaseText, string NewText,
    IReadOnlyList<DraftCheckResult> BaseChecks, IReadOnlyList<DraftCheckResult> NewChecks,
    IReadOnlyList<ReviewFinding> Earlier, IReadOnlyDictionary<string, FindingStatus> Reported,
    IReadOnlyList<ReviewFinding> NewFindings, IReadOnlySet<FindingSource> Answered, bool RepairUsed,
    IReadOnlyList<CriterionVerdict>? NewVerdicts = null, string? WritingBaseText = null);

/// <summary>
/// Decision about a recheck. <see cref="Status"/> is the state of every earlier finding on the new version,
/// <see cref="AgainstNew"/> the new findings that count only against the new version, <see cref="ForBoth"/> those that also hold for
/// the best version. <see cref="RegressedChecks"/> are the codes of checks that fell from passed to not passed; their findings stand
/// in <see cref="AgainstNew"/> (findings of checks are attributed by passed or not per version, never by a quote).
/// </summary>
public sealed record RecheckResult(RoundDecision Decision, IReadOnlyDictionary<string, FindingStatus> Status,
    IReadOnlyList<ReviewFinding> AgainstNew, IReadOnlyList<ReviewFinding> ForBoth,
    IReadOnlyList<string> RegressedChecks, IReadOnlyList<string> Reasons);

/// <summary>Accepts or rejects a revision on evidence.</summary>
public static class AcceptanceRule
{
    /// <summary>The decision about the recheck <paramref name="input"/>.</summary>
    public static RecheckResult Decide(RecheckInput input) => throw new NotImplementedException();
}
