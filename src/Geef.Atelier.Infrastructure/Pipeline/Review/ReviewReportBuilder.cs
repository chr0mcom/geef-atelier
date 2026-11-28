using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>
/// Builds <see cref="RunReportReview"/> from the ledger of a finished run. Nothing is claimed beyond what was checked: a rejected
/// version never makes a point look resolved, and after a changed style edit a point counts as met by the delivered text only while
/// the passage that showed it still stands there. Quotes are cut to <see cref="MaxQuoteChars"/>; suggestion lists are cut and the
/// rest counted.
/// </summary>
internal sealed class ReviewReportBuilder(ReviewLedger ledger, CrewSnapshot snapshot)
{
    /// <summary>Longest quote of the report.</summary>
    public const int MaxQuoteChars = 300;

    /// <summary>Most entries of a list of the report.</summary>
    public const int MaxListEntries = 20;

    /// <summary>Most points raised but not resolved that are listed.</summary>
    public const int MaxNotResolved = 5;

    /// <summary>Problem of a point asked for that no reviewer judged; <c>{0}</c> is the point.</summary>
    public const string NotJudgedFormat = "This point could not be judged: {0}";

    /// <summary>State of a reviewer that answered.</summary>
    public const string Answered = "answered";

    /// <summary>State of a reviewer that failed.</summary>
    public const string Failed = "failed";

    /// <summary>State of a reviewer that had nothing to check.</summary>
    public const string NotApplicable = "not_applicable";

    /// <summary>
    /// The review part of the report for the delivered text <paramref name="delivered"/>. <paramref name="changedText"/> is the text a
    /// run that changes an earlier version was asked to change, <c>null</c> otherwise.
    /// </summary>
    public RunReportReview Build(string delivered, string? changedText)
    {
        var champion = ledger.Champion;
        var checkedText = champion?.Text ?? delivered;
        var verdicts = champion is null ? [] : ledger.VerdictsFor(champion.Iteration);
        var style = Style(delivered, checkedText, champion, changedText);

        var lineage = ledger.Lineage;
        var resolved = ledger.Rounds
            .Where(r => lineage.Contains(r.Iteration))
            .SelectMany(r => r.Recheck?.Status.Where(s => s.Value == FindingStatus.Resolved).Select(s => s.Key) ?? [])
            .ToHashSet(StringComparer.Ordinal);
        var sent = ledger.Findings.Where(f => f.SentToWriter).Select(f => f.Fingerprint).ToHashSet(StringComparer.Ordinal);
        var notFollowed = NotFollowed(resolved, sent);
        var open = champion is null ? [] : Open(champion.Iteration, verdicts);
        var notResolved = NotResolved(delivered, resolved, notFollowed.Fingerprints, open);

        return new RunReportReview(
            Rubric(verdicts, delivered, checkedText, changedText),
            [.. ledger.Rounds.Select(Round)],
            ledger.VersionsWritten,
            champion?.Version ?? 0,
            ledger.Stop ?? ReviewStopReason.Clean,
            ReviewRoundsPolicy.FullyChecked(ledger),
            open,
            [.. notResolved.Take(MaxNotResolved)],
            [.. notFollowed.Entries.Take(MaxListEntries)],
            style,
            ledger.ModelCalls,
            ledger.InputChars,
            ledger.PromptVersions,
            NotResolvedMore: Math.Max(0, notResolved.Count - MaxNotResolved),
            NotFollowedMore: Math.Max(0, notFollowed.Entries.Count - MaxListEntries));
    }

    /// <summary>
    /// The review part of a run that only caught up the style edit: the checks of <paramref name="earlier"/>, marked with the version
    /// that was checked, and this run's style edit. After a changed edit a point the checked text met counts as met by the checked
    /// text, because the passages that showed it are not stored.
    /// </summary>
    public RunReportReview CaughtUp(RunReportReview earlier, string delivered, string? changedText)
    {
        var champion = ledger.Champion;
        var checkedText = champion?.Text ?? delivered;
        var edited = !string.Equals(delivered, checkedText, StringComparison.Ordinal);
        var style = Style(delivered, checkedText, champion, changedText);
        var rubric = earlier.Rubric is { } was && edited
            ? was with
            {
                Criteria = [.. was.Criteria.Select(c => c.Verdict == CriterionVerdictValues.Met
                    ? c with { Verdict = KeepRestVerdict(c.Requirement, c.Quote, style.RewordedOutsideChange, changedText is not null) ?? CriterionVerdictValues.MetBeforeEdit }
                    : c)],
            }
            : earlier.Rubric;

        return earlier with
        {
            Rubric = rubric,
            Style = style,
            ModelCalls = ledger.ModelCalls,
            InputChars = ledger.InputChars,
            PromptVersions = earlier.PromptVersions.Concat(ledger.PromptVersions)
                .GroupBy(p => p.Key, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Last().Value, StringComparer.Ordinal),
            CheckedInVersion = earlier.CheckedInVersion ?? ledger.Predecessor?.Version,
        };
    }

