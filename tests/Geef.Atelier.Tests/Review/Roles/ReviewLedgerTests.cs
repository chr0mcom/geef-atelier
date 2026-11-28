using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using static Geef.Atelier.Tests.Review.Roles.RolesTestKit;

namespace Geef.Atelier.Tests.Review.Roles;

public sealed class ReviewLedgerTests
{
    private static RecheckResult Result(RoundDecision decision, Dictionary<string, FindingStatus>? status = null,
        IReadOnlyList<ReviewFinding>? againstNew = null, IReadOnlyList<ReviewFinding>? forBoth = null) =>
        new(decision, status ?? [], againstNew ?? [], forBoth ?? [], [], []);

    private static IReadOnlyList<ReviewFinding> First(ReviewLedger ledger, params ReviewFinding[] findings)
    {
        ledger.BeginRound(1, RoundKind.Draft, null);
        ledger.RecordVersion(1, "Fassung eins", null);
        var recorded = ledger.RecordReview(Record(1, FindingSource.Requirements, findings));
        ledger.CloseCheckRound(1, null);
        return recorded;
    }

    private static void Revise(ReviewLedger ledger, int iteration, string text, RoundKind kind = RoundKind.Revision)
    {
        ledger.BeginRound(iteration, kind, ledger.WritingBase!.Text);
        ledger.RecordVersion(iteration, text, null);
    }

    [Fact]
    public void Findings_get_their_ids_when_recorded_and_a_later_record_replaces_the_earlier_one()
    {
        var ledger = Ledger();
        ledger.BeginRound(1, RoundKind.Draft, null);

        var first = ledger.RecordReview(Record(1, FindingSource.Requirements, Finding(fingerprint: "a"), Finding(fingerprint: "b")));
        var second = ledger.RecordReview(Record(1, FindingSource.Reader, Finding(FindingSource.Reader, fingerprint: "c")));

        Assert.Equal(["F1", "F2"], first.Select(f => f.Id));
        Assert.Equal(["F3"], second.Select(f => f.Id));

        var replaced = ledger.RecordReview(Record(1, FindingSource.Requirements, Finding(fingerprint: "d")));
        Assert.Equal(["F4"], replaced.Select(f => f.Id));
        Assert.Equal(["F3", "F4"], ledger.Findings.Select(f => f.Id));
        Assert.Equal(["F4"], ledger.ReviewFor(1, FindingSource.Requirements)!.Findings.Select(f => f.Id));
    }

    [Fact]
    public void A_failed_review_keeps_no_findings_and_has_not_answered()
    {
        var ledger = Ledger();
        ledger.BeginRound(1, RoundKind.Draft, null);

        ledger.RecordReview(Record(1, FindingSource.Requirements, Finding()) with { State = ReviewerState.Failed });
        ledger.RecordReview(Record(1, FindingSource.Reader));

        Assert.Empty(ledger.Findings);
        Assert.Equal([FindingSource.Reader], ledger.AnsweredIn(1));
    }

    [Fact]
    public void The_first_version_becomes_the_best_one_and_unverified_findings_are_never_open()
    {
        var ledger = Ledger();
        First(ledger, Finding(fingerprint: "a"), Finding(disposition: FindingDisposition.Unverified, fingerprint: "u"));

        Assert.Equal(("Fassung eins", 1, IterationDecisionCodes.First),
            (ledger.ChampionText, ledger.Champion!.Version, ledger.Champion.DecisionCode));
        Assert.Equal(["F1"], ledger.ChampionFindings.Select(f => f.Id));
        Assert.Equal(2, ledger.Findings.Count);
        Assert.Equal(FindingStatus.Open, ledger.StatusOf("F1", 1));
        Assert.Equal([1], ledger.Lineage);
    }

