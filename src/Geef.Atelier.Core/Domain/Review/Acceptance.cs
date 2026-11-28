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
/// when no repair is possible: this line already had one, or no written version is left. <see cref="BaseAnswered"/> are the sources
/// that answered about the best version (<c>null</c> means all of them), <see cref="BaseVerdicts"/> the verdicts the requirements
/// review gave about it, one for each criterion it was asked about, <see cref="AskedCriteria"/> the ids of the criteria asked for
/// (<c>null</c> means that a violation counts as asked for when it blocks). <see cref="Length"/> is the length asked for, if any, and
/// <see cref="PlannedLength"/> one of <see cref="PlanLengths"/> from the plan of the editor.
/// </summary>
public sealed record RecheckInput(string BaseText, string NewText,
    IReadOnlyList<DraftCheckResult> BaseChecks, IReadOnlyList<DraftCheckResult> NewChecks,
    IReadOnlyList<ReviewFinding> Earlier, IReadOnlyDictionary<string, FindingStatus> Reported,
    IReadOnlyList<ReviewFinding> NewFindings, IReadOnlySet<FindingSource> Answered, bool RepairUsed,
    IReadOnlyList<CriterionVerdict>? NewVerdicts = null, string? WritingBaseText = null,
    IReadOnlySet<FindingSource>? BaseAnswered = null, IReadOnlyList<CriterionVerdict>? BaseVerdicts = null,
    IReadOnlySet<string>? AskedCriteria = null, LengthConstraint? Length = null, string PlannedLength = PlanLengths.Same);

/// <summary>
/// Decision about a recheck. <see cref="Status"/> is the state of every earlier finding on the new version,
/// <see cref="AgainstNew"/> the new findings that count only against the new version, <see cref="ForBoth"/> those that also hold for
/// the best version. <see cref="RegressedChecks"/> are the codes of checks that fell from passed to not passed or from not blocking
/// to blocking; their findings stand in <see cref="AgainstNew"/> (findings of checks are attributed by passed or not per version,
/// never by a quote).
/// </summary>
public sealed record RecheckResult(RoundDecision Decision, IReadOnlyDictionary<string, FindingStatus> Status,
    IReadOnlyList<ReviewFinding> AgainstNew, IReadOnlyList<ReviewFinding> ForBoth,
    IReadOnlyList<string> RegressedChecks, IReadOnlyList<string> Reasons)
{
    /// <summary>
    /// The findings that keep the version from being accepted whatever else it fixes, and that a targeted repair has to remove: failed
    /// checks, points asked for that the best version met, and the new fact points when there are more of them than before.
    /// <c>null</c> for a result that was not worked out by <see cref="AcceptanceRule"/>.
    /// </summary>
    public IReadOnlyList<ReviewFinding>? Regressions { get; init; }

    /// <summary>True when the version was not adopted because it lost a large share of the text that nothing asked to cut.</summary>
    public bool LostText { get; init; }
}

/// <summary>
/// Accepts or rejects a revision on evidence, by the net rule:
/// <list type="number">
/// <item>A revision that lost a large share of the text, although neither the plan nor the length asked for it, is rejected without a
/// repair, because a repair starts from the cut text.</item>
/// <item>Strict and point by point only what can be verified: a check that did better before and now fails, or a criterion asked for
/// that the best version met and the new one breaks, asks for one targeted repair.</item>
/// <item>Facts are compared as a whole: more points of the fact check than the best version has ask for a repair.</item>
/// <item>Otherwise the revision is accepted when the sum of failed checks, broken criteria asked for, other blocking findings and
/// fact points goes down, or stays the same while at least one earlier finding is confirmed as fixed and no new serious problem
/// stands in a changed passage.</item>
/// </list>
/// The new points of an accepted version stay open and go into the next revision. A criterion that the requirements review still
/// judges violated stays the earlier finding: it is not fixed, whatever the review says about the finding, and the finding of the new
/// round about it is merged into the earlier one (same fingerprint), unless that makes a point block that did not block before. A
/// point of an earlier finding holds as long as its finder, having answered, did not confirm it as fixed; only a finder that did not
/// answer leaves it unchecked. A point in a passage that both versions hold counts for both.
/// </summary>
public static class AcceptanceRule
{
    /// <summary>
    /// Share of the words of the best version below which a revision lost a large share of the text, unless the plan asks for a
    /// shorter text. When the best version is longer than the length asked for, the share counts from the highest accepted length.
    /// </summary>
    public const double MinKeptShare = 0.7;

