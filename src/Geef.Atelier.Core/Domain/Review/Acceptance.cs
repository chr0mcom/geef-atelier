using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Writing;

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
/// the best version. <see cref="RegressedChecks"/> are the codes of checks that fell from passed to not passed or from not blocking
/// to blocking; their findings stand in <see cref="AgainstNew"/> (findings of checks are attributed by passed or not per version,
/// never by a quote).
/// </summary>
public sealed record RecheckResult(RoundDecision Decision, IReadOnlyDictionary<string, FindingStatus> Status,
    IReadOnlyList<ReviewFinding> AgainstNew, IReadOnlyList<ReviewFinding> ForBoth,
    IReadOnlyList<string> RegressedChecks, IReadOnlyList<string> Reasons);

/// <summary>
/// Accepts or rejects a revision on evidence. A criterion that the requirements review still judges violated stays the earlier
/// finding: it is not fixed, whatever the review says about the finding, and the finding of the new round about it is merged into the
/// earlier one (same fingerprint), unless that makes a point block that did not block before.
/// </summary>
public static class AcceptanceRule
{
    /// <summary>The decision about the recheck <paramref name="input"/>.</summary>
    public static RecheckResult Decide(RecheckInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var earlier = input.Earlier.Where(f => f.Disposition != FindingDisposition.Unverified).ToList();
        if (SameText(input.NewText, input.WritingBaseText ?? input.BaseText))
            return Unchanged(input, earlier);

        var changed = ChangedText.Of(input.BaseText, input.NewText);
        var status = new Dictionary<string, FindingStatus>(StringComparer.Ordinal);
        var againstNew = new List<ReviewFinding>();
        var forBoth = new List<ReviewFinding>();
        var regressed = new List<string>();

        RecheckChecks(input, earlier, status, againstNew, forBoth, regressed);
        foreach (var finding in earlier.Where(f => f.Source != FindingSource.Checks))
            status[finding.Id] = StatusOf(finding, input);

        foreach (var finding in input.NewFindings)
        {
            if (finding.Source == FindingSource.Checks || finding.Disposition == FindingDisposition.Unverified
                || IsKnown(finding, earlier, status))
                continue;
            (changed.OnlyInChangedPassage(finding) ? againstNew : forBoth).Add(finding);
        }

        return Judge(input, earlier, status, againstNew, forBoth, regressed);
    }

    private static RecheckResult Unchanged(RecheckInput input, List<ReviewFinding> earlier)
    {
        var state = SameText(input.NewText, input.BaseText) ? FindingStatus.StillThere : FindingStatus.Unknown;
        return new RecheckResult(RoundDecision.Unchanged, earlier.ToDictionary(f => f.Id, _ => state, StringComparer.Ordinal), [], [], [],
            ["The revision left the text as it was."]);
    }

    private static bool SameText(string left, string right) =>
        string.Equals(left.ReplaceLineEndings("\n").Trim(), right.ReplaceLineEndings("\n").Trim(), StringComparison.Ordinal);

