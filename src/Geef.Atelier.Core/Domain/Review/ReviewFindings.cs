using System.Text.RegularExpressions;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Core.Domain.Review;

/// <summary>
/// One finding of a reviewer. The rules return findings with the id <see cref="UnassignedId"/>; the ledger of the run gives each its
/// id (<c>F1…</c>) when it is recorded. <see cref="Round"/> is the iteration that raised it, <see cref="Code"/> the check code, fact
/// code or reviewer code of the finding. <see cref="Excerpt"/> is a passage of the text; <see cref="Excerpt2"/> is the second passage
/// of a contradiction, or for a fact finding the instruction or the replacing passage of the material.
/// </summary>
public sealed record ReviewFinding(string Id, int Round, FindingSource Source, string Code, string? CriterionId,
    string? Excerpt, string? Excerpt2, string? Missing, string Problem, string? Suggestion, FindingImpact Impact,
    FindingDisposition Disposition, string Fingerprint, bool CheckPoint = false, bool SentToWriter = false)
{
    /// <summary>Id of a finding that the ledger has not recorded yet.</summary>
    public const string UnassignedId = "";
}

/// <summary>Codes of the findings of the requirements and the reader review.</summary>
public static class ReviewFindingCodes
{
    /// <summary>A criterion is not met.</summary>
    public const string Violated = "requirement.violated";

    /// <summary>The text does not let the reviewer decide about a criterion asked for.</summary>
    public const string Unclear = "requirement.unclear";

    /// <summary>An important point of the material is missing.</summary>
    public const string Coverage = "requirement.coverage";

    /// <summary>Prefix of the codes of the reader review, followed by its kind.</summary>
    public const string ReaderPrefix = "reader.";

    /// <summary>Code of two passages of the text that cannot both be true.</summary>
    public const string Contradiction = ReaderPrefix + "contradiction";
}

/// <summary>
/// Verdict about one criterion on one version; <see cref="Verdict"/> is one of <see cref="CriterionVerdictValues"/>,
/// <see cref="EvidenceExcerpt"/> the passage of the text that was found for it, if any. <see cref="UnprovenViolation"/> is set on a
/// verdict <c>not_judged</c> of a reviewer that reported a violation without anything that can be found in the text and without
/// naming what is missing: nothing is claimed to the person, but a revision that gets it is not taken to still meet the criterion.
/// </summary>
public sealed record CriterionVerdict(string CriterionId, string Verdict, string? EvidenceExcerpt, bool UnprovenViolation = false);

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
public static partial class FindingAcceptance
{
    /// <summary>Most problems of the reader review that are kept.</summary>
    public const int MaxReaderFindings = 5;

    /// <summary>Most broken instructions outside the rubric that are kept.</summary>
    public const int MaxExtra = 3;

    /// <summary>Most missing points of the material that are kept.</summary>
    public const int MaxCoverage = 3;

    /// <summary>Most entries of one list of an answer whose quotes are looked up; the rest counts as over the cap.</summary>
    public const int MaxLookedUp = 30;

    private const int MaxTextChars = 600;

    private static readonly HashSet<string> ReaderKinds = new(StringComparer.Ordinal)
    {
        "contradiction", "gap", "unclear", "unconvincing", "structure", "tone", "redundant",
    };