    [Fact]
    public void The_recheck_input_compares_with_the_best_version()
    {
        var ledger = Ledger();
        First(ledger, Finding(fingerprint: "a"));
        Revise(ledger, 2, "Fassung zwei");
        ledger.RecordChecks(2, [new DraftCheckResult("length", true, true, "ok", null)]);
        ledger.RecordReview(Record(2, FindingSource.Requirements,
            Finding(fingerprint: "n", round: 2), Finding(disposition: FindingDisposition.Unverified, fingerprint: "u", round: 2)) with
        {
            Earlier = new Dictionary<string, FindingStatus> { ["F1"] = FindingStatus.Resolved, ["F99"] = FindingStatus.Resolved },
            Verdicts = [new CriterionVerdict("C1", CriterionVerdictValues.Met, null)],
        });
        ledger.RecordReview(Record(2, FindingSource.Reader) with
        {
            Earlier = new Dictionary<string, FindingStatus> { ["F1"] = FindingStatus.StillThere },
        });

        var input = ledger.RecheckInputFor(2);

        Assert.Equal(("Fassung eins", "Fassung zwei", "Fassung eins"), (input.BaseText, input.NewText, input.WritingBaseText));
        Assert.Equal(["F1"], input.Earlier.Select(f => f.Id));
        Assert.Equal([("F1", FindingStatus.Resolved)], input.Reported.Select(r => (r.Key, r.Value)));
        Assert.Equal(["n"], input.NewFindings.Select(f => f.Fingerprint));
        Assert.Single(input.NewChecks);
        Assert.Single(input.NewVerdicts!);
        Assert.False(input.RepairUsed);
    }

    [Fact]
    public void An_accepted_revision_takes_over_with_the_states_of_the_findings()
    {
        var ledger = Ledger();
        First(ledger, Finding(fingerprint: "a"), Finding(fingerprint: "b"), Finding(fingerprint: "c"));
        Revise(ledger, 2, "Fassung zwei");
        var fresh = ledger.RecordReview(Record(2, FindingSource.Reader, Finding(FindingSource.Reader, FindingDisposition.Hint, fingerprint: "n", round: 2)));

        ledger.CloseCheckRound(2, Result(RoundDecision.Accepted,
            new() { ["F1"] = FindingStatus.Resolved, ["F2"] = FindingStatus.StillThere }, againstNew: fresh));

        Assert.Equal(("Fassung zwei", 2, IterationDecisionCodes.Accepted),
            (ledger.ChampionText, ledger.Champion!.Version, ledger.Champion.DecisionCode));
        Assert.Equal(["F2", "F3", "F4"], ledger.ChampionFindings.Select(f => f.Id));
        Assert.Equal(FindingStatus.Resolved, ledger.StatusOf("F1", 2));
        Assert.Equal(FindingStatus.Unknown, ledger.StatusOf("F3", 2));
        Assert.Equal(FindingStatus.Open, ledger.StatusOf("F1", 1));
        Assert.Equal([1, 2], ledger.Lineage.Order());
        Assert.Null(ledger.LastRejected);
    }

    [Fact]
    public void A_finding_that_holds_for_both_versions_is_added_to_the_best_one()
    {
        var ledger = Ledger();
        First(ledger);
        Revise(ledger, 2, "Fassung zwei");
        var fresh = ledger.RecordReview(Record(2, FindingSource.Reader, Finding(FindingSource.Reader, round: 2)));

        ledger.CloseCheckRound(2, Result(RoundDecision.Rejected, forBoth: fresh));

        Assert.Equal(["F1"], ledger.ChampionFindings.Select(f => f.Id));
        Assert.Equal(["F1"], ledger.OpenFindings(2).Select(f => f.Id));
    }