    private static void RecheckChecks(RecheckInput input, List<ReviewFinding> earlier, Dictionary<string, FindingStatus> status,
        List<ReviewFinding> againstNew, List<ReviewFinding> forBoth, List<string> regressed)
    {
        var known = earlier.Where(f => f.Source == FindingSource.Checks).ToList();
        if (input.NewChecks.Count == 0)
        {
            foreach (var finding in known)
                status[finding.Id] = FindingStatus.Unknown;
            return;
        }

        var before = CheckKeys.Of(input.BaseChecks).ToDictionary(c => c.Key, c => c.Result, StringComparer.Ordinal);
        var after = CheckKeys.Of(input.NewChecks).ToDictionary(c => c.Key, c => c.Result, StringComparer.Ordinal);
        var reported = input.NewFindings.Where(f => f.Source == FindingSource.Checks)
            .GroupBy(f => f.Fingerprint, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        foreach (var finding in known)
        {
            if (!after.TryGetValue(finding.Fingerprint, out var now) || now.Passed)
                status[finding.Id] = FindingStatus.Resolved;
            else if (finding.Disposition == FindingDisposition.Blocking && !now.Blocking)
                status[finding.Id] = FindingStatus.Resolved;
            else
                status[finding.Id] = FindingStatus.StillThere;
        }

        var round = input.NewFindings.Select(f => f.Round).DefaultIfEmpty(0).Max();
        foreach (var (key, result) in CheckKeys.Of(input.NewChecks))
        {
            if (result.Passed)
                continue;
            var found = reported.GetValueOrDefault(key) ?? FindingAcceptance.FromCheck(key, result, round);
            before.TryGetValue(key, out var previous);
            if (previous is null || previous.Passed || !previous.Blocking && result.Blocking)
            {
                againstNew.Add(found);
                if (!regressed.Contains(result.Code))
                    regressed.Add(result.Code);
            }
            else if (!known.Any(f => f.Fingerprint == key && status[f.Id] == FindingStatus.StillThere))
            {
                forBoth.Add(found);
            }
        }
    }

    private static FindingStatus StatusOf(ReviewFinding finding, RecheckInput input)
    {
        if (!input.Answered.Contains(finding.Source))
            return FindingStatus.Unknown;

        if (finding.Source == FindingSource.Facts)
        {
            if (string.IsNullOrWhiteSpace(finding.Excerpt))
                return FindingStatus.Unknown;
            var hit = QuoteMatcher.Locate(input.NewText, finding.Excerpt);
            return hit.Found && hit.Exact ? FindingStatus.StillThere : FindingStatus.Resolved;
        }

        var verdict = finding.CriterionId is null || finding.Source != FindingSource.Requirements
            ? null
            : input.NewVerdicts?.FirstOrDefault(v => v.CriterionId == finding.CriterionId)?.Verdict;

        if (input.Reported.TryGetValue(finding.Id, out var reported) && reported is FindingStatus.Resolved or FindingStatus.StillThere)
            return verdict == CriterionVerdictValues.Violated ? FindingStatus.StillThere : reported;

        return verdict switch
        {
            CriterionVerdictValues.Met => FindingStatus.Resolved,
            CriterionVerdictValues.Violated => FindingStatus.StillThere,
            _ => FindingStatus.Unknown,
        };
    }

    private static bool IsKnown(ReviewFinding found, List<ReviewFinding> earlier, Dictionary<string, FindingStatus> status) =>
        earlier.Any(old => old.Source == found.Source
            && status.GetValueOrDefault(old.Id) != FindingStatus.Resolved
            && (found.Disposition != FindingDisposition.Blocking || old.Disposition == FindingDisposition.Blocking)
            && SamePoint(old, found));

    private static bool SamePoint(ReviewFinding old, ReviewFinding found)
    {
        if (old.Fingerprint == found.Fingerprint)
            return true;
        if (old.Source == FindingSource.Requirements)
            return old.CriterionId is not null && old.CriterionId == found.CriterionId;
        if (old.Code != found.Code || string.IsNullOrWhiteSpace(old.Excerpt) || string.IsNullOrWhiteSpace(found.Excerpt))
            return false;
        return QuoteVerifier.ContainsWholeWords(old.Excerpt, found.Excerpt) || QuoteVerifier.ContainsWholeWords(found.Excerpt, old.Excerpt);
    }

    private static RecheckResult Judge(RecheckInput input, List<ReviewFinding> earlier, Dictionary<string, FindingStatus> status,
        List<ReviewFinding> againstNew, List<ReviewFinding> forBoth, List<string> regressed)
    {
        var reasons = new List<string>();
        if (regressed.Count > 0)
            reasons.Add($"A check that did better before now fails: {string.Join(", ", regressed)}.");
        var newBlocking = againstNew.Count(f => f.Source != FindingSource.Checks && f.Disposition == FindingDisposition.Blocking);
        if (newBlocking > 0)
            reasons.Add($"The changed passages have {newBlocking} new blocking problem(s).");
        var newFacts = againstNew.Count(IsNewFact);
        if (newFacts > 0)
            reasons.Add($"The changed passages have {newFacts} new claim(s) the fact check could not back.");

        var resolved = earlier.Count(f => status.GetValueOrDefault(f.Id) == FindingStatus.Resolved);
        var unknown = earlier.Count(f => status.GetValueOrDefault(f.Id) == FindingStatus.Unknown);
        reasons.Add(resolved > 0
            ? $"{resolved} earlier point(s) were confirmed as fixed."
            : "No earlier point was confirmed as fixed.");

        RoundDecision decision;
        if (regressed.Count > 0 || newBlocking > 0 || newFacts > 0)
        {
            decision = input.RepairUsed ? RoundDecision.Rejected : RoundDecision.Repair;
        }
        else
        {
            var newHigh = againstNew.Count(f => f.Impact == FindingImpact.High);
            if (newHigh > 0)
                reasons.Add($"The changed passages have {newHigh} new serious problem(s).");
            if (unknown > 0)
                reasons.Add($"{unknown} earlier point(s) could not be checked again.");

            decision = newHigh > 0 ? RoundDecision.Rejected
                : resolved > 0 ? RoundDecision.Accepted
                : unknown > 0 ? RoundDecision.Unconfirmed
                : RoundDecision.Rejected;
        }

        return new RecheckResult(decision, status, againstNew, forBoth, regressed, reasons);
    }

    private static bool IsNewFact(ReviewFinding finding) =>
        finding.Source == FindingSource.Facts && finding.Code is FactFindingMetadata.UnsupportedCode
            or FactFindingMetadata.InstructionCode or FactFindingMetadata.SupersededCode;
}