    private ReportRubric? Rubric(IReadOnlyList<CriterionVerdict> verdicts, string delivered, string checkedText, string? changedText)
    {
        if (ledger.Rubric is not { } rubric)
            return null;
        var edited = !string.Equals(delivered, checkedText, StringComparison.Ordinal);
        var after = edited ? DeliveredFacts.VerdictsAfterEdit(verdicts, delivered) : verdicts;
        var reworded = edited && changedText is not null ? DeliveredFacts.RewordedOutsideChange(changedText, checkedText, delivered) : 0;
        var openlyBroken = (ledger.Champion is { } best ? ledger.OpenFindings(best.Iteration) : [])
            .Where(f => f.Disposition == FindingDisposition.Blocking && f.CriterionId is not null)
            .Select(f => f.CriterionId!)
            .ToHashSet(StringComparer.Ordinal);

        var criteria = rubric.Criteria.Select(c =>
        {
            var before = verdicts.FirstOrDefault(v => v.CriterionId == c.Id)?.Verdict ?? CriterionVerdictValues.NotJudged;
            var verdict = after.FirstOrDefault(v => v.CriterionId == c.Id)?.Verdict ?? before;
            if (edited && before == CriterionVerdictValues.Met
                && KeepRestVerdict(c.Requirement, c.Quote, reworded, changedText is not null) is { } keepRest)
                verdict = keepRest;
            if (openlyBroken.Contains(c.Id))
                verdict = CriterionVerdictValues.Violated;
            return new ReportCriterion(c.Id, c.Kind, c.Requirement, Cut(c.Quote), c.Downgraded, verdict);
        }).ToList();

        return new ReportRubric(rubric.TextType, rubric.Reader, rubric.Purpose, rubric.Origin, criteria, rubric.Risks, rubric.Advice,
            rubric.Length?.Describe(), rubric.Dropped, rubric.LektoratTextsorte, rubric.StructureFixed, rubric.Length);
    }

    private static string? KeepRestVerdict(string requirement, string? quote, int reworded, bool change) =>
        change && quote is null && requirement == RubricRules.KeepRestRequirement
            ? reworded == 0 ? CriterionVerdictValues.Met : CriterionVerdictValues.MetBeforeEdit
            : null;

    private ReportRound Round(ReviewRoundRecord round)
    {
        var findings = round.Reviews.SelectMany(r => r.Findings).ToList();
        var states = round.Recheck?.Status.Values.ToList() ?? [];
        var reasons = round.Recheck?.Reasons.ToList() ?? [];
        IReadOnlyList<ReportReviewer> reviewers = [.. round.Reviews.Select(r =>
            new ReportReviewer(DisplayName(r.Reviewer), StateName(r.State), r.Model))];

        if (round.Kind == RoundKind.StylePass && ledger.StyleRoundFor(round.Iteration) is { } style)
        {
            reviewers =
            [
                new ReportReviewer(DisplayName(SystemCrew.StyleGuardName),
                    style.Guard is null ? NotApplicable : Answered, null),
                new ReportReviewer(DisplayName(SystemCrew.FidelityReviewName),
                    style.Fidelity is null ? NotApplicable : style.Fidelity.Failed ? Failed : Answered, style.Fidelity?.Model),
            ];
            if (style.Settlement?.Decision is { Reason: { } reason })
                reasons.Add(reason);
        }

        return new ReportRound(
            round.Iteration,
            round.Version,
            round.Kind,
            reviewers,
            findings.Count(f => f.Disposition == FindingDisposition.Blocking),
            findings.Count(f => f.Disposition == FindingDisposition.Hint),
            findings.Count(f => f.Disposition == FindingDisposition.Unverified),
            round.DecisionCode,
            reasons,
            [.. (round.Plan?.Changes ?? []).Select(c => c.ForThePerson).Take(MaxListEntries)],
            states.Count(s => s == FindingStatus.Resolved),
            states.Count(s => s == FindingStatus.StillThere),
            states.Count(s => s == FindingStatus.Unknown),
            round.Recheck?.AgainstNew.Count ?? 0,
            round.RevisionFailed,
            EditorNote(round.Iteration));
    }