    [Fact]
    public void A_repair_and_its_rejection_count_once_and_keep_the_editors_plan()
    {
        var ledger = Ledger();
        First(ledger, Finding(fingerprint: "a"));
        var plan = new RevisionPlan("d", [new PlanChange("do it", null, ["F1"], true, PlanChangeKinds.Change)], [], [], PlanLengths.Same);
        ledger.RecordPlan(2, plan);
        Revise(ledger, 2, "Fassung zwei");
        ledger.CloseCheckRound(2, Result(RoundDecision.Repair));

        Assert.Equal((0, 2, "Fassung eins"), (ledger.RejectionsInARow, ledger.WritingBase!.Iteration, ledger.ChampionText));

        ledger.RecordPlan(3, plan with { Diagnosis = "repair", Repair = true });
        Revise(ledger, 3, "Fassung drei", RoundKind.Repair);
        var input = ledger.RecheckInputFor(3);
        Assert.Equal(("Fassung eins", "Fassung zwei", true), (input.BaseText, input.WritingBaseText, input.RepairUsed));
        ledger.CloseCheckRound(3, Result(RoundDecision.Rejected));

        Assert.Equal((1, 1), (ledger.RejectionsInARow, ledger.WritingBase!.Iteration));
        Assert.Equal((3, "d", "Fassung drei"), (ledger.LastRejected!.Iteration, ledger.LastRejected.Plan.Diagnosis, ledger.LastRejected.Text));
        Assert.Equal([1], ledger.Lineage);
        Assert.Equal(3, ledger.VersionsWritten);
    }

    [Fact]
    public void An_unconfirmed_revision_is_no_step_back()
    {
        var ledger = Ledger();
        First(ledger);
        Revise(ledger, 2, "Fassung zwei");

        ledger.CloseCheckRound(2, Result(RoundDecision.Unconfirmed));

        Assert.Equal((0, "Fassung eins", RoundDecision.Unconfirmed),
            (ledger.RejectionsInARow, ledger.ChampionText, ledger.ToRoundState(2, TimeSpan.Zero, true).Last));
    }

    [Fact]
    public void A_failed_revision_counts_no_version_and_keeps_the_best_one()
    {
        var ledger = Ledger();
        First(ledger);
        ledger.BeginRound(2, RoundKind.Revision, "Fassung eins");

        ledger.RecordRevisionFailed(2);
        ledger.CloseCheckRound(2, null);

        var round = ledger.RoundFor(2)!;
        Assert.Equal((1, 1, "Fassung eins", IterationDecisionCodes.Unchanged, true),
            (ledger.VersionsWritten, round.Version, round.Text, round.DecisionCode, round.RevisionFailed));
        Assert.Equal(1, ledger.Champion!.Iteration);
        Assert.True(ledger.ToRoundState(2, TimeSpan.Zero, true).RevisionFailed);
    }

    [Fact]
    public void No_repair_is_possible_when_no_version_is_left()
    {
        var ledger = Ledger(new ReviewOptions { MaxVersions = 2 });
        First(ledger);
        Revise(ledger, 2, "Fassung zwei");

        Assert.True(ledger.RecheckInputFor(2).RepairUsed);
    }

    [Fact]
    public void A_check_point_is_untried_until_its_wording_went_to_the_writer()
    {
        var ledger = Ledger();
        var point = Finding(FindingSource.Facts, FindingDisposition.Hint, FindingImpact.Medium, "facts:x", checkPoint: true);
        First(ledger, point);
        var before = ledger.ToRoundState(1, TimeSpan.FromMinutes(3), true);
        Assert.Equal((true, false, true, 12, TimeSpan.FromMinutes(3), true),
            (before.UntriedCheckPoints, before.OpenBlocking, before.HintsWorthARound, before.ChampionChars, before.Elapsed, before.StylePassEnabled));

        ledger.MarkSentToWriter(["F1"]);

        Assert.False(ledger.ToRoundState(1, TimeSpan.Zero, true).UntriedCheckPoints);
        Assert.True(ledger.ChampionFindings[0].SentToWriter);
        Assert.True(ledger.ReviewFor(1, FindingSource.Requirements)!.Findings[0].SentToWriter);

        Revise(ledger, 2, "Fassung zwei");
        var again = ledger.RecordReview(Record(2, FindingSource.Facts, point with { Round = 2 }));
        ledger.CloseCheckRound(2, Result(RoundDecision.Accepted, againstNew: again));
        Assert.False(ledger.ToRoundState(2, TimeSpan.Zero, true).UntriedCheckPoints);
    }