    [GeneratedRegex(@"\b[CcFf]\s?(\d{1,3})\b", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    /// <summary>The checks without a model of a run with review rounds: the checks of the direct path plus the derived length.</summary>
    public static IReadOnlyList<DraftCheckResult> Checks(string text, OrderConstraints constraints, bool revision, DerivedLength? length)
    {
        var results = RunDraftChecks.Evaluate(text, constraints, revision);
        return length is null ? results : [.. results, DerivedLengthCheck(text ?? string.Empty, length)];
    }

    /// <summary>The findings from the results of the checks without a model.</summary>
    public static IReadOnlyList<ReviewFinding> FromChecks(IReadOnlyList<DraftCheckResult> results, int round) =>
        [.. CheckKeys.Of(results).Where(r => !r.Result.Passed).Select(r => FromCheck(r.Key, r.Result, round))];

    internal static ReviewFinding FromCheck(string key, DraftCheckResult result, int round) =>
        new(ReviewFinding.UnassignedId, round, FindingSource.Checks, result.Code, null,
            result.Code == DraftCheckCodes.Arithmetic ? result.Quote : null, null, null, result.Message, null, FindingImpact.High,
            result.Blocking ? FindingDisposition.Blocking : FindingDisposition.Hint, key);

    /// <summary>
    /// The findings from the open findings of the fact check in <paramref name="mode"/>; none in the modes the ledger ignores. A
    /// conflict between the files is not a problem of the text and never becomes a finding here. In the mode <c>report</c> a finding
    /// the fact filter would let block becomes a point the writer checks; the others stay plain hints.
    /// </summary>
    public static IReadOnlyList<ReviewFinding> FromFacts(IReadOnlyList<FactFinding> open, FactCheckMode mode, int round)
    {
        if (mode is not (FactCheckMode.On or FactCheckMode.Report))
            return [];

        var findings = new List<ReviewFinding>();
        foreach (var fact in open ?? [])
        {
            if (fact is null || fact.Kind == FactFindingKind.SourceConflict || string.IsNullOrWhiteSpace(fact.TextQuote))
                continue;
            var code = fact.Kind switch
            {
                FactFindingKind.Instruction => FactFindingMetadata.InstructionCode,
                FactFindingKind.Superseded => FactFindingMetadata.SupersededCode,
                _ => FactFindingMetadata.UnsupportedCode,
            };
            var second = fact.Kind switch
            {
                FactFindingKind.Instruction => fact.InstructionQuote,
                FactFindingKind.Superseded when fact.MaterialFrom != MaterialPart.LookedUp => fact.MaterialQuote,
                _ => null,
            };
            var blocking = mode == FactCheckMode.On && fact.Blocking;
            var checkPoint = mode == FactCheckMode.Report && fact.Blocking;
            findings.Add(new ReviewFinding(ReviewFinding.UnassignedId, round, FindingSource.Facts, code, null, fact.TextQuote, second,
                null, fact.WhatIsWrong, null, fact.Blocking ? FindingImpact.High : FindingImpact.Medium,
                blocking ? FindingDisposition.Blocking : FindingDisposition.Hint,
                CheckKeys.Fingerprint(FindingSource.Facts, code, fact.TextQuote), checkPoint));
        }
        return findings;
    }

    /// <summary>
    /// The findings and verdicts from the answer of the requirements review about <paramref name="text"/>.
    /// <paramref name="checkedLength"/> is the length code checks (a rule of the request or the derived band); an <c>extra</c> entry
    /// that only repeats it is left out, because code alone judges it.
    /// </summary>
    public static RequirementsOutcome FromRequirements(RequirementsAnswer answer, ReviewRubric rubric, string text,
        FactMaterial material, bool filesIncluded, int round, LengthConstraint? checkedLength = null)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(rubric);
        ArgumentNullException.ThrowIfNull(material);

        var tally = new Tally();
        var findings = new List<ReviewFinding>();
        var verdicts = new List<CriterionVerdict>();
        var proposed = VerdictsById(answer.Verdicts ?? [], rubric, tally);

        foreach (var criterion in rubric.Criteria)
        {
            verdicts.Add(proposed.TryGetValue(criterion.Id, out var verdict)
                ? Judge(criterion, verdict, text, filesIncluded, round, findings, tally)
                : new CriterionVerdict(criterion.Id, CriterionVerdictValues.NotJudged, null));
        }

        var extended = AddExtra(LookedUp(answer.Extra, tally), rubric, text, material, filesIncluded, round,
            checkedLength ?? rubric.Length?.Band, findings, verdicts, tally);
        AddCoverage(LookedUp(answer.Coverage, tally), material, round, findings, tally);

        return new RequirementsOutcome(extended, findings, verdicts, EarlierStates(answer.Earlier, text, tally), tally.ToCounters());
    }

    /// <summary>The findings from the answer of the reader review about <paramref name="text"/>.</summary>
    public static ReaderOutcome FromReader(ReaderAnswer answer, ReviewRubric rubric, string text, int round)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(rubric);

        var tally = new Tally();
        var findings = new List<ReviewFinding>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var kept = 0;

        foreach (var item in LookedUp(answer.Findings, tally))
        {
            var problem = Short(item?.Problem);
            if (item is null || problem.Length == 0)
            {
                tally.Dropped++;
                continue;
            }

            var kind = item.Kind?.Trim().ToLowerInvariant() ?? string.Empty;
            if (!ReaderKinds.Contains(kind))
                kind = "unclear";
            var code = ReviewFindingCodes.ReaderPrefix + kind;
            var criterion = MatchCriterion(item.Criterion, rubric);
            var hit = QuoteMatcher.Locate(text, item.TextQuote);
            var second = QuoteMatcher.Locate(text, item.TextQuote2);
            var impact = kind == "contradiction" || criterion is not null ? FindingImpact.High : Impact(item.Impact);
            var fingerprint = CheckKeys.Fingerprint(FindingSource.Reader, code, hit.Excerpt ?? item.TextQuote);
            if (!seen.Add(fingerprint))
            {
                tally.Dropped++;
                continue;
            }

            if (!hit.Found)
                tally.Unverified++;
            else if (kept >= MaxReaderFindings)
            {
                tally.OverCap++;
                continue;
            }
            else
                kept++;

            var suggestion = Short(item.Suggestion);
            findings.Add(new ReviewFinding(ReviewFinding.UnassignedId, round, FindingSource.Reader, code, criterion,
                hit.Excerpt, second.Excerpt, null, problem, suggestion.Length == 0 ? null : suggestion, impact,
                hit.Found ? FindingDisposition.Hint : FindingDisposition.Unverified, fingerprint));
        }

        var wouldAct = answer.WouldAct?.Trim().ToLowerInvariant();
        return new ReaderOutcome(findings, EarlierStates(answer.Earlier, text, tally), tally.ToCounters(),
            wouldAct is "yes" or "partly" or "no" ? wouldAct : "partly", Short(answer.FirstReaction));
    }

