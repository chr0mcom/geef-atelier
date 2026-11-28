using System.Text.RegularExpressions;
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
/// (<c>null</c> means that a violation counts as asked for when it blocks). <see cref="Length"/> is the length asked for, if any,
/// <see cref="PlannedLength"/> one of <see cref="PlanLengths"/> from the plan of the editor, and <see cref="CriterionQuotes"/> the
/// words of the request behind each criterion, by its id.
/// </summary>
public sealed record RecheckInput(string BaseText, string NewText,
    IReadOnlyList<DraftCheckResult> BaseChecks, IReadOnlyList<DraftCheckResult> NewChecks,
    IReadOnlyList<ReviewFinding> Earlier, IReadOnlyDictionary<string, FindingStatus> Reported,
    IReadOnlyList<ReviewFinding> NewFindings, IReadOnlySet<FindingSource> Answered, bool RepairUsed,
    IReadOnlyList<CriterionVerdict>? NewVerdicts = null, string? WritingBaseText = null,
    IReadOnlySet<FindingSource>? BaseAnswered = null, IReadOnlyList<CriterionVerdict>? BaseVerdicts = null,
    IReadOnlySet<string>? AskedCriteria = null, LengthConstraint? Length = null, string PlannedLength = PlanLengths.Same,
    IReadOnlyDictionary<string, string>? CriterionQuotes = null);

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
    /// The findings a targeted repair has to remove: failed checks and points asked for that the best version met, with the new fact
    /// points when there are more of them than before; for a version that fixed something and still weighs more than the best one,
    /// every new point that counts against it. <c>null</c> for a result that was not worked out by <see cref="AcceptanceRule"/>.
    /// </summary>
    public IReadOnlyList<ReviewFinding>? Regressions { get; init; }

    /// <summary>True when the version was not adopted because it lost a large share of the text that nothing asked to cut.</summary>
    public bool LostText { get; init; }
}

/// <summary>
/// Accepts or rejects a revision on evidence:
/// <list type="number">
/// <item>A revision that lost a large share of the text, although neither the plan nor the length asked for it, is rejected without a
/// repair, because a repair starts from the cut text. Sentences that held a point the writer was asked to take out, and that are
/// gone, do not count as lost.</item>
/// <item>When the fact check or the requirements review answered about the best version and not about the new one, the new version
/// cannot be judged and does not replace it.</item>
/// <item>Strict and point by point only what can be verified: a check that did better before and now fails, or a criterion asked for
/// that the best version met and the new one breaks, asks for one targeted repair. This is judged by the verdict about the
/// criterion, also when the report of the violation quotes nothing or nothing that can be found.</item>
/// <item>Everything else is weighed as a whole. Each version gets one score over all its findings: a failed check or a criterion
/// asked for that is violated weighs <see cref="UnmetWeight"/>, every other open blocking point <see cref="BlockingWeight"/> and
/// every point of the fact check <see cref="FactWeight"/>. A lower score is accepted. A higher score asks for a repair when the
/// version fixed a check or a criterion or resolved a finding, and is rejected otherwise. An equal score is accepted only when at
/// least one earlier finding is confirmed as fixed, no new serious problem stands in a changed passage and the version has no more
/// fact points than the best one.</item>
/// </list>
/// The new points of an accepted version stay open and go into the next revision. A criterion that the requirements review still
/// judges violated stays the earlier finding: it is not fixed, whatever the review says about the finding, and the finding of the new
/// round about it is merged into the earlier one (same fingerprint), unless that makes a point block that did not block before. A
/// point of an earlier finding holds as long as its finder, having answered, did not confirm it as fixed; only a finder that did not
/// answer leaves it unchecked. A point in a passage that both versions hold counts for both; something missing that the best
/// version demonstrably held (a number or an address) counts against the new one alone.
/// </summary>
public static partial class AcceptanceRule
{
    /// <summary>Weight of a failed check or of a violated criterion asked for.</summary>
    public const int UnmetWeight = 3;

    /// <summary>Weight of every other open blocking point.</summary>
    public const int BlockingWeight = 2;

    /// <summary>Weight of a point of the fact check.</summary>
    public const int FactWeight = 1;

    /// <summary>
    /// Most fact points a new text may have beyond those of the best draft, whatever else it fixes; with more it is repaired or
    /// rejected, so that several fixed requirements never pay for a batch of new unsupported statements.
    /// </summary>
    public const int MaxAdditionalFactPoints = 2;