    private string? EditorNote(int iteration) =>
        ledger.PlanFor(iteration) is { Fallback: false, Repair: false } plan && !string.IsNullOrWhiteSpace(plan.Diagnosis)
            ? Cut(plan.Diagnosis)
            : null;

    private string DisplayName(string reviewer) =>
        snapshot.Reviewers.FirstOrDefault(p => string.Equals(p.Name, reviewer, StringComparison.Ordinal))?.DisplayName ?? reviewer;

    private static string StateName(ReviewerState state) => state switch
    {
        ReviewerState.Answered => Answered,
        ReviewerState.Failed => Failed,
        _ => NotApplicable,
    };

    private List<ReportPoint> Open(int champion, IReadOnlyList<CriterionVerdict> verdicts)
    {
        var points = ledger.OpenFindings(champion)
            .Where(f => f.Disposition == FindingDisposition.Blocking)
            .Select(Point)
            .ToList();
        var rubric = ledger.Rubric;
        foreach (var criterion in rubric?.Criteria.Where(c => c.Kind == CriterionKind.Explicit) ?? [])
        {
            var verdict = verdicts.FirstOrDefault(v => v.CriterionId == criterion.Id)?.Verdict ?? CriterionVerdictValues.NotJudged;
            if (verdict == CriterionVerdictValues.NotJudged)
            {
                points.Add(new ReportPoint(FindingSource.Requirements, criterion.Id,
                    string.Format(System.Globalization.CultureInfo.InvariantCulture, NotJudgedFormat, criterion.Requirement), null, null,
                    FindingImpact.High));
            }
        }
        return points;
    }