    private static DraftCheckResult DerivedLengthCheck(string text, DerivedLength length)
    {
        var words = length.Band.Unit == LengthUnit.Words;
        var actual = words ? DraftCheckEvaluator.CountWords(text) : DraftCheckEvaluator.CountCharacters(text);
        var (low, high) = DraftCheckEvaluator.AcceptedBounds(length.Band);
        var passed = (low is null || actual >= low) && (high is null || actual <= high);
        var unit = words ? "words" : "characters";
        var message = $"The text has {actual.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} {unit}. The request says \"{length.Quote}\", {length.Describe()}.";
        if (!passed)
            message += high is not null && actual > high
                ? " Shorten it without dropping anything the request requires."
                : " Extend it with content the request and the files give, without adding other facts.";
        return new DraftCheckResult(DraftCheckCodes.DerivedLength, passed, false, message, length.Quote);
    }

    private static IReadOnlyList<T> LookedUp<T>(IReadOnlyList<T>? entries, Tally tally)
    {
        if (entries is null)
            return [];
        if (entries.Count <= MaxLookedUp)
            return entries;
        tally.OverCap += entries.Count - MaxLookedUp;
        return [.. entries.Take(MaxLookedUp)];
    }

    private static Dictionary<string, ProposedVerdict> VerdictsById(IReadOnlyList<ProposedVerdict> proposed, ReviewRubric rubric, Tally tally)
    {
        var byId = new Dictionary<string, ProposedVerdict>(StringComparer.Ordinal);
        foreach (var verdict in proposed)
        {
            if (verdict is null || MatchCriterion(verdict.Criterion, rubric) is not { } id)
            {
                tally.Dropped++;
                continue;
            }
            if (!byId.TryGetValue(id, out var existing))
            {
                byId[id] = verdict;
                continue;
            }
            tally.Dropped++;
            if (Severity(verdict.Verdict) > Severity(existing.Verdict))
                byId[id] = verdict;
        }
        return byId;
    }

    private static int Severity(string? verdict) => verdict?.Trim().ToLowerInvariant() switch
    {
        CriterionVerdictValues.Violated => 3,
        CriterionVerdictValues.Unclear => 2,
        CriterionVerdictValues.Met => 1,
        _ => 0,
    };