    /// <summary>
    /// Share of the words of the best version below which a revision lost a large share of the text, unless the plan asks for a
    /// shorter text. When the best version is longer than the length asked for, the share counts from the highest accepted length.
    /// </summary>
    public const double MinKeptShare = 0.7;

    /// <summary>Fewest words a revision has to lose before the share counts; below it a short text can change a lot in a few words.</summary>
    public const int MinLostWords = 40;

    private const int MinLiteralDigits = 4;

    [GeneratedRegex(@"(?<=\d)[ /().\-]+(?=\d)", RegexOptions.CultureInvariant)]
    private static partial Regex DigitSeparators();

    [GeneratedRegex(@"[\p{L}\d._%+\-]+@[\p{L}\d\-]+(?:\.[\p{L}\d\-]+)+|(?:https?://|www\.)[^\s)\]>""“”]*[\p{L}\d/]|\d+",
        RegexOptions.CultureInvariant)]
    private static partial Regex Literal();

    [GeneratedRegex(@"(?<=[.!?…][""“”»)\]]?)\s+|\s*\n\s*", RegexOptions.CultureInvariant)]
    private static partial Regex SentenceBreak();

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
            if (finding.Source == FindingSource.Checks)
                continue;
            if (finding.Disposition == FindingDisposition.Unverified)
            {
                if (UnprovenlyBreaksMetCriterion(finding, input, earlier))
                {
                    var counted = finding with { Id = ReviewFinding.UnassignedId, Disposition = FindingDisposition.Hint };
                    broken.Add(counted);
                    againstNew.Add(counted);
                }
                continue;
            }
            if (IsKnown(finding, earlier, status))
                continue;
            if (BreaksMetCriterion(finding, input, earlier, changed))
            {
                broken.Add(finding);
                againstNew.Add(finding);
                continue;
            }
            (changed.OnlyInChangedPassage(finding) || TakenOut(finding, input) ? againstNew : forBoth).Add(finding);
        }

        return Judge(input, earlier, status, againstNew, forBoth, regressed, broken);
    }

    private static bool CanBreakACriterion(ReviewFinding finding, RecheckInput input, List<ReviewFinding> earlier) =>
        IsViolation(finding) && IsAsked(finding, input) && input.Answered.Contains(FindingSource.Requirements)
        && AnsweredOnBase(input, FindingSource.Requirements)
        && !earlier.Any(f => IsViolation(f) && f.CriterionId == finding.CriterionId);

    private static bool BreaksMetCriterion(ReviewFinding finding, RecheckInput input, List<ReviewFinding> earlier, ChangedText changed)
    {
        if (!CanBreakACriterion(finding, input, earlier))
            return false;

        return BaseVerdict(input, finding.CriterionId!)?.Verdict switch
        {
            null => changed.OnlyInChangedPassage(finding) || TakenOut(finding, input),
            CriterionVerdictValues.Met => string.IsNullOrWhiteSpace(finding.Excerpt) || changed.OnlyInChangedPassage(finding),
            _ => false,
        };
    }

    private static bool UnprovenlyBreaksMetCriterion(ReviewFinding finding, RecheckInput input, List<ReviewFinding> earlier) =>
        CanBreakACriterion(finding, input, earlier)
        && BaseVerdict(input, finding.CriterionId!)?.Verdict == CriterionVerdictValues.Met
        && input.NewVerdicts?.Any(v => v.CriterionId == finding.CriterionId && v.UnprovenViolation) == true;

    private static CriterionVerdict? BaseVerdict(RecheckInput input, string criterionId) =>
        input.BaseVerdicts?.FirstOrDefault(v => v.CriterionId == criterionId);

    private static bool AnsweredOnBase(RecheckInput input, FindingSource source) =>
        input.BaseAnswered is not { } answered || answered.Contains(source);

    private static bool TakenOut(ReviewFinding finding, RecheckInput input)
    {
        if (!IsViolation(finding) || !string.IsNullOrWhiteSpace(finding.Excerpt) || BaseVerdict(input, finding.CriterionId!) is not null)
            return false;
        var asked = $"{input.CriterionQuotes?.GetValueOrDefault(finding.CriterionId!)} {finding.Missing}";
        var before = Literals(input.BaseText);
        var after = Literals(input.NewText);
        return Literals(asked).Any(l => before.Contains(l) && !after.Contains(l));
    }

    private static HashSet<string> Literals(string text) =>
        [.. Literal().Matches(DigitSeparators().Replace(text, string.Empty))
            .Select(m => m.Value.ToLowerInvariant())
            .Where(v => !char.IsAsciiDigit(v[0]) || v.Length >= MinLiteralDigits)];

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
            [AcceptanceReasons.Unchanged]);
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

        var judged = finding.CriterionId is null || finding.Source != FindingSource.Requirements
            ? null
            : input.NewVerdicts?.FirstOrDefault(v => v.CriterionId == finding.CriterionId);
        var verdict = judged?.UnprovenViolation == true ? CriterionVerdictValues.Violated : judged?.Verdict;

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

    private sealed record Weighed(int Score, int Facts, IReadOnlySet<string> Violated, int FailedChecks);

    private static RecheckResult Judge(RecheckInput input, List<ReviewFinding> earlier, Dictionary<string, FindingStatus> status,
        List<ReviewFinding> againstNew, List<ReviewFinding> forBoth, List<string> regressed, List<ReviewFinding> broken)
    {
        var factsComparable = input.Answered.Contains(FindingSource.Facts) && AnsweredOnBase(input, FindingSource.Facts);
        var missingChecks = new[] { FindingSource.Facts, FindingSource.Requirements }
            .Where(s => !input.Answered.Contains(s) && AnsweredOnBase(input, s))
            .ToList();
        var shared = forBoth.Where(f => f.Source != FindingSource.Checks).ToList();
        var checksBefore = input.BaseChecks.Count(c => !c.Passed);
        var checksAfter = input.NewChecks.Count == 0 ? checksBefore : input.NewChecks.Count(c => !c.Passed);
        var before = Weigh(input, earlier.Concat(shared), input.BaseVerdicts, checksBefore, factsComparable);
        var after = Weigh(input,
            earlier.Where(f => status.GetValueOrDefault(f.Id) != FindingStatus.Resolved)
                .Concat(shared)
                .Concat(againstNew),
            input.NewVerdicts, checksAfter, factsComparable);
        var moreFacts = after.Facts > before.Facts;
        var lost = LostWords(input, earlier, status);

        var resolved = earlier.Count(f => status.GetValueOrDefault(f.Id) == FindingStatus.Resolved);
        var unknown = earlier.Count(f => status.GetValueOrDefault(f.Id) == FindingStatus.Unknown);
        var newHigh = againstNew.Count(f => f.Impact == FindingImpact.High);
        var fixedSomething = resolved > 0 || input.NewChecks.Count > 0 && after.FailedChecks < before.FailedChecks
            || before.Violated.Except(after.Violated).Any();
        var counting = againstNew.Where(f => IsFactPoint(f) || f.Disposition == FindingDisposition.Blocking
                || IsViolation(f) && IsAsked(f, input))
            .ToList();

        var regressions = againstNew.Where(f => f.Source == FindingSource.Checks)
            .Concat(broken)
            .Concat(moreFacts ? againstNew.Where(IsFactPoint) : [])
            .ToList();
        var hardWorse = regressed.Count > 0 || broken.Count > 0;

        RoundDecision decision;
        if (lost is not null)
        {
            decision = RoundDecision.Rejected;
        }
        else if (missingChecks.Count > 0)
        {
            decision = RoundDecision.Unconfirmed;
        }
        else if (hardWorse)
        {
            decision = input.RepairUsed ? RoundDecision.Rejected : RoundDecision.Repair;
        }
        else if (after.Score < before.Score && after.Facts <= before.Facts + MaxAdditionalFactPoints)
        {
            decision = RoundDecision.Accepted;
        }
        else if (after.Score < before.Score)
        {
            regressions = regressions.Union(counting).ToList();
            decision = input.RepairUsed ? RoundDecision.Rejected : RoundDecision.Repair;
        }
        else if (after.Score > before.Score)
        {
            regressions = regressions.Union(counting).ToList();
            decision = fixedSomething && !input.RepairUsed && regressions.Count > 0 ? RoundDecision.Repair : RoundDecision.Rejected;
        }
        else
        {
            decision = newHigh > 0 || moreFacts ? RoundDecision.Rejected
                : resolved > 0 ? RoundDecision.Accepted
                : unknown > 0 ? RoundDecision.Unconfirmed
                : RoundDecision.Rejected;
        }

        var reasons = AcceptanceReasons.Of(new AcceptanceFacts(decision, lost, missingChecks, regressed,
            broken.Select(f => f.CriterionId).Distinct().Count(), resolved, before.Score, after.Score,
            factsComparable ? (before.Facts, after.Facts) : null, newHigh, unknown));
        return new RecheckResult(decision, status, againstNew, forBoth, regressed, reasons)
        {
            Regressions = regressions,
            LostText = lost is not null,
        };
    }

    private static Weighed Weigh(RecheckInput input, IEnumerable<ReviewFinding> findings, IReadOnlyList<CriterionVerdict>? verdicts,
        int failedChecks, bool factsComparable)
    {
        var counted = findings.Where(f => f.Source != FindingSource.Checks).ToList();
        var violated = counted.Where(f => IsViolation(f) && (f.Disposition == FindingDisposition.Blocking || IsAsked(f, input)))
            .Select(f => f.CriterionId!)
            .Concat((verdicts ?? []).Where(v => v.UnprovenViolation && input.AskedCriteria?.Contains(v.CriterionId) == true)
                .Select(v => v.CriterionId))
            .ToHashSet(StringComparer.Ordinal);
        var blocking = counted.Count(f => f.Disposition == FindingDisposition.Blocking && !IsFactPoint(f)
            && !(f.CriterionId is { } id && violated.Contains(id)));
        var facts = factsComparable ? counted.Where(IsFactPoint).Select(f => f.Fingerprint).Distinct(StringComparer.Ordinal).Count() : 0;
        return new Weighed((failedChecks + violated.Count) * UnmetWeight + blocking * BlockingWeight + facts * FactWeight,
            facts, violated, failedChecks);
    }

    private static (int Before, int After)? LostWords(RecheckInput input, List<ReviewFinding> earlier,
        Dictionary<string, FindingStatus> status)
    {
        if (input.PlannedLength == PlanLengths.Shorter)
            return null;
        var before = DraftCheckEvaluator.CountWords(input.BaseText);
        var after = DraftCheckEvaluator.CountWords(input.NewText);
        var askedOut = SentencesAskedOut(input, earlier, status);
        if (before - after - askedOut.Sum(DraftCheckEvaluator.CountWords) < MinLostWords)
            return null;

        var unit = input.Length is { } asked && DraftCheckEvaluator.AcceptedBounds(asked).High is not null
            ? asked.Unit
            : LengthUnit.Words;
        Func<string, int> measure = unit == LengthUnit.Characters ? DraftCheckEvaluator.CountCharacters : DraftCheckEvaluator.CountWords;
        double reference = measure(input.BaseText);
        if (input.Length is { } length && DraftCheckEvaluator.AcceptedBounds(length).High is { } high)
            reference = Math.Min(reference, high);
        var kept = measure(input.NewText) + askedOut.Sum(measure);

        return kept < reference * MinKeptShare ? (before, after) : null;
    }

    private static List<string> SentencesAskedOut(RecheckInput input, List<ReviewFinding> earlier, Dictionary<string, FindingStatus> status)
    {
        var spans = new List<(int Start, int End)>();
        var breaks = SentenceBreak().Matches(input.BaseText);
        foreach (var finding in earlier.Where(f => f.SentToWriter && (IsFactPoint(f) || IsViolation(f))
            && !string.IsNullOrWhiteSpace(f.Excerpt) && status.GetValueOrDefault(f.Id) == FindingStatus.Resolved))
        {
            foreach (var (start, end) in QuoteMatcher.Find(input.BaseText, finding.Excerpt).Ranges)
            {
                var from = breaks.LastOrDefault(b => b.Index + b.Length <= start) is { } opening ? opening.Index + opening.Length : 0;
                var to = breaks.FirstOrDefault(b => b.Index >= end - 1) is { } closing ? closing.Index : input.BaseText.Length;
                spans.Add((from, to));
            }
        }

        var sentences = new List<string>();
        var covered = 0;
        foreach (var (from, to) in spans.OrderBy(s => s.Start))
        {
            var start = Math.Max(from, covered);
            if (to <= start)
                continue;
            covered = to;
            var sentence = input.BaseText[start..to].Trim();
            if (sentence.Length > 0 && !input.NewText.Contains(sentence, StringComparison.Ordinal))
                sentences.Add(sentence);
        }
        return sentences;
    }

    private static bool IsFactPoint(ReviewFinding finding) =>
        finding.Source == FindingSource.Facts && finding.Code is FactFindingMetadata.UnsupportedCode
            or FactFindingMetadata.InstructionCode or FactFindingMetadata.SupersededCode;
}