    private List<ReportPoint> NotResolved(string delivered, HashSet<string> resolved, HashSet<string> notFollowed,
        IReadOnlyList<ReportPoint> open)
    {
        var openProblems = open.Select(p => p.Problem).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. ledger.Findings
                .Where(f => f.Disposition == FindingDisposition.Hint && f.Source is FindingSource.Requirements or FindingSource.Reader
                    && !resolved.Contains(f.Id) && !notFollowed.Contains(f.Fingerprint) && !openProblems.Contains(f.Problem)
                    && !string.IsNullOrWhiteSpace(f.Excerpt) && QuoteMatcher.Locate(delivered, f.Excerpt) is { Found: true, Exact: true })
                .GroupBy(f => f.Fingerprint, StringComparer.Ordinal)
                .Select(g => g.Last())
                .OrderByDescending(f => f.Impact)
                .Select(Point),
        ];
    }

    private (List<ReportNotFollowed> Entries, HashSet<string> Fingerprints) NotFollowed(HashSet<string> resolved, HashSet<string> sent)
    {
        var findings = ledger.Findings.ToDictionary(f => f.Id, StringComparer.Ordinal);
        var entries = new Dictionary<string, (ReportNotFollowed Entry, FindingImpact Impact)>(StringComparer.Ordinal);
        foreach (var plan in ledger.Rounds.Select(r => ledger.PlanFor(r.Iteration)).OfType<RevisionPlan>())
        {
            foreach (var discard in plan.Discarded)
            {
                if (!findings.TryGetValue(discard.FindingId, out var finding) || finding.Disposition != FindingDisposition.Hint
                    || resolved.Contains(finding.Id) || sent.Contains(finding.Fingerprint))
                    continue;
                var reason = plan.IsEmpty && discard.ReasonKind == PlanDiscardReasons.NotAddressed && finding.Impact == FindingImpact.High
                             && !string.IsNullOrWhiteSpace(plan.Diagnosis)
                    ? new ReportNotFollowed(Cut(finding.Problem)!, PlanDiscardReasons.NotWorthAChange, Cut(plan.Diagnosis)!)
                    : new ReportNotFollowed(Cut(finding.Problem)!, discard.ReasonKind, Cut(discard.Reason) ?? string.Empty);
                entries[finding.Fingerprint] = (reason, finding.Impact);
            }
        }

        return ([.. entries.Values.OrderByDescending(e => e.Impact).Select(e => e.Entry)], [.. entries.Keys]);
    }

    private ReportStyle Style(string delivered, string checkedText, ReviewRoundRecord? champion, string? changedText)
    {
        var rounds = ledger.StyleRounds;
        var last = rounds.Count == 0 ? null : rounds[^1];
        var decision = ledger.Delivered;
        var state = decision?.StyleState ?? StylePassState.NotApplied;
        var used = state is StylePassState.Applied or StylePassState.PartlyApplied;

        var violations = rounds
            .SelectMany(r => (r.Guard?.Violations ?? []).Concat(r.Fidelity?.Violations ?? [])
                .Concat(r.Settlement?.WholeViolations ?? []).Distinct()
                .Select(v => new ReportStyleViolation(v.Category, Cut(v.Original), Cut(v.Found), r.Attempt.Number)))
            .Distinct()
            .Take(MaxListEntries)
            .ToList();
        var removed = used
            ? (last?.Fidelity?.Disclosed ?? []).Where(d => !QuoteMatcher.Locate(delivered, d).Found).Select(d => Cut(d)!).Take(MaxListEntries).ToList()
            : [];
        var facts = used ? FactPassages(checkedText).Where(q => !QuoteMatcher.Locate(delivered, q).Found).Select(q => Cut(q)!)
            .Distinct(StringComparer.Ordinal).Take(MaxListEntries).ToList() : [];
        var notes = used && champion?.Notes is { } written
            ? DeliveredFacts.NotesReferringToRemovedText(written.Notes, checkedText, delivered).Select(n => Cut(n)!).Take(MaxListEntries).ToList()
            : [];
        var costs = rounds.Select(r => r.Attempt.CostUsd).Where(c => c is not null).ToList();

        return new ReportStyle(
            state,
            decision?.StyleReason ?? (state == StylePassState.NotApplied ? ledger.StyleUnavailable : null),
            last?.Attempt.Model ?? ModelMatrix.StyleEditorModel,
            last?.Attempt.Provider,
            costs.Count == 0 ? null : costs.Sum(c => c!.Value),
            rounds.Count,
            last?.Guard?.Sections.Count ?? 0,
            last?.Settlement?.Reverted.Count ?? 0,
            DraftCheckEvaluator.CountWords(checkedText),
            DraftCheckEvaluator.CountWords(delivered),
            used ? StyleGuard.RemovedHeadings(checkedText, delivered) : 0,
            used && changedText is not null ? DeliveredFacts.RewordedOutsideChange(changedText, checkedText, delivered) : 0,
            Cut(last?.Attempt.Classification),
            [.. rounds.SelectMany(r => r.Attempt.AuflagenKinds).Distinct(StringComparer.Ordinal)],
            violations,
            removed,
            facts,
            notes,
            used ? last?.Fidelity?.Unverifiable ?? 0 : 0);
    }

    private IEnumerable<string> FactPassages(string checkedText)
    {
        var passages = ledger.ChampionFindings.Where(f => f.Source == FindingSource.Facts && f.Excerpt is not null).Select(f => f.Excerpt!);
        if (ledger.Predecessor is { RestyleOnly: true, Report.FactCheck: { } earlier })
        {
            passages = passages.Concat(earlier.Open
                .Where(f => f.Kind != FactFindingKind.SourceConflict && !string.IsNullOrWhiteSpace(f.TextQuote))
                .Select(f => f.TextQuote!));
        }
        return passages.Where(p => QuoteMatcher.Locate(checkedText, p) is { Found: true, Exact: true });
    }

    private static ReportPoint Point(ReviewFinding finding) =>
        new(finding.Source, finding.CriterionId, Cut(finding.Problem)!, Cut(finding.Excerpt), Cut(finding.Missing), finding.Impact);

    private static string? Cut(string? value) =>
        value is null || value.Length <= MaxQuoteChars ? value : value[..(MaxQuoteChars - 1)].TrimEnd() + "…";
}