    private static CriterionVerdict Judge(ReviewCriterion criterion, ProposedVerdict proposed, string text, bool filesIncluded, int round,
        List<ReviewFinding> findings, Tally tally)
    {
        var notJudged = new CriterionVerdict(criterion.Id, CriterionVerdictValues.NotJudged, null);
        var why = Short(proposed.Why);
        var problem = why.Length > 0 ? why : criterion.Requirement;

        switch (proposed.Verdict?.Trim().ToLowerInvariant())
        {
            case CriterionVerdictValues.Met:
            {
                var evidence = QuoteMatcher.LocateEvidence(text, proposed.EvidenceQuote);
                if (evidence.Found || criterion.Forbids)
                    return new CriterionVerdict(criterion.Id, CriterionVerdictValues.Met, evidence.Excerpt);
                if (!string.IsNullOrWhiteSpace(proposed.EvidenceQuote))
                    tally.Unverified++;
                return notJudged;
            }
            case CriterionVerdictValues.Violated:
            {
                var hit = QuoteMatcher.Locate(text, proposed.TextQuote);
                var missing = Short(proposed.Missing);
                if (!hit.Found && missing.Length == 0)
                {
                    tally.Unverified++;
                    findings.Add(Requirement(round, ReviewFindingCodes.Violated, criterion.Id, null, null, problem,
                        FindingImpact.Medium, FindingDisposition.Unverified));
                    return notJudged with { UnprovenViolation = true };
                }
                var blocking = criterion.Kind == CriterionKind.Explicit && (hit.Found || filesIncluded);
                findings.Add(Requirement(round, ReviewFindingCodes.Violated, criterion.Id, hit.Excerpt,
                    missing.Length == 0 ? null : missing, problem, blocking ? FindingImpact.High : FindingImpact.Medium,
                    blocking ? FindingDisposition.Blocking : FindingDisposition.Hint));
                return new CriterionVerdict(criterion.Id, CriterionVerdictValues.Violated, null);
            }
            case CriterionVerdictValues.Unclear:
            {
                var evidence = QuoteMatcher.Locate(text, proposed.TextQuote ?? proposed.EvidenceQuote);
                if (criterion.Kind == CriterionKind.Explicit)
                {
                    findings.Add(Requirement(round, ReviewFindingCodes.Unclear, criterion.Id, evidence.Excerpt, null, problem,
                        FindingImpact.Medium, FindingDisposition.Hint));
                }
                return new CriterionVerdict(criterion.Id, CriterionVerdictValues.Unclear, evidence.Excerpt);
            }
            default:
                tally.Dropped++;
                return notJudged;
        }
    }

    private static ReviewFinding Requirement(int round, string code, string? criterionId, string? excerpt, string? missing,
        string problem, FindingImpact impact, FindingDisposition disposition, string? passage = null) =>
        new(ReviewFinding.UnassignedId, round, FindingSource.Requirements, code, criterionId, excerpt, null, missing, problem, null,
            impact, disposition,
            criterionId is not null ? $"requirements:{criterionId}" : CheckKeys.Fingerprint(FindingSource.Requirements, code, passage ?? excerpt ?? missing));