    [Fact]
    public void Open_blocking_findings_count_only_when_not_merely_unknown()
    {
        var ledger = Ledger();
        First(ledger, Finding(fingerprint: "a"));
        Assert.True(ledger.ToRoundState(1, TimeSpan.Zero, true).OpenBlocking);

        Revise(ledger, 2, "Fassung zwei");
        ledger.CloseCheckRound(2, Result(RoundDecision.Accepted));

        Assert.False(ledger.ToRoundState(2, TimeSpan.Zero, true).OpenBlocking);
        Assert.Single(ledger.ChampionFindings);
    }

    [Fact]
    public void Every_criterion_has_a_verdict()
    {
        var ledger = Ledger();
        ledger.SetRubric(Rubric(new ReviewCriterion("C1", CriterionKind.Explicit, "a", null, "advisor"),
            new ReviewCriterion("C2", CriterionKind.Derived, "b", null, "advisor")));
        ledger.BeginRound(1, RoundKind.Draft, null);
        ledger.RecordReview(Record(1, FindingSource.Requirements) with { Verdicts = [new CriterionVerdict("C2", "met", null)] });

        Assert.Equal([("C1", CriterionVerdictValues.NotJudged), ("C2", "met")],
            ledger.VerdictsFor(1).Select(v => (v.CriterionId, v.Verdict)));
    }

    [Fact]
    public void The_next_step_keeps_the_first_stop_reason()
    {
        var ledger = Ledger();
        ledger.SetNext(new RoundPlan(NextStep.Revise, null));
        ledger.SetNext(new RoundPlan(NextStep.StylePass, ReviewStopReason.NoProgress));
        ledger.SetNext(new RoundPlan(NextStep.Finish, ReviewStopReason.Budget));

        Assert.Equal((NextStep.Finish, ReviewStopReason.NoProgress), (ledger.Next!.Next, ledger.Stop!.Value));
    }

    [Fact]
    public void A_style_round_carries_the_answer_the_settlement_and_joins_the_lineage_when_delivered()
    {
        var ledger = Ledger();
        First(ledger);
        ledger.BeginRound(2, RoundKind.StylePass, ledger.ChampionText);
        var constraints = new StyleConstraints(null, 2, [], [], false, false, false, [], false, []);

        ledger.RecordStyleAttempt(new StyleAttempt(2, 1, StyleCallOutcome.Answered, "Fassung eins", ["Fassung eins"], ["Eins"],
            "Eins", 0, constraints, [], null, "m", null, null, 1));
        ledger.RecordStyleGuard(2, new StyleGuardResult([], []));
        ledger.RecordFidelity(2, new FidelityResult(false, [], [], 0, null));
        var state = new StyleRoundState(1, false, false, false, 1, 0, 0, false, true);
        ledger.RecordStyleSettlement(2, new StyleSettlement(state, new StyleDecision(StylePassState.Applied, null, false), "Eins",
            new HashSet<int>(), []));
        ledger.CloseStyleRound(2, IterationDecisionCodes.StyleApplied);

        Assert.Equal(("Eins", 1, IterationDecisionCodes.StyleApplied),
            (ledger.RoundFor(2)!.Text, ledger.RoundFor(2)!.Version, ledger.RoundFor(2)!.DecisionCode));
        Assert.Equal(state, ledger.ToRoundState(2, TimeSpan.Zero, true).Style);
        Assert.NotNull(ledger.StyleRoundFor(2)!.Fidelity);
        Assert.Equal([1], ledger.Lineage);
        ledger.SetDelivered(new DeliveredText("Eins", 2, StylePassState.Applied, null));
        Assert.Equal([1, 2], ledger.Lineage.Order());
        Assert.Equal("Fassung eins", ledger.ChampionText);
    }