    /// <summary>Fewest words a revision has to lose before the share counts; below it a short text can change a lot in a few words.</summary>
    public const int MinLostWords = 40;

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

        var broken = new List<ReviewFinding>();
        foreach (var finding in input.NewFindings)
        {
            if (finding.Source == FindingSource.Checks || finding.Disposition == FindingDisposition.Unverified
                || IsKnown(finding, earlier, status))
                continue;
            if (BreaksMetCriterion(finding, input, earlier, changed))
            {
                broken.Add(finding);
                againstNew.Add(finding);
                continue;
            }
            (changed.OnlyInChangedPassage(finding) ? againstNew : forBoth).Add(finding);
        }

        return Judge(input, earlier, status, againstNew, forBoth, regressed, broken);
    }

    private static bool BreaksMetCriterion(ReviewFinding finding, RecheckInput input, List<ReviewFinding> earlier, ChangedText changed)
    {
        if (finding.Source != FindingSource.Requirements || finding.Code != ReviewFindingCodes.Violated || finding.CriterionId is not { } id
            || !IsAsked(finding, input) || !input.Answered.Contains(FindingSource.Requirements)
            || input.BaseAnswered is { } before && !before.Contains(FindingSource.Requirements)
            || earlier.Any(f => IsViolation(f) && f.CriterionId == id))
            return false;

        return input.BaseVerdicts?.FirstOrDefault(v => v.CriterionId == id)?.Verdict switch
        {
            null => changed.OnlyInChangedPassage(finding),
            CriterionVerdictValues.Met => string.IsNullOrWhiteSpace(finding.Excerpt) || changed.OnlyInChangedPassage(finding),
            _ => false,
        };
    }

    private static bool IsAsked(ReviewFinding finding, RecheckInput input) =>
        input.AskedCriteria is { } asked
            ? finding.CriterionId is { } id && asked.Contains(id)
            : finding.Disposition == FindingDisposition.Blocking;

    private static bool IsViolation(ReviewFinding finding) =>
        finding.Source == FindingSource.Requirements && finding.Code == ReviewFindingCodes.Violated && finding.CriterionId is not null;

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
                return FindingStatus.StillThere;
            var hit = QuoteMatcher.Locate(input.NewText, finding.Excerpt);
            return hit.Found && hit.Exact ? FindingStatus.StillThere : FindingStatus.Resolved;
        }

        var verdict = finding.CriterionId is null || finding.Source != FindingSource.Requirements
            ? null
            : input.NewVerdicts?.FirstOrDefault(v => v.CriterionId == finding.CriterionId)?.Verdict;

        if (input.Reported.TryGetValue(finding.Id, out var reported) && reported is FindingStatus.Resolved or FindingStatus.StillThere)
            return verdict == CriterionVerdictValues.Violated ? FindingStatus.StillThere : reported;

        return verdict == CriterionVerdictValues.Met ? FindingStatus.Resolved : FindingStatus.StillThere;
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
        List<ReviewFinding> againstNew, List<ReviewFinding> forBoth, List<string> regressed, List<ReviewFinding> broken)
    {
        var factsComparable = input.Answered.Contains(FindingSource.Facts)
            && (input.BaseAnswered is not { } answered || answered.Contains(FindingSource.Facts));
        var shared = forBoth.Where(f => f.Source != FindingSource.Checks).ToList();
        var before = Tally(input, earlier.Concat(shared), factsComparable);
        var after = Tally(input,
            earlier.Where(f => status.GetValueOrDefault(f.Id) != FindingStatus.Resolved)
                .Concat(shared)
                .Concat(againstNew.Where(f => f.Source != FindingSource.Checks)),
            factsComparable);
        var checksBefore = input.BaseChecks.Count(c => !c.Passed);
        var checksAfter = input.NewChecks.Count == 0 ? checksBefore : input.NewChecks.Count(c => !c.Passed);
        var pointsBefore = checksBefore + before.Other + before.Facts;
        var pointsAfter = checksAfter + after.Other + after.Facts;
        var moreFacts = factsComparable && after.Facts > before.Facts;
        var lost = LostWords(input);

        var reasons = new List<string>();
        if (lost is { } words)
            reasons.Add($"The revision lost a large share of the text that nothing asked to cut ({words.Before} words before, {words.After} now).");
        if (regressed.Count > 0)
            reasons.Add($"A check that did better before now fails: {string.Join(", ", regressed)}.");
        if (broken.Count > 0)
            reasons.Add($"The new version breaks {broken.Select(f => f.CriterionId).Distinct().Count()} point(s) asked for that the best version met.");
        if (moreFacts)
            reasons.Add($"The fact check has {after.Facts} point(s) about the new version and {before.Facts} about the best one.");

        var resolved = earlier.Count(f => status.GetValueOrDefault(f.Id) == FindingStatus.Resolved);
        var unknown = earlier.Count(f => status.GetValueOrDefault(f.Id) == FindingStatus.Unknown);
        reasons.Add(resolved > 0
            ? $"{resolved} earlier point(s) were confirmed as fixed."
            : "No earlier point was confirmed as fixed.");
        reasons.Add($"Open points that count: {pointsBefore} before, {pointsAfter} now.");

        var hardWorse = regressed.Count > 0 || broken.Count > 0 || moreFacts;
        RoundDecision decision;
        if (lost is not null)
        {
            decision = RoundDecision.Rejected;
        }
        else if (hardWorse)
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

            decision = pointsAfter < pointsBefore ? RoundDecision.Accepted
                : pointsAfter > pointsBefore || newHigh > 0 ? RoundDecision.Rejected
                : resolved > 0 ? RoundDecision.Accepted
                : unknown > 0 ? RoundDecision.Unconfirmed
                : RoundDecision.Rejected;
        }

        var regressions = againstNew.Where(f => f.Source == FindingSource.Checks)
            .Concat(broken)
            .Concat(moreFacts ? againstNew.Where(IsFactPoint) : [])
            .ToList();
        return new RecheckResult(decision, status, againstNew, forBoth, regressed, reasons)
        {
            Regressions = regressions,
            LostText = lost is not null,
        };
    }

    private static (int Other, int Facts) Tally(RecheckInput input, IEnumerable<ReviewFinding> findings, bool factsComparable)
    {
        var counted = findings.Where(f => f.Source != FindingSource.Checks).ToList();
        var violated = counted.Where(f => IsViolation(f) && (f.Disposition == FindingDisposition.Blocking || IsAsked(f, input)))
            .Select(f => f.CriterionId!)
            .ToHashSet(StringComparer.Ordinal);
        var blocking = counted.Count(f => f.Disposition == FindingDisposition.Blocking && !IsFactPoint(f)
            && !(f.CriterionId is { } id && violated.Contains(id)));
        var facts = factsComparable ? counted.Where(IsFactPoint).Select(f => f.Fingerprint).Distinct(StringComparer.Ordinal).Count() : 0;
        return (violated.Count + blocking, facts);
    }

    private static (int Before, int After)? LostWords(RecheckInput input)
    {
        if (input.PlannedLength == PlanLengths.Shorter)
            return null;
        var before = DraftCheckEvaluator.CountWords(input.BaseText);
        var after = DraftCheckEvaluator.CountWords(input.NewText);
        if (before - after < MinLostWords)
            return null;

        var measuredBefore = before;
        var measuredAfter = after;
        double reference;
        if (input.Length is { } length && DraftCheckEvaluator.AcceptedBounds(length).High is { } high)
        {
            if (length.Unit == LengthUnit.Characters)
            {
                measuredBefore = DraftCheckEvaluator.CountCharacters(input.BaseText);
                measuredAfter = DraftCheckEvaluator.CountCharacters(input.NewText);
            }
            reference = Math.Min(measuredBefore, high);
        }
        else
        {
            reference = measuredBefore;
        }

        return measuredAfter < reference * MinKeptShare ? (before, after) : null;
    }

    private static bool IsFactPoint(ReviewFinding finding) =>
        finding.Source == FindingSource.Facts && finding.Code is FactFindingMetadata.UnsupportedCode
            or FactFindingMetadata.InstructionCode or FactFindingMetadata.SupersededCode;
}