    private static ReviewRubric AddExtra(IReadOnlyList<ProposedExtraRequirement> extra, ReviewRubric rubric, string text,
        FactMaterial material, bool filesIncluded, int round, LengthConstraint? checkedLength, List<ReviewFinding> findings,
        List<CriterionVerdict> verdicts, Tally tally)
    {
        if (extra.Count == 0)
            return rubric;

        var criteria = rubric.Criteria.ToList();
        var next = criteria.Select(c => int.TryParse(c.Id.AsSpan(Math.Min(1, c.Id.Length)), out var n) ? n : 0).DefaultIfEmpty(0).Max();
        var request = material.Parts()
            .Where(p => p.Part is MaterialPart.Request or MaterialPart.PersonAnswers or MaterialPart.Profile)
            .Select(p => p.Text)
            .ToList();
        var added = 0;

        foreach (var item in extra)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.RequirementQuote))
            {
                tally.Dropped++;
                continue;
            }

            var words = FactChange.WithoutMarks(item.RequirementQuote);
            var quote = request.Select(source => QuoteMatcher.Locate(source, words)).FirstOrDefault(h => h.Found)?.Excerpt;
            var hit = QuoteMatcher.Locate(text, item.TextQuote);
            var missing = Short(item.Missing);
            var why = Short(item.Why);
            if (quote is null || !hit.Found && missing.Length == 0)
            {
                tally.Unverified++;
                findings.Add(Requirement(round, ReviewFindingCodes.Violated, null, hit.Excerpt, missing.Length == 0 ? null : missing,
                    why.Length > 0 ? why : Short(item.RequirementQuote), FindingImpact.Medium, FindingDisposition.Unverified,
                    item.RequirementQuote));
                continue;
            }

            if (criteria.Any(c => c.Quote is not null && Same(c.Quote, quote))
                || checkedLength is not null && LengthStatements.IsOnlyThisLength(quote, checkedLength))
            {
                tally.Dropped++;
                continue;
            }
            if (added >= MaxExtra)
            {
                tally.OverCap++;
                continue;
            }

            added++;
            var id = $"C{++next}";
            criteria.Add(new ReviewCriterion(id, CriterionKind.Explicit, quote, quote, CriterionSources.Reviewer,
                Forbids: hit.Found && RubricRules.SoundsForbidding(quote)));
            var blocking = hit.Found || filesIncluded;
            findings.Add(Requirement(round, ReviewFindingCodes.Violated, id, hit.Excerpt, missing.Length == 0 ? null : missing,
                why.Length > 0 ? why : quote, blocking ? FindingImpact.High : FindingImpact.Medium,
                blocking ? FindingDisposition.Blocking : FindingDisposition.Hint));
            verdicts.Add(new CriterionVerdict(id, CriterionVerdictValues.Violated, null));
        }

        return rubric with { Criteria = criteria };
    }

    private static bool Same(string left, string right) =>
        string.Equals(QuoteVerifier.Normalize(left).Trim().TrimEnd('.', '!', '?'),
            QuoteVerifier.Normalize(right).Trim().TrimEnd('.', '!', '?'), StringComparison.OrdinalIgnoreCase);

    private static void AddCoverage(IReadOnlyList<ProposedCoverageGap> coverage, FactMaterial material, int round,
        List<ReviewFinding> findings, Tally tally)
    {
        if (coverage.Count == 0)
            return;

        var sources = RubricRules.PersonSources(material).ToList();
        var kept = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in coverage)
        {
            var problem = Short(item?.Problem);
            if (item is null || problem.Length == 0 || string.IsNullOrWhiteSpace(item.MaterialQuote))
            {
                tally.Dropped++;
                continue;
            }

            var quote = sources.Select(source => QuoteMatcher.Locate(source, item.MaterialQuote)).FirstOrDefault(h => h.Found)?.Excerpt;
            var passage = quote ?? item.MaterialQuote;
            var fingerprint = CheckKeys.Fingerprint(FindingSource.Requirements, ReviewFindingCodes.Coverage, passage);
            if (!seen.Add(fingerprint))
            {
                tally.Dropped++;
                continue;
            }
            if (quote is null)
                tally.Unverified++;
            else if (kept >= MaxCoverage)
            {
                tally.OverCap++;
                continue;
            }
            else
                kept++;

            findings.Add(Requirement(round, ReviewFindingCodes.Coverage, null, null,
                quote is null ? null : $"\"{Short(quote)}\"", problem, FindingImpact.Medium,
                quote is null ? FindingDisposition.Unverified : FindingDisposition.Hint, passage));
        }
    }

    private static Dictionary<string, FindingStatus> EarlierStates(IReadOnlyList<ProposedEarlierStatus>? earlier, string text, Tally tally)
    {
        var states = new Dictionary<string, FindingStatus>(StringComparer.Ordinal);
        foreach (var entry in (earlier ?? []).Take(MaxLookedUp * 4))
        {
            var match = entry?.Id is { } raw ? IdPattern().Match(raw) : Match.Empty;
            if (entry is null || !match.Success || char.ToUpperInvariant(match.Value[0]) != 'F')
            {
                tally.Dropped++;
                continue;
            }

            var id = $"F{match.Groups[1].Value}";
            var status = entry.Status?.Trim().ToLowerInvariant() switch
            {
                "resolved" => FindingStatus.Resolved,
                "still_there" when QuoteMatcher.Locate(text, entry.TextQuote).Found || !string.IsNullOrWhiteSpace(entry.Missing) =>
                    FindingStatus.StillThere,
                _ => (FindingStatus?)null,
            };
            if (status is null)
            {
                tally.Dropped++;
                if (states.GetValueOrDefault(id) == FindingStatus.Resolved)
                    states.Remove(id);
                continue;
            }
            if (!states.TryGetValue(id, out var existing) || existing == FindingStatus.Resolved)
                states[id] = status.Value;
        }
        return states;
    }

    private static string? MatchCriterion(string? value, ReviewRubric rubric)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var match = IdPattern().Match(value);
        if (!match.Success)
            return null;
        var id = $"C{match.Groups[1].Value}";
        return rubric.Criteria.Any(c => c.Id == id) && char.ToUpperInvariant(match.Value[0]) == 'C' ? id : null;
    }

    private static FindingImpact Impact(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "high" => FindingImpact.High,
        "low" => FindingImpact.Low,
        _ => FindingImpact.Medium,
    };

    private static string Short(string? value)
    {
        var line = string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= MaxTextChars ? line : line[..(MaxTextChars - 1)].TrimEnd() + "…";
    }

    private sealed class Tally
    {
        public int Unverified { get; set; }

        public int OverCap { get; set; }

        public int Dropped { get; set; }

        public FindingCounters ToCounters() => new(Unverified, OverCap, Dropped);
    }
}
