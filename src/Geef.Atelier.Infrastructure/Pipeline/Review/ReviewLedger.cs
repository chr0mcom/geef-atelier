using System.Globalization;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>
/// The state of one run with review rounds beyond a single iteration: rubric, versions, findings and their state per version,
/// verdicts, plans, rechecks, style rounds, the next step, what is delivered and the budgets. Created per run; thread-safe, because
/// the reviewers of a round record in parallel. Finding ids <c>F1…</c> are given here. The run clock starts when it is created.
/// <paramref name="styleReserve"/> gives the time kept free for the style edit from the length of the best version;
/// <c>null</c> uses <see cref="RoundPlanner.StyleReserve"/>.
/// </summary>
internal sealed class ReviewLedger(
    Guid runId,
    ReviewOptions review,
    StylePassOptions style,
    TimeProvider time,
    Func<int, TimeSpan>? styleReserve = null) : IStyleLedger, IRunBudget
{
    private readonly Lock _sync = new();
    private readonly long _started = time.GetTimestamp();
    private readonly SortedDictionary<int, Entry> _rounds = [];
    private readonly Dictionary<int, RevisionPlan> _plans = [];
    private readonly List<string> _findingOrder = [];
    private readonly Dictionary<string, ReviewFinding> _findings = new(StringComparer.Ordinal);
    private readonly HashSet<string> _sentFingerprints = new(StringComparer.Ordinal);
    private readonly HashSet<int> _champions = [];
    private readonly SortedDictionary<int, StyleRound> _styleRounds = [];
    private readonly Dictionary<string, string> _promptVersions = new(StringComparer.Ordinal);
    private ReviewRubric? _rubric;
    private ReviewPredecessor? _predecessor;
    private int _versions;
    private int? _champion;
    private int? _writingBase;
    private int _rejectionsInARow;
    private RoundDecision _last = RoundDecision.First;
    private RejectedRevision? _lastRejected;
    private RoundPlan? _next;
    private ReviewStopReason? _stop;
    private DeliveredText? _delivered;
    private string? _stopMessage;
    private int _nextFinding;
    private int _modelCalls;
    private int _styleCalls;
    private long _inputChars;
    private long? _styleStarted;
    private string? _styleUnavailable;
    private bool _revisionsEnded;

    /// <summary>Id of the run.</summary>
    public Guid RunId => runId;

    /// <inheritdoc/>
    public ReviewRubric? Rubric { get { lock (_sync) return _rubric; } }

    /// <summary>Sets or replaces the rubric (the strategy advisor sets it, the requirements review adds criteria).</summary>
    public void SetRubric(ReviewRubric rubric) 
    {
        ArgumentNullException.ThrowIfNull(rubric);
        lock (_sync)
            _rubric = rubric;
    }

    /// <inheritdoc/>
    public ReviewPredecessor? Predecessor { get { lock (_sync) return _predecessor; } }

    /// <summary>Sets the earlier version the run starts from; the execution step does it in the first iteration, before the reviewers run.</summary>
    public void SetPredecessor(ReviewPredecessor predecessor) 
    {
        lock (_sync)
            _predecessor = predecessor;
    }

    /// <summary>True when only the style edit is caught up (<see cref="ReviewPredecessor.RestyleOnly"/>).</summary>
    public bool RestyleOnly => Predecessor?.RestyleOnly ?? false;

    /// <summary>
    /// <c>null</c> when the run ends with the style edit, otherwise why it does not
    /// (<see cref="Core.Domain.Review.Style.StylePassReasons.SwitchedOff"/> or <c>NotConfigured</c>); read once at the start of the run.
    /// </summary>
    public string? StyleUnavailable { get { lock (_sync) return _styleUnavailable; } }

    /// <summary>Sets <see cref="StyleUnavailable"/>.</summary>
    public void SetStyleAvailability(string? reason)
    {
        lock (_sync)
            _styleUnavailable = reason;
    }

    /// <summary>
    /// Ends the revision loop for <paramref name="reason"/> because no further revision is planned (the editor found nothing to
    /// change): notes alone no longer lead to another round.
    /// </summary>
    public void EndRevisions(ReviewStopReason reason)
    {
        lock (_sync)
        {
            _revisionsEnded = true;
            _stop ??= reason;
        }
    }

    /// <summary>
    /// Marks <paramref name="iteration"/> as a round without a revision: its text is the base text, no writer was called and no
    /// version counts. It is closed like a round that left the text unchanged, without a recheck.
    /// </summary>
    public void MarkWithoutRevision(int iteration)
    {
        lock (_sync)
        {
            var entry = Required(iteration);
            entry.WithoutRevision = true;
            entry.Text = entry.BaseText ?? string.Empty;
        }
    }

    /// <summary>True when <paramref name="iteration"/> is a round without a revision (<see cref="MarkWithoutRevision"/>).</summary>
    public bool IsWithoutRevision(int iteration)
    {
        lock (_sync)
            return _rounds.TryGetValue(iteration, out var entry) && entry.WithoutRevision;
    }

    /// <summary>Every iteration begun so far, in order.</summary>
    public IReadOnlyList<ReviewRoundRecord> Rounds { get { lock (_sync) return _rounds.Values.Select(Snapshot).ToList(); } }

    /// <summary>The record of <paramref name="iteration"/>, or <c>null</c>.</summary>
    public ReviewRoundRecord? RoundFor(int iteration) 
    {
        lock (_sync)
            return _rounds.TryGetValue(iteration, out var entry) ? Snapshot(entry) : null;
    }

    /// <summary>
    /// Opens <paramref name="iteration"/> as a round of <paramref name="kind"/> that starts from <paramref name="baseText"/>
    /// (<c>null</c> for a first draft from scratch). Called by the execution step once the kind is final.
    /// </summary>
    public void BeginRound(int iteration, RoundKind kind, string? baseText) 
    {
        lock (_sync)
        {
            var from = kind == RoundKind.StylePass ? _champion : _writingBase;
            _rounds[iteration] = new Entry(iteration, kind, baseText)
            {
                Version = from is { } source ? _rounds[source].Version : 0,
                Text = baseText ?? string.Empty,
            };
        }
    }

    /// <summary>Records the written version of a draft, revision or repair round; it counts as a written version, also when unchanged.</summary>
    public void RecordVersion(int iteration, string text, WriterNotesSplit? notes) 
    {
        lock (_sync)
        {
            var entry = Required(iteration);
            if (!entry.Written)
                entry.Version = ++_versions;
            entry.Written = true;
            entry.Text = text;
            entry.Notes = notes;
        }
    }

    /// <summary>Records that the revision of <paramref name="iteration"/> could not be written; its text is the base text and no version counts.</summary>
    public void RecordRevisionFailed(int iteration) 
    {
        lock (_sync)
        {
            var entry = Required(iteration);
            entry.RevisionFailed = true;
            entry.Text = entry.BaseText ?? string.Empty;
        }
    }

    /// <summary>Written versions so far.</summary>
    public int VersionsWritten { get { lock (_sync) return _versions; } }

    /// <summary>
    /// Records the plan for <paramref name="iteration"/>, before its round is opened: the iteration advisor for a revision, the
    /// execution step for a repair.
    /// </summary>
    public void RecordPlan(int iteration, RevisionPlan plan) 
    {
        ArgumentNullException.ThrowIfNull(plan);
        lock (_sync)
            _plans[iteration] = plan;
    }

    /// <summary>The plan for <paramref name="iteration"/>, or <c>null</c>.</summary>
    public RevisionPlan? PlanFor(int iteration) 
    {
        lock (_sync)
            return _plans.GetValueOrDefault(iteration);
    }

    /// <summary>Marks findings as given to the writer (<see cref="ReviewFinding.SentToWriter"/>).</summary>
    public void MarkSentToWriter(IReadOnlyCollection<string> findingIds) 
    {
        lock (_sync)
        {
            foreach (var id in findingIds)
            {
                if (!_findings.TryGetValue(id, out var finding))
                    continue;
                _findings[id] = finding with { SentToWriter = true };
                _sentFingerprints.Add(finding.Fingerprint);
            }
        }
    }

    /// <summary>Records the results of the checks without a model of a check round.</summary>
    public void RecordChecks(int iteration, IReadOnlyList<DraftCheckResult> results) 
    {
        lock (_sync)
            Required(iteration).Checks = results.ToList();
    }

    /// <summary>
    /// Records <paramref name="record"/>, replacing an earlier one of the same iteration and source, and gives every finding with
    /// <see cref="ReviewFinding.UnassignedId"/> its id. Returns the findings as recorded, in their order.
    /// </summary>
    public IReadOnlyList<ReviewFinding> RecordReview(ReviewRecord record) 
    {
        ArgumentNullException.ThrowIfNull(record);
        lock (_sync)
        {
            var entry = Required(record.Iteration);
            var findings = record.State == ReviewerState.Answered ? record.Findings.Select(Register).ToList() : [];
            if (entry.Reviews.TryGetValue(record.Source, out var replaced))
            {
                foreach (var id in replaced.Findings.Select(f => f.Id).Except(findings.Select(f => f.Id)).ToList())
                {
                    _findings.Remove(id);
                    _findingOrder.Remove(id);
                }
            }
            entry.Reviews[record.Source] = record with { Findings = findings };
            return findings;
        }
    }

    /// <summary>The record of <paramref name="source"/> in <paramref name="iteration"/>, or <c>null</c>.</summary>
    public ReviewRecord? ReviewFor(int iteration, FindingSource source) 
    {
        lock (_sync)
            return _rounds.TryGetValue(iteration, out var entry) && entry.Reviews.TryGetValue(source, out var record) ? Current(record) : null;
    }

    /// <summary>The sources that answered in <paramref name="iteration"/>.</summary>
    public IReadOnlySet<FindingSource> AnsweredIn(int iteration) 
    {
        lock (_sync)
            return Answered(iteration);
    }

    /// <summary>What the acceptance rule needs for the recheck round <paramref name="iteration"/> against the best version.</summary>
    public RecheckInput RecheckInputFor(int iteration) 
    {
        lock (_sync)
        {
            var round = Required(iteration);
            if (_champion is not { } best)
                throw new InvalidOperationException("A recheck needs a best version.");
            var champion = _rounds[best];
            var earlier = Open(champion);

            var reported = new Dictionary<string, FindingStatus>(StringComparer.Ordinal);
            foreach (var record in round.Reviews.Values.Where(r => r.State == ReviewerState.Answered
                && r.Source is FindingSource.Requirements or FindingSource.Reader))
            {
                foreach (var (id, status) in record.Earlier)
                {
                    if (earlier.Any(f => f.Id == id && f.Source == record.Source))
                        reported[id] = status;
                }
            }

            var verdicts = round.Reviews.TryGetValue(FindingSource.Requirements, out var requirements) ? requirements.Verdicts : [];
            var found = round.Reviews.Values.OrderBy(r => r.Source).SelectMany(r => r.Findings)
                .Select(f => _findings[f.Id])
                .Where(f => f.Disposition != FindingDisposition.Unverified
                    || f.Source == FindingSource.Requirements && verdicts.Any(v => v.UnprovenViolation && v.CriterionId == f.CriterionId))
                .ToList();
            var baseVerdicts = champion.Reviews.TryGetValue(FindingSource.Requirements, out var before) ? before.Verdicts : [];
            var asked = _rubric?.Criteria.Where(c => c.Kind == CriterionKind.Explicit).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);

            return new RecheckInput(champion.Text, round.Text, champion.Checks, round.Checks, earlier, reported, found,
                Answered(iteration), round.Kind == RoundKind.Repair || _versions >= review.MaxVersions, verdicts, round.BaseText,
                Answered(best), baseVerdicts, asked, PlannedLength: EditorPlanFor(iteration).Length,
                CriterionQuotes: _rubric?.Criteria.Where(c => c.Quote is not null)
                    .ToDictionary(c => c.Id, c => c.Quote!, StringComparer.Ordinal));
        }
    }

    /// <summary>
    /// Closes a check round with the decision of the acceptance rule (<c>null</c> for the first version, which becomes the best
    /// version with the decision <see cref="RoundDecision.First"/>): states of the findings, the best version, rejections in a row,
    /// the lineage and the decision code. Also for a failed revision, which is closed with the code of
    /// <see cref="RoundDecision.Unchanged"/> and without a recheck.
    /// </summary>
    public void CloseCheckRound(int iteration, RecheckResult? result) 
    {
        lock (_sync)
        {
            var round = Required(iteration);
            if (round.RevisionFailed || round.WithoutRevision)
            {
                round.DecisionCode = IterationDecisionCodes.Unchanged;
                if (round.RevisionFailed)
                    _last = RoundDecision.Unchanged;
                _writingBase = _champion;
                return;
            }

            if (result is null || _champion is not { } best)
            {
                round.Status = round.Reviews.Values.SelectMany(r => r.Findings)
                    .Where(f => f.Disposition != FindingDisposition.Unverified)
                    .ToDictionary(f => f.Id, _ => FindingStatus.Open, StringComparer.Ordinal);
                round.DecisionCode = IterationDecisionCodes.First;
                round.Recheck = result;
                Adopt(iteration, RoundDecision.First);
                return;
            }

            var againstNew = result.AgainstNew.Select(Register).ToList();
            var forBoth = result.ForBoth.Select(Register).ToList();
            var champion = _rounds[best];
            var status = new Dictionary<string, FindingStatus>(StringComparer.Ordinal);
            foreach (var earlier in Open(champion))
                status[earlier.Id] = result.Status.TryGetValue(earlier.Id, out var state) ? state : FindingStatus.Unknown;
            foreach (var finding in againstNew.Concat(forBoth).Where(f => f.Disposition != FindingDisposition.Unverified))
                status[finding.Id] = FindingStatus.Open;
            champion.Status ??= new Dictionary<string, FindingStatus>(StringComparer.Ordinal);
            foreach (var finding in forBoth.Where(f => f.Disposition != FindingDisposition.Unverified))
                champion.Status[finding.Id] = FindingStatus.Open;

            var recheck = result with
            {
                AgainstNew = againstNew,
                ForBoth = forBoth,
                Regressions = result.Regressions?.Select(f => Recorded(f, result.AgainstNew, againstNew)).ToList(),
            };
            round.Status = status;
            round.Recheck = recheck;
            round.DecisionCode = result.Decision.ToCode();

            if (result.Decision is RoundDecision.Accepted or RoundDecision.First)
            {
                Adopt(iteration, result.Decision);
                return;
            }

            _last = result.Decision;
            _writingBase = result.Decision == RoundDecision.Repair ? iteration : best;
            if (result.Decision is RoundDecision.Rejected or RoundDecision.Unchanged)
                _rejectionsInARow++;
            _lastRejected = new RejectedRevision(iteration, EditorPlanFor(iteration), recheck, round.Text);
        }
    }

    /// <summary>The latest revision when it was not adopted, otherwise <c>null</c>.</summary>
    public RejectedRevision? LastRejected { get { lock (_sync) return _lastRejected; } }

    /// <summary>Rejections in a row; a repair and its rejection count once.</summary>
    public int RejectionsInARow { get { lock (_sync) return _rejectionsInARow; } }

    /// <summary>Every finding recorded so far, with its id.</summary>
    public IReadOnlyList<ReviewFinding> Findings { get { lock (_sync) return _findingOrder.Select(id => _findings[id]).ToList(); } }

    /// <summary>The findings that hold for the version of <paramref name="iteration"/> (open, still there or not re-checked).</summary>
    public IReadOnlyList<ReviewFinding> OpenFindings(int iteration) 
    {
        lock (_sync)
            return _rounds.TryGetValue(iteration, out var entry) ? Open(entry) : [];
    }

    /// <summary>The state of the finding <paramref name="findingId"/> on the version of <paramref name="iteration"/>.</summary>
    public FindingStatus StatusOf(string findingId, int iteration) 
    {
        lock (_sync)
        {
            if (!_rounds.TryGetValue(iteration, out var entry))
                return FindingStatus.Unknown;
            if (entry.Status is { } closed)
                return closed.TryGetValue(findingId, out var status) ? status : FindingStatus.Unknown;
            return Open(entry).Any(f => f.Id == findingId) ? FindingStatus.Open : FindingStatus.Unknown;
        }
    }

    /// <summary>
    /// One verdict per criterion for the version of <paramref name="iteration"/>, <c>not_judged</c> when the requirements review of
    /// that round gave none.
    /// </summary>
    public IReadOnlyList<CriterionVerdict> VerdictsFor(int iteration) 
    {
        lock (_sync)
        {
            IReadOnlyList<CriterionVerdict> given = _rounds.TryGetValue(iteration, out var entry)
                && entry.Reviews.TryGetValue(FindingSource.Requirements, out var record) ? record.Verdicts : [];
            if (_rubric is not { } rubric)
                return given.ToList();
            return rubric.Criteria
                .Select(c => given.FirstOrDefault(v => v.CriterionId == c.Id) ?? new CriterionVerdict(c.Id, CriterionVerdictValues.NotJudged, null))
                .ToList();
        }
    }

    /// <summary>The round of the best version, or <c>null</c> before the first version is closed.</summary>
    public ReviewRoundRecord? Champion { get { lock (_sync) return _champion is { } i ? Snapshot(_rounds[i]) : null; } }

    /// <inheritdoc/>
    public string ChampionText { get { lock (_sync) return ChampionTextUnlocked; } }

    /// <inheritdoc/>
    public IReadOnlyList<ReviewFinding> ChampionFindings { get { lock (_sync) return _champion is { } i ? Open(_rounds[i]) : []; } }

    /// <summary>The round whose text the next revision starts from: the best version, or for a repair the version to repair.</summary>
    public ReviewRoundRecord? WritingBase { get { lock (_sync) return _writingBase is { } i ? Snapshot(_rounds[i]) : null; } }

    /// <summary>The iterations whose version was the best version at some time, plus the style iteration that is delivered.</summary>
    public IReadOnlySet<int> Lineage {
        get
        {
            lock (_sync)
            {
                var lineage = new HashSet<int>(_champions);
                if (_delivered is { } delivered && _styleRounds.ContainsKey(delivered.Iteration))
                    lineage.Add(delivered.Iteration);
                return lineage;
            }
        }
    }

    /// <summary>What happens next, as the convergence policy decided; <c>null</c> before its first decision.</summary>
    public RoundPlan? Next { get { lock (_sync) return _next; } }

    /// <summary>Stores the decision of the convergence policy; storing the same decision again changes nothing.</summary>
    public void SetNext(RoundPlan next) 
    {
        ArgumentNullException.ThrowIfNull(next);
        lock (_sync)
        {
            _next = next;
            _stop ??= next.Stop;
        }
    }

    /// <summary>Why the revision loop ended: the first stop reason that was set.</summary>
    public ReviewStopReason? Stop { get { lock (_sync) return _stop; } }

    /// <summary>The state of the run for the planner after <paramref name="iterations"/> iterations.</summary>
    public RoundState ToRoundState(int iterations, TimeSpan elapsed, bool stylePassEnabled) 
    {
        lock (_sync)
        {
            var open = _champion is { } best ? Open(_rounds[best]) : [];
            var status = _champion is { } closed ? _rounds[closed].Status : null;
            var latest = _rounds.Count == 0 ? null : _rounds.Values.Last();
            var styleState = latest is { Kind: RoundKind.StylePass } && _styleRounds.TryGetValue(latest.Iteration, out var styled)
                ? styled.Settlement?.State
                : null;
            return new RoundState(iterations, _versions, _last, _rejectionsInARow,
                OpenBlocking: open.Any(f => f.Disposition == FindingDisposition.Blocking
                    && (status is null || status.GetValueOrDefault(f.Id) is FindingStatus.Open or FindingStatus.StillThere)),
                UntriedCheckPoints: open.Any(f => f.CheckPoint && !f.SentToWriter && !_sentFingerprints.Contains(f.Fingerprint)),
                HintsWorthARound: !_revisionsEnded && open.Any(f => f.Disposition == FindingDisposition.Hint && f.Impact >= FindingImpact.Medium),
                RevisionFailed: _rounds.Values.Any(r => r.RevisionFailed),
                _modelCalls, _inputChars, elapsed, styleState, stylePassEnabled, ChampionTextUnlocked.Length);
        }
    }

    /// <summary>What the run delivers, once decided.</summary>
    public DeliveredText? Delivered { get { lock (_sync) return _delivered; } }

    /// <summary>Sets what the run delivers.</summary>
    public void SetDelivered(DeliveredText delivered) 
    {
        lock (_sync)
            _delivered = delivered;
    }

    /// <summary>The fixed sentence for a run that did not converge, if any.</summary>
    public string? StopMessage { get { lock (_sync) return _stopMessage; } }

    /// <summary>Sets <see cref="StopMessage"/>.</summary>
    public void SetStopMessage(string? message) 
    {
        lock (_sync)
            _stopMessage = message;
    }

    /// <inheritdoc/>
    public IReadOnlyList<StyleRound> StyleRounds { get { lock (_sync) return _styleRounds.Values.ToList(); } }

    /// <inheritdoc/>
    public StyleRound? StyleRoundFor(int iteration) 
    {
        lock (_sync)
            return _styleRounds.GetValueOrDefault(iteration);
    }

    /// <summary>
    /// Starts the style round of <see cref="StyleAttempt.Iteration"/>, which <see cref="BeginRound"/> has opened before, and sets the
    /// text of that iteration to <see cref="StyleAttempt.Edited"/>, or to <see cref="StyleAttempt.Original"/> when there is none.
    /// </summary>
    public void RecordStyleAttempt(StyleAttempt attempt) 
    {
        ArgumentNullException.ThrowIfNull(attempt);
        lock (_sync)
        {
            Required(attempt.Iteration).Text = attempt.Edited ?? attempt.Original;
            _styleRounds[attempt.Iteration] = new StyleRound(attempt);
        }
    }

    /// <inheritdoc/>
    public void RecordStyleGuard(int iteration, StyleGuardResult result) => Amend(iteration, round => round with { Guard = result });

    /// <inheritdoc/>
    public void RecordFidelity(int iteration, FidelityResult result) => Amend(iteration, round => round with { Fidelity = result });

    /// <summary>Adds the settlement to the style round of <paramref name="iteration"/>.</summary>
    public void RecordStyleSettlement(int iteration, StyleSettlement settlement) => Amend(iteration, round => round with { Settlement = settlement });

    /// <summary>Closes a style round with one of the style values of <see cref="IterationDecisionCodes"/>.</summary>
    public void CloseStyleRound(int iteration, string decisionCode) 
    {
        lock (_sync)
            Required(iteration).DecisionCode = decisionCode;
    }

    /// <summary>The prompt versions sent in this run.</summary>
    public IReadOnlyDictionary<string, string> PromptVersions { get { lock (_sync) return new Dictionary<string, string>(_promptVersions, StringComparer.Ordinal); } }

    /// <inheritdoc/>
    public void RecordPromptVersion(string name, string version) 
    {
        lock (_sync)
            _promptVersions[name] = version;
    }

    /// <inheritdoc/>
    public int ModelCalls { get { lock (_sync) return _modelCalls; } }

    /// <inheritdoc/>
    public long InputChars { get { lock (_sync) return _inputChars; } }

    /// <inheritdoc/>
    public TimeSpan Elapsed => time.GetElapsedTime(_started);

    /// <inheritdoc/>
    public void CountCall() 
    {
        lock (_sync)
            _modelCalls++;
    }

    /// <inheritdoc/>
    public bool TryTakeCall(ModelSlot slot, int inputChars) 
    {
        var styleSlot = IsStyleSlot(slot);
        var calls = styleSlot ? review.MaxModelCalls : review.MaxModelCalls - ReviewOptions.StyleCallReserve;
        lock (_sync)
        {
            var reserved = styleSlot && _styleCalls < ReviewOptions.StyleCallReserve;
            if (!reserved && (_modelCalls >= calls || _inputChars + inputChars > review.MaxInputCharsPerRun))
                return false;
            _modelCalls++;
            _inputChars += inputChars;
            if (styleSlot)
                _styleCalls++;
            return true;
        }
    }

    /// <summary>True when the style edit may still make <paramref name="count"/> calls, from its reserve or the run's budget.</summary>
    public bool StyleCallsLeft(int count)
    {
        lock (_sync)
            return _styleCalls + count <= ReviewOptions.StyleCallReserve || _modelCalls + count <= review.MaxModelCalls;
    }

    /// <inheritdoc/>
    public TimeSpan TimeLeft(ModelSlot slot) 
    {
        var run = review.RunTimeLimit - Elapsed;
        TimeSpan left;
        if (IsStyleSlot(slot))
        {
            long? styleStarted;
            lock (_sync)
                styleStarted = _styleStarted;
            var phase = style.TotalTimeLimit - (styleStarted is { } at ? time.GetElapsedTime(at) : TimeSpan.Zero);
            left = phase < run ? phase : run;
        }
        else
        {
            int championChars;
            lock (_sync)
                championChars = ChampionTextUnlocked.Length;
            left = run - (styleReserve?.Invoke(championChars) ?? RoundPlanner.StyleReserve(championChars, review, style));
        }
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    /// <inheritdoc/>
    public void StartStylePhase() 
    {
        lock (_sync)
            _styleStarted ??= time.GetTimestamp();
    }

    private static bool IsStyleSlot(ModelSlot slot) => slot is ModelSlot.StyleEditor or ModelSlot.FidelityReviewer;

    private string ChampionTextUnlocked => _champion is { } i ? _rounds[i].Text : string.Empty;

    private Entry Required(int iteration) =>
        _rounds.TryGetValue(iteration, out var entry) ? entry : throw new InvalidOperationException($"Iteration {iteration} has not been begun.");

    private static ReviewFinding Recorded(ReviewFinding finding, IReadOnlyList<ReviewFinding> given, List<ReviewFinding> registered)
    {
        for (var i = 0; i < given.Count; i++)
        {
            if (ReferenceEquals(given[i], finding))
                return registered[i];
        }
        return finding;
    }

    private ReviewFinding Register(ReviewFinding finding)
    {
        if (finding.Id != ReviewFinding.UnassignedId && _findings.TryGetValue(finding.Id, out var known))
            return known;
        var named = finding.Id == ReviewFinding.UnassignedId
            ? finding with { Id = "F" + (++_nextFinding).ToString(CultureInfo.InvariantCulture) }
            : finding;
        _findings[named.Id] = named;
        _findingOrder.Add(named.Id);
        return named;
    }

    private IReadOnlyList<ReviewFinding> Open(Entry entry)
    {
        var ids = entry.Status is { } status
            ? status.Where(s => s.Value != FindingStatus.Resolved).Select(s => s.Key).ToHashSet(StringComparer.Ordinal)
            : entry.Reviews.Values.SelectMany(r => r.Findings).Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        return _findingOrder.Where(ids.Contains).Select(id => _findings[id])
            .Where(f => f.Disposition != FindingDisposition.Unverified).ToList();
    }

    private IReadOnlySet<FindingSource> Answered(int iteration) =>
        _rounds.TryGetValue(iteration, out var entry)
            ? entry.Reviews.Values.Where(r => r.State == ReviewerState.Answered).Select(r => r.Source).ToHashSet()
            : new HashSet<FindingSource>();

    private ReviewRecord Current(ReviewRecord record) => record with { Findings = record.Findings.Select(f => _findings[f.Id]).ToList() };

    private ReviewRoundRecord Snapshot(Entry entry) => new(entry.Iteration, entry.Kind, entry.Version, entry.Text, entry.BaseText,
        entry.Notes, _plans.GetValueOrDefault(entry.Iteration), entry.Checks, entry.Reviews.Values.OrderBy(r => r.Source).Select(Current).ToList(),
        entry.Recheck, entry.DecisionCode, entry.RevisionFailed);

    private void Adopt(int iteration, RoundDecision decision)
    {
        _champion = iteration;
        _writingBase = iteration;
        _champions.Add(iteration);
        _rejectionsInARow = 0;
        _lastRejected = null;
        _last = decision;
    }

    private RevisionPlan EditorPlanFor(int iteration)
    {
        for (var i = iteration; i >= 1; i--)
        {
            if (_plans.TryGetValue(i, out var plan) && !plan.Repair)
                return plan;
        }
        return new RevisionPlan(string.Empty, [], [], [], PlanLengths.Same);
    }

    private void Amend(int iteration, Func<StyleRound, StyleRound> change)
    {
        lock (_sync)
        {
            if (!_styleRounds.TryGetValue(iteration, out var round))
                throw new InvalidOperationException($"Iteration {iteration} has no style attempt.");
            _styleRounds[iteration] = change(round);
        }
    }

    private sealed class Entry(int iteration, RoundKind kind, string? baseText)
    {
        public int Iteration { get; } = iteration;
        public RoundKind Kind { get; } = kind;
        public string? BaseText { get; } = baseText;
        public int Version { get; set; }
        public bool Written { get; set; }
        public string Text { get; set; } = string.Empty;
        public WriterNotesSplit? Notes { get; set; }
        public IReadOnlyList<DraftCheckResult> Checks { get; set; } = [];
        public Dictionary<FindingSource, ReviewRecord> Reviews { get; } = [];
        public Dictionary<string, FindingStatus>? Status { get; set; }
        public RecheckResult? Recheck { get; set; }
        public string? DecisionCode { get; set; }
        public bool RevisionFailed { get; set; }
        public bool WithoutRevision { get; set; }
    }
}
