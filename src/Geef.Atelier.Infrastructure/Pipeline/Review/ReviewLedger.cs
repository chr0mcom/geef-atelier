#pragma warning disable CS9113
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Review;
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
    /// <summary>Id of the run.</summary>
    public Guid RunId => runId;

    /// <inheritdoc/>
    public ReviewRubric? Rubric => throw new NotImplementedException();

    /// <summary>Sets or replaces the rubric (the strategy advisor sets it, the requirements review adds criteria).</summary>
    public void SetRubric(ReviewRubric rubric) => throw new NotImplementedException();

    /// <inheritdoc/>
    public ReviewPredecessor? Predecessor => throw new NotImplementedException();

    /// <summary>Sets the earlier version the run starts from; the execution step does it in the first iteration, before the reviewers run.</summary>
    public void SetPredecessor(ReviewPredecessor predecessor) => throw new NotImplementedException();

    /// <summary>True when only the style edit is caught up (<see cref="ReviewPredecessor.RestyleOnly"/>).</summary>
    public bool RestyleOnly => throw new NotImplementedException();

    /// <summary>Every iteration begun so far, in order.</summary>
    public IReadOnlyList<ReviewRoundRecord> Rounds => throw new NotImplementedException();

    /// <summary>The record of <paramref name="iteration"/>, or <c>null</c>.</summary>
    public ReviewRoundRecord? RoundFor(int iteration) => throw new NotImplementedException();

    /// <summary>
    /// Opens <paramref name="iteration"/> as a round of <paramref name="kind"/> that starts from <paramref name="baseText"/>
    /// (<c>null</c> for a first draft from scratch). Called by the execution step once the kind is final.
    /// </summary>
    public void BeginRound(int iteration, RoundKind kind, string? baseText) => throw new NotImplementedException();

    /// <summary>Records the written version of a draft, revision or repair round; it counts as a written version, also when unchanged.</summary>
    public void RecordVersion(int iteration, string text, WriterNotesSplit? notes) => throw new NotImplementedException();

    /// <summary>Records that the revision of <paramref name="iteration"/> could not be written; its text is the base text and no version counts.</summary>
    public void RecordRevisionFailed(int iteration) => throw new NotImplementedException();

    /// <summary>Written versions so far.</summary>
    public int VersionsWritten => throw new NotImplementedException();

    /// <summary>
    /// Records the plan for <paramref name="iteration"/>, before its round is opened: the iteration advisor for a revision, the
    /// execution step for a repair.
    /// </summary>
    public void RecordPlan(int iteration, RevisionPlan plan) => throw new NotImplementedException();

    /// <summary>The plan for <paramref name="iteration"/>, or <c>null</c>.</summary>
    public RevisionPlan? PlanFor(int iteration) => throw new NotImplementedException();

    /// <summary>Marks findings as given to the writer (<see cref="ReviewFinding.SentToWriter"/>).</summary>
    public void MarkSentToWriter(IReadOnlyCollection<string> findingIds) => throw new NotImplementedException();

    /// <summary>Records the results of the checks without a model of a check round.</summary>
    public void RecordChecks(int iteration, IReadOnlyList<DraftCheckResult> results) => throw new NotImplementedException();

    /// <summary>
    /// Records <paramref name="record"/>, replacing an earlier one of the same iteration and source, and gives every finding with
    /// <see cref="ReviewFinding.UnassignedId"/> its id. Returns the findings as recorded, in their order.
    /// </summary>
    public IReadOnlyList<ReviewFinding> RecordReview(ReviewRecord record) => throw new NotImplementedException();

    /// <summary>The record of <paramref name="source"/> in <paramref name="iteration"/>, or <c>null</c>.</summary>
    public ReviewRecord? ReviewFor(int iteration, FindingSource source) => throw new NotImplementedException();

    /// <summary>The sources that answered in <paramref name="iteration"/>.</summary>
    public IReadOnlySet<FindingSource> AnsweredIn(int iteration) => throw new NotImplementedException();

    /// <summary>What the acceptance rule needs for the recheck round <paramref name="iteration"/> against the best version.</summary>
    public RecheckInput RecheckInputFor(int iteration) => throw new NotImplementedException();

    /// <summary>
    /// Closes a check round with the decision of the acceptance rule (<c>null</c> for the first version, which becomes the best
    /// version with the decision <see cref="RoundDecision.First"/>): states of the findings, the best version, rejections in a row,
    /// the lineage and the decision code. Also for a failed revision, which is closed with the code of
    /// <see cref="RoundDecision.Unchanged"/> and without a recheck.
    /// </summary>
    public void CloseCheckRound(int iteration, RecheckResult? result) => throw new NotImplementedException();

    /// <summary>The latest revision when it was not adopted, otherwise <c>null</c>.</summary>
    public RejectedRevision? LastRejected => throw new NotImplementedException();

    /// <summary>Rejections in a row; a repair and its rejection count once.</summary>
    public int RejectionsInARow => throw new NotImplementedException();

    /// <summary>Every finding recorded so far, with its id.</summary>
    public IReadOnlyList<ReviewFinding> Findings => throw new NotImplementedException();

    /// <summary>The findings that hold for the version of <paramref name="iteration"/> (open, still there or not re-checked).</summary>
    public IReadOnlyList<ReviewFinding> OpenFindings(int iteration) => throw new NotImplementedException();

    /// <summary>The state of the finding <paramref name="findingId"/> on the version of <paramref name="iteration"/>.</summary>
    public FindingStatus StatusOf(string findingId, int iteration) => throw new NotImplementedException();

    /// <summary>
    /// One verdict per criterion for the version of <paramref name="iteration"/>, <c>not_judged</c> when the requirements review of
    /// that round gave none.
    /// </summary>
    public IReadOnlyList<CriterionVerdict> VerdictsFor(int iteration) => throw new NotImplementedException();

    /// <summary>The round of the best version, or <c>null</c> before the first version is closed.</summary>
    public ReviewRoundRecord? Champion => throw new NotImplementedException();

    /// <inheritdoc/>
    public string ChampionText => throw new NotImplementedException();

    /// <inheritdoc/>
    public IReadOnlyList<ReviewFinding> ChampionFindings => throw new NotImplementedException();

    /// <summary>The round whose text the next revision starts from: the best version, or for a repair the version to repair.</summary>
    public ReviewRoundRecord? WritingBase => throw new NotImplementedException();

    /// <summary>The iterations whose version was the best version at some time, plus the style iteration that is delivered.</summary>
    public IReadOnlySet<int> Lineage => throw new NotImplementedException();

    /// <summary>What happens next, as the convergence policy decided; <c>null</c> before its first decision.</summary>
    public RoundPlan? Next => throw new NotImplementedException();

    /// <summary>Stores the decision of the convergence policy; storing the same decision again changes nothing.</summary>
    public void SetNext(RoundPlan next) => throw new NotImplementedException();

    /// <summary>Why the revision loop ended: the first stop reason that was set.</summary>
    public ReviewStopReason? Stop => throw new NotImplementedException();

    /// <summary>The state of the run for the planner after <paramref name="iterations"/> iterations.</summary>
    public RoundState ToRoundState(int iterations, TimeSpan elapsed, bool stylePassEnabled) => throw new NotImplementedException();

    /// <summary>What the run delivers, once decided.</summary>
    public DeliveredText? Delivered => throw new NotImplementedException();

    /// <summary>Sets what the run delivers.</summary>
    public void SetDelivered(DeliveredText delivered) => throw new NotImplementedException();

    /// <summary>The fixed sentence for a run that did not converge, if any.</summary>
    public string? StopMessage => throw new NotImplementedException();

    /// <summary>Sets <see cref="StopMessage"/>.</summary>
    public void SetStopMessage(string? message) => throw new NotImplementedException();

    /// <inheritdoc/>
    public IReadOnlyList<StyleRound> StyleRounds => throw new NotImplementedException();

    /// <inheritdoc/>
    public StyleRound? StyleRoundFor(int iteration) => throw new NotImplementedException();

    /// <summary>
    /// Starts the style round of <see cref="StyleAttempt.Iteration"/>, which <see cref="BeginRound"/> has opened before, and sets the
    /// text of that iteration to <see cref="StyleAttempt.Edited"/>, or to <see cref="StyleAttempt.Original"/> when there is none.
    /// </summary>
    public void RecordStyleAttempt(StyleAttempt attempt) => throw new NotImplementedException();

    /// <inheritdoc/>
    public void RecordStyleGuard(int iteration, StyleGuardResult result) => throw new NotImplementedException();

    /// <inheritdoc/>
    public void RecordFidelity(int iteration, FidelityResult result) => throw new NotImplementedException();

    /// <summary>Adds the settlement to the style round of <paramref name="iteration"/>.</summary>
    public void RecordStyleSettlement(int iteration, StyleSettlement settlement) => throw new NotImplementedException();

    /// <summary>Closes a style round with one of the style values of <see cref="IterationDecisionCodes"/>.</summary>
    public void CloseStyleRound(int iteration, string decisionCode) => throw new NotImplementedException();

    /// <summary>The prompt versions sent in this run.</summary>
    public IReadOnlyDictionary<string, string> PromptVersions => throw new NotImplementedException();

    /// <inheritdoc/>
    public void RecordPromptVersion(string name, string version) => throw new NotImplementedException();

    /// <inheritdoc/>
    public int ModelCalls => throw new NotImplementedException();

    /// <inheritdoc/>
    public long InputChars => throw new NotImplementedException();

    /// <inheritdoc/>
    public TimeSpan Elapsed => throw new NotImplementedException();

    /// <inheritdoc/>
    public void CountCall() => throw new NotImplementedException();

    /// <inheritdoc/>
    public bool TryTakeCall(ModelSlot slot, int inputChars) => throw new NotImplementedException();

    /// <inheritdoc/>
    public TimeSpan TimeLeft(ModelSlot slot) => throw new NotImplementedException();

    /// <inheritdoc/>
    public void StartStylePhase() => throw new NotImplementedException();
}