    [Fact]
    public void The_last_calls_are_kept_for_the_style_edit()
    {
        var ledger = Ledger(new ReviewOptions { MaxModelCalls = 8 });
        ledger.CountCall();
        for (var i = 0; i < 3; i++)
            Assert.True(ledger.TryTakeCall(ModelSlot.ReaderReviewer, 10));

        Assert.False(ledger.TryTakeCall(ModelSlot.ReaderReviewer, 10));
        Assert.False(ledger.TryTakeCall(ModelSlot.IterationAdvisor, 10));
        for (var i = 0; i < 4; i++)
            Assert.True(ledger.TryTakeCall(i % 2 == 0 ? ModelSlot.StyleEditor : ModelSlot.FidelityReviewer, 10));
        Assert.False(ledger.TryTakeCall(ModelSlot.StyleEditor, 10));
        ledger.CountCall();
        Assert.Equal((9, 70L), (ledger.ModelCalls, ledger.InputChars));
    }

    [Fact]
    public void A_writer_that_overruns_the_call_cap_never_takes_the_style_edit_away()
    {
        var ledger = Ledger(new ReviewOptions { MaxModelCalls = 8, MaxInputCharsPerRun = 10 });
        for (var i = 0; i < 12; i++)
            ledger.CountCall();

        Assert.False(ledger.TryTakeCall(ModelSlot.ReaderReviewer, 1));
        Assert.True(ledger.StyleCallsLeft(4));
        for (var i = 0; i < 4; i++)
            Assert.True(ledger.TryTakeCall(i % 2 == 0 ? ModelSlot.StyleEditor : ModelSlot.FidelityReviewer, 50_000));
        Assert.False(ledger.TryTakeCall(ModelSlot.StyleEditor, 1));
        Assert.False(ledger.StyleCallsLeft(1));
    }

    [Fact]
    public void The_input_cap_refuses_without_counting()
    {
        var ledger = Ledger(new ReviewOptions { MaxInputCharsPerRun = 100 });

        Assert.True(ledger.TryTakeCall(ModelSlot.ReaderReviewer, 100));
        Assert.False(ledger.TryTakeCall(ModelSlot.ReaderReviewer, 1));
        Assert.Equal((1, 100L), (ledger.ModelCalls, ledger.InputChars));
    }

    [Fact]
    public void The_time_left_keeps_the_reserve_free_and_the_style_phase_has_its_own_limit()
    {
        var time = new ManualTime();
        var ledger = Ledger(time: time, reserve: TimeSpan.FromMinutes(8));
        time.Advance(TimeSpan.FromMinutes(10));

        Assert.Equal(TimeSpan.FromMinutes(10), ledger.Elapsed);
        Assert.Equal(TimeSpan.FromMinutes(37), ledger.TimeLeft(ModelSlot.ReaderReviewer));
        Assert.Equal(TimeSpan.FromMinutes(14), ledger.TimeLeft(ModelSlot.StyleEditor));

        ledger.StartStylePhase();
        time.Advance(TimeSpan.FromMinutes(5));
        ledger.StartStylePhase();
        Assert.Equal(TimeSpan.FromMinutes(9), ledger.TimeLeft(ModelSlot.FidelityReviewer));

        time.Advance(TimeSpan.FromMinutes(40));
        Assert.Equal(TimeSpan.Zero, ledger.TimeLeft(ModelSlot.ReaderReviewer));
        Assert.Equal(TimeSpan.Zero, ledger.TimeLeft(ModelSlot.StyleEditor));
    }

    [Fact]
    public async Task Reviewers_record_in_parallel()
    {
        var ledger = Ledger();
        ledger.BeginRound(1, RoundKind.Draft, null);

        await Task.WhenAll(Enum.GetValues<FindingSource>().Select(source => Task.Run(() =>
            ledger.RecordReview(Record(1, source, Enumerable.Range(0, 50).Select(i => Finding(source, fingerprint: $"{source}{i}")).ToArray())))));

        Assert.Equal(200, ledger.Findings.Select(f => f.Id).Distinct().Count());
    }
}
