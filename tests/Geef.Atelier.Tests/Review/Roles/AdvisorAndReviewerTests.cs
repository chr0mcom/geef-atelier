using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Infrastructure.Pipeline;
using Geef.Atelier.Infrastructure.Pipeline.Direct;
using Geef.Atelier.Infrastructure.Pipeline.Direct.FactCheck;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Atelier.Infrastructure.Pipeline.Review.Advisors;
using Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;
using Geef.Atelier.Tests.Pipeline;
using Geef.Sdk.Advisors;
using Geef.Sdk.Context;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;
using Microsoft.Extensions.Logging.Abstractions;
using static Geef.Atelier.Tests.Review.Roles.RolesTestKit;

namespace Geef.Atelier.Tests.Review.Roles;

public sealed class AdvisorAndReviewerTests
{
    private static readonly AdvisorQuery Query = new() { Question = "q", Character = AdvisorQueryCharacter.DecisionSupport };

    private static RoleProfile Role(string name, ModelSlot slot) => new(name, name, "d", "claude-cli", "claude-opus-latest", null, slot);

    private static StrategyAdvisor Strategy(IRoleCaller caller, ReviewLedger ledger, IRunWarningSink warnings) =>
        new(Role("strategy-advisor", ModelSlot.StrategicAdvisor), caller, ledger, new ReviewOptions(), warnings, Guid.NewGuid(),
            NullLogger<StrategyAdvisor>.Instance);

    private static IterationAdvisor Editor(IRoleCaller caller, ReviewLedger ledger, IRunWarningSink warnings, RecordingEvents events) =>
        new(Role("iteration-advisor", ModelSlot.IterationAdvisor), caller, ledger, new ReviewOptions(), warnings, events, Guid.NewGuid(),
            NullLogger<IterationAdvisor>.Instance);

    private static ReviewerProfile Reviewer(string name) => new(name, name, "d", string.Empty, "codex-cli", "gpt-sol-latest", null, true);

    private static RequirementsReviewer Requirements(IRoleCaller caller, ReviewLedger ledger) =>
        new(Reviewer(SystemCrew.RequirementsReviewName), caller, ledger, new ReviewOptions(), new DirectOptions(),
            NullLogger<RequirementsReviewer>.Instance);

    private static ReaderReviewer Reader(IRoleCaller caller, ReviewLedger ledger) =>
        new(Reviewer(SystemCrew.ReaderReviewName), caller, ledger, new ReviewOptions(), NullLogger<ReaderReviewer>.Instance);

    private static ReviewLedger WithChampion(string text, params ReviewFinding[] findings)
    {
        var ledger = Ledger();
        ledger.SetRubric(Rubric());
        ledger.BeginRound(1, RoundKind.Draft, null);
        ledger.RecordVersion(1, text, null);
        foreach (var group in findings.GroupBy(f => f.Source))
            ledger.RecordReview(Record(1, group.Key, group.ToArray()));
        ledger.CloseCheckRound(1, null);
        return ledger;
    }

    [Fact]
    public async Task A_failed_planning_step_is_reported_and_never_thrown()
    {
        var warnings = new RecordingWarningSink();
        var caller = new ScriptedRoleCaller().Fail(RoleErrorCodes.Timeout);

        var response = await Strategy(caller, Ledger(), warnings).ConsultAsync(Query, Context(1, string.Empty), default);

        Assert.Equal(AdvisorOutcome.InfrastructureFailure, response.Outcome);
        var warning = Assert.Single(warnings.Warnings);
        Assert.Equal((RunWarningSources.Advisor, RunWarningCodes.AdvisorPlanFailed, ReviewWarningMessages.PlanFailed),
            (warning.Source, warning.Code, warning.Message));
        var call = Assert.Single(caller.Calls);
        Assert.Equal((ModelSlot.StrategicAdvisor, ActorType.Advisor, "medium", 4096, 1),
            (call.Slot, call.Actor, call.ReasoningEffort, call.MaxTokens, call.Iteration));
        Assert.Equal((TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(2), "review_rubric"), (call.Timeout, call.FallbackTimeout, call.Tool.Name));
    }

    [Fact]
    public async Task An_own_time_limit_is_caught_but_the_cancellation_of_the_run_is_not()
    {
        var warnings = new RecordingWarningSink();
        var caller = new ScriptedRoleCaller { Throws = new OperationCanceledException() };

        var response = await Strategy(caller, Ledger(), warnings).ConsultAsync(Query, Context(1, string.Empty), default);

        Assert.Equal(AdvisorOutcome.InfrastructureFailure, response.Outcome);
        Assert.Single(warnings.Warnings);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Strategy(new ScriptedRoleCaller(), Ledger(), warnings).ConsultAsync(Query, Context(1, string.Empty), cancelled.Token));
    }

    [RulesFact]
    public async Task A_failed_planning_step_stores_the_substitute_standard()
    {
        var ledger = Ledger();

        await Strategy(new ScriptedRoleCaller().Fail(RoleErrorCodes.NoJson), ledger, new RecordingWarningSink())
            .ConsultAsync(Query, Context(1, string.Empty), default);

        Assert.Equal(RubricOrigin.Fallback, ledger.Rubric!.Origin);
    }

    [RulesFact]
    public async Task The_planning_step_stores_the_checked_standard()
    {
        var ledger = Ledger();
        var caller = new ScriptedRoleCaller().Answer("""
            {"text_type":"Invitation","lektorat_textsorte":null,"reader":"Parents","purpose":"They come.",
             "criteria":[{"kind":"explicit","requirement":"The room is named.","quote":"Nenne den Raum 12","forbids":false}],
             "structure_fixed":false,"length_hint":null,"risks":[],"advice":[]}
            """);

        var response = await Strategy(caller, ledger, new RecordingWarningSink()).ConsultAsync(Query, Context(1, string.Empty), default);

        Assert.Equal(AdvisorOutcome.Success, response.Outcome);
        Assert.Equal((RubricOrigin.Advisor, CriterionKind.Explicit), (ledger.Rubric!.Origin, Assert.Single(ledger.Rubric.Criteria).Kind));
        Assert.Equal(StrategyAdvisorPrompts.Version, ledger.PromptVersions[ReviewToolNames.ReviewRubric]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(NextStep.Repair)]
    [InlineData(NextStep.StylePass)]
    public async Task The_editor_is_silent_without_a_planned_revision(NextStep? next)
    {
        var ledger = Ledger();
        if (next is { } step)
            ledger.SetNext(new RoundPlan(step, null));
        var events = new RecordingEvents();
        var caller = new ScriptedRoleCaller();

        var response = await Editor(caller, ledger, new RecordingWarningSink(), events).ConsultAsync(Query, Context(2, "x"), default);

        Assert.Equal((AdvisorOutcome.Success, string.Empty), (response.Outcome, response.AdviceText));
        Assert.Empty(caller.Calls);
        Assert.Empty(events.Published);
    }

    [Fact]
    public async Task A_failed_editing_step_announces_the_round_stores_a_plan_and_reports()
    {
        var ledger = WithChampion("Der Text.", Finding(fingerprint: "a"),
            Finding(FindingSource.Reader, FindingDisposition.Hint, FindingImpact.Low, "low"));
        ledger.SetNext(new RoundPlan(NextStep.Revise, null));
        var events = new RecordingEvents();
        var warnings = new RecordingWarningSink();
        var caller = new ScriptedRoleCaller().Fail(RoleErrorCodes.Unreachable);

        var response = await Editor(caller, ledger, warnings, events).ConsultAsync(Query, Context(2, "Der Text."), default);

        Assert.Equal(AdvisorOutcome.InfrastructureFailure, response.Outcome);
        Assert.Equal(2, Assert.IsType<RevisionRoundStartedEvent>(Assert.Single(events.Published)).Iteration);
        Assert.NotNull(ledger.PlanFor(2));
        var warning = Assert.Single(warnings.Warnings);
        Assert.Equal((RunWarningCodes.AdvisorEditFailed, (int?)2), (warning.Code, warning.Iteration));
        var call = Assert.Single(caller.Calls);
        Assert.Equal((ModelSlot.IterationAdvisor, ActorType.Advisor, "medium", 2), (call.Slot, call.Actor, call.ReasoningEffort, call.Iteration));
        Assert.Contains("F2 [note] [reader]", call.User, StringComparison.Ordinal);
    }

    [Fact]
    public async Task After_the_first_version_low_hints_stay_out_and_a_tried_check_point_is_not_planned_again()
    {
        var ledger = WithChampion("Der Text.", Finding(fingerprint: "a"),
            Finding(FindingSource.Reader, FindingDisposition.Hint, FindingImpact.Low, "low"),
            Finding(FindingSource.Facts, FindingDisposition.Hint, FindingImpact.Medium, "facts:x", checkPoint: true));
        ledger.MarkSentToWriter([ledger.ChampionFindings.Single(f => f.CheckPoint).Id]);
        ledger.BeginRound(2, RoundKind.Revision, "Der Text.");
        ledger.RecordVersion(2, "Der zweite Text.", null);
        ledger.CloseCheckRound(2, new RecheckResult(RoundDecision.Rejected, new Dictionary<string, FindingStatus>(), [], [], [], []));
        ledger.SetNext(new RoundPlan(NextStep.Revise, null));
        var caller = new ScriptedRoleCaller().Fail(RoleErrorCodes.Unreachable);

        await Editor(caller, ledger, new RecordingWarningSink(), new RecordingEvents()).ConsultAsync(Query, Context(3, "Der Text."), default);

        var prompt = Assert.Single(caller.Calls).User;
        Assert.DoesNotContain("[note] [reader]", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("[facts]", prompt, StringComparison.Ordinal);
        Assert.Contains("<last_revision>", prompt, StringComparison.Ordinal);
    }

    [RulesFact]
    public async Task The_editing_step_records_the_completed_plan()
    {
        var ledger = WithChampion("Der Text.", Finding(fingerprint: "a"));
        ledger.SetNext(new RoundPlan(NextStep.Revise, null));
        var caller = new ScriptedRoleCaller().Answer(
            """{"diagnosis":"d","changes":[{"do":"Fix it.","where":null,"because":["F1"],"priority":"must","kind":"change"}],"keep":[],"discard":[],"length":"same"}""");

        var response = await Editor(caller, ledger, new RecordingWarningSink(), new RecordingEvents()).ConsultAsync(Query, Context(2, "Der Text."), default);

        Assert.Equal(AdvisorOutcome.Success, response.Outcome);
        Assert.Contains(ledger.PlanFor(2)!.Changes, c => c.Because.Contains("F1"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_failed_model_review_is_recorded_thrown_and_retried_with_the_first_provider_only(bool requirements)
    {
        var ledger = Ledger();
        ledger.SetRubric(Rubric());
        ledger.BeginRound(1, RoundKind.Draft, null);
        var caller = new ScriptedRoleCaller().Fail(RoleErrorCodes.QueueTimeout).Fail(RoleErrorCodes.QueueTimeout);
        IReviewer reviewer = requirements ? Requirements(caller, ledger) : Reader(caller, ledger);
        var source = requirements ? FindingSource.Requirements : FindingSource.Reader;

        await Assert.ThrowsAsync<ReviewUnavailableException>(() => reviewer.ReviewAsync(Context(1, "Der Text."), default));
        await Assert.ThrowsAsync<ReviewUnavailableException>(() => reviewer.ReviewAsync(Context(1, "Der Text."), default));

        Assert.Equal(ReviewerState.Failed, ledger.ReviewFor(1, source)!.State);
        Assert.Equal([true, false], caller.Calls.Select(c => c.AllowFallback));
        Assert.Equal((ActorType.Reviewer, "low", TimeSpan.FromSeconds(150), TimeSpan.FromSeconds(90)),
            (caller.Calls[0].Actor, caller.Calls[0].ReasoningEffort, caller.Calls[0].Timeout, caller.Calls[0].FallbackTimeout));
        Assert.Equal(requirements ? (ModelSlot.RequirementsReviewer, 6144) : (ModelSlot.ReaderReviewer, 4096),
            (caller.Calls[0].Slot, caller.Calls[0].MaxTokens));
        Assert.Contains(requirements ? RequirementsReviewPrompts.Version : ReaderReviewPrompts.Version, ledger.PromptVersions.Values);
    }

    [Fact]
    public async Task A_recheck_shows_each_reviewer_its_own_earlier_findings_and_the_changed_passages()
    {
        var ledger = WithChampion("Absatz eins.\n\nAbsatz zwei.",
            Finding(fingerprint: "r") with { Problem = "NUR-VORGABEN" },
            Finding(FindingSource.Reader, FindingDisposition.Hint, fingerprint: "l") with { Problem = "NUR-LESER" });
        ledger.BeginRound(2, RoundKind.Revision, ledger.ChampionText);
        var caller = new ScriptedRoleCaller().Fail(RoleErrorCodes.NoJson).Fail(RoleErrorCodes.NoJson);
        var context = Context(2, "Absatz eins.\n\nAbsatz zwei, neu.");

        await Assert.ThrowsAsync<ReviewUnavailableException>(() => Requirements(caller, ledger).ReviewAsync(context, default));
        await Assert.ThrowsAsync<ReviewUnavailableException>(() => Reader(caller, ledger).ReviewAsync(context, default));

        Assert.Contains("NUR-VORGABEN", caller.Calls[0].User, StringComparison.Ordinal);
        Assert.DoesNotContain("NUR-LESER", caller.Calls[0].User, StringComparison.Ordinal);
        Assert.Contains("NUR-LESER", caller.Calls[1].User, StringComparison.Ordinal);
        Assert.All(caller.Calls, c => Assert.Contains("<changed_passages>\n[1] Absatz zwei, neu.\n</changed_passages>", c.User, StringComparison.Ordinal));
        Assert.DoesNotContain("<earlier_text>", caller.Calls[0].User, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_that_changes_a_text_shows_the_earlier_text_to_the_requirements_review_only()
    {
        var ledger = Ledger();
        ledger.SetRubric(Rubric());
        ledger.BeginRound(1, RoundKind.Draft, "Alt.");
        var caller = new ScriptedRoleCaller().Fail(RoleErrorCodes.NoJson).Fail(RoleErrorCodes.NoJson);
        var context = Context(1, "Neu.", change: "Bitte neu.", seed: "Alt.");

        await Assert.ThrowsAsync<ReviewUnavailableException>(() => Requirements(caller, ledger).ReviewAsync(context, default));
        await Assert.ThrowsAsync<ReviewUnavailableException>(() => Reader(caller, ledger).ReviewAsync(context, default));

        Assert.Contains("<earlier_text>\nAlt.", caller.Calls[0].User, StringComparison.Ordinal);
        Assert.Contains("<change>Bitte neu.</change>", caller.Calls[0].User, StringComparison.Ordinal);
        Assert.DoesNotContain("<earlier_text>", caller.Calls[1].User, StringComparison.Ordinal);
        Assert.Contains("<changed_passages>\n[1] Neu.", caller.Calls[1].User, StringComparison.Ordinal);
    }

    [RulesFact]
    public async Task A_violated_requirement_with_its_passage_blocks_and_is_recorded()
    {
        var ledger = Ledger();
        ledger.SetRubric(Rubric());
        ledger.BeginRound(1, RoundKind.Draft, null);
        var caller = new ScriptedRoleCaller().Answer(
            """{"verdicts":[{"criterion":"C1","verdict":"violated","evidence_quote":null,"text_quote":"Wir treffen uns im Flur der Schule.","missing":null,"why":"No room."}],"extra":[],"coverage":[],"earlier":[]}""");

        var result = await Requirements(caller, ledger).ReviewAsync(Context(1, "Wir treffen uns im Flur der Schule."), default);

        Assert.Equal(ReviewDecision.Rejected, result.Decision);
        var finding = Assert.Single(result.Findings);
        Assert.Equal(Geef.Sdk.Results.FindingSeverity.Error, finding.Severity);
        Assert.Equal(("C1", "Blocking"),
            ((string)finding.Metadata![ReviewFindingMetadata.Criterion], (string)finding.Metadata[ReviewFindingMetadata.Disposition]));
        Assert.Equal("F1", Assert.Single(ledger.ReviewFor(1, FindingSource.Requirements)!.Findings).Id);
    }

    [RulesFact]
    public async Task A_reader_problem_is_a_note()
    {
        var ledger = Ledger();
        ledger.SetRubric(Rubric());
        ledger.BeginRound(1, RoundKind.Draft, null);
        var caller = new ScriptedRoleCaller().Answer(
            """{"would_act":"partly","first_reaction":"When?","findings":[{"kind":"gap","text_quote":"Wir treffen uns im Flur der Schule.","text_quote_2":null,"problem":"No date.","suggestion":"Name it.","impact":"high","criterion":null}],"earlier":[]}""");

        var result = await Reader(caller, ledger).ReviewAsync(Context(1, "Wir treffen uns im Flur der Schule."), default);

        Assert.Equal(ReviewDecision.Approved, result.Decision);
        Assert.Equal("Hint", Assert.Single(result.Findings).Metadata![ReviewFindingMetadata.Disposition]);
    }

    private sealed class Stub(Func<ReviewResult>? answer = null) : IReviewer
    {
        public int Calls { get; private set; }
        public string Name => "stub";
        public int Priority => 3;

        public Task<ReviewResult> ReviewAsync(IRunContext context, CancellationToken cancellationToken)
        {
            Calls++;
            return answer is null
                ? Task.FromResult(new ReviewResult { ReviewerName = Name, Decision = ReviewDecision.Approved })
                : Task.FromResult(answer());
        }
    }

    [Theory]
    [InlineData(RoundKind.StylePass, false, "Neu.", 0, false)]
    [InlineData(RoundKind.StylePass, true, "Neu.", 1, false)]
    [InlineData(RoundKind.Revision, true, "Neu.", 0, false)]
    [InlineData(RoundKind.Revision, false, "Neu.", 1, false)]
    [InlineData(RoundKind.Revision, false, "Alt.", 0, true)]
    [InlineData(RoundKind.Repair, false, "Alt.", 0, true)]
    [InlineData(RoundKind.Draft, false, "Alt.", 1, false)]
    public async Task A_reviewer_runs_only_in_its_phase_and_on_a_new_text(RoundKind kind, bool style, string draft, int calls, bool recorded)
    {
        var ledger = Ledger();
        ledger.BeginRound(2, kind, "Alt.");
        var inner = new Stub();
        var wrapper = new PhaseScopedReviewer(inner, style ? ReviewPhase.Style : ReviewPhase.Check, ledger, FindingSource.Reader);

        var result = await wrapper.ReviewAsync(Context(2, draft), default);

        Assert.Equal((calls, "stub", 3), (inner.Calls, wrapper.Name, wrapper.Priority));
        Assert.Equal(calls == 1 ? ReviewDecision.Approved : ReviewDecision.NotApplicable, result.Decision);
        Assert.Equal(recorded ? ReviewerState.NotApplicable : null, ledger.ReviewFor(2, FindingSource.Reader)?.State);
    }

    [Fact]
    public async Task When_only_the_style_edit_is_caught_up_no_check_runs()
    {
        var ledger = Ledger();
        ledger.SetPredecessor(new ReviewPredecessor(1, null, false, true));
        ledger.BeginRound(1, RoundKind.Draft, "Alt.");
        var inner = new Stub();

        var result = await new PhaseScopedReviewer(inner, ReviewPhase.Check, ledger, FindingSource.Checks).ReviewAsync(Context(1, "Alt."), default);

        Assert.Equal((0, ReviewDecision.NotApplicable), (inner.Calls, result.Decision));
        Assert.Equal(ReviewerState.NotApplicable, ledger.ReviewFor(1, FindingSource.Checks)!.State);
    }

    [Theory]
    [InlineData(FindingSource.Checks)]
    [InlineData(FindingSource.Facts)]
    public async Task A_wrapped_check_that_fails_is_recorded_and_thrown_on(FindingSource source)
    {
        var ledger = Ledger();
        ledger.BeginRound(1, RoundKind.Draft, null);
        var wrapper = new LedgerRecordingReviewer(new Stub(() => throw new FactCheckFailedException("no")), source, ledger,
            new FactCheckLedger(), NullLogger<LedgerRecordingReviewer>.Instance);

        await Assert.ThrowsAsync<FactCheckFailedException>(() => wrapper.ReviewAsync(Context(1, "Text."), default));

        Assert.Equal(ReviewerState.Failed, ledger.ReviewFor(1, source)!.State);
    }

    [RulesFact]
    public async Task The_checks_without_a_model_are_recorded_with_their_disposition()
    {
        var ledger = Ledger();
        ledger.BeginRound(1, RoundKind.Draft, null);
        var wrapper = new LedgerRecordingReviewer(new DeterministicChecksReviewer(), FindingSource.Checks, ledger, null,
            NullLogger<LedgerRecordingReviewer>.Instance);
        var context = Context(1, "Kurz.").Set(AtelierContextKeys.OrderConstraints,
            OrderConstraints.None with { RequiredTerms = [new TermRule("Raum 12", "Nenne den Raum 12")] });

        var result = await wrapper.ReviewAsync(context, default);

        Assert.Equal(ReviewDecision.Rejected, result.Decision);
        Assert.Contains(result.Findings, f => Equals(f.Metadata!.GetValueOrDefault(ReviewFindingMetadata.Disposition), "Blocking"));
        Assert.NotEmpty(ledger.RoundFor(1)!.Checks);
        Assert.Contains(ledger.ReviewFor(1, FindingSource.Checks)!.Findings, f => f.Disposition == FindingDisposition.Blocking);
    }

    [RulesFact]
    public async Task A_reported_fact_finding_gets_its_disposition_in_the_result()
    {
        var ledger = Ledger();
        ledger.BeginRound(1, RoundKind.Draft, null);
        var facts = new FactCheckLedger();
        var fact = new FactFinding("f1", FactFindingKind.Unsupported, "Bitte geben Sie in der Gruppe Bescheid.", "Not in the material.",
            null, null, null, null, null, true, Core.Domain.Writing.QuoteMatchKind.Exact);
        var wrapper = new LedgerRecordingReviewer(new Stub(() =>
        {
            facts.Record(new FactCheckRound(1, FactCheckMode.Report, FactCheckScope.Full, FactRoundStatus.Checked, [fact], 1, "m", false));
            return new ReviewResult
            {
                ReviewerName = "stub",
                Decision = ReviewDecision.Approved,
                Findings =
                [
                    new Finding
                    {
                        ReviewerName = "stub", Fingerprint = "x", Message = "Not in the material.",
                        Metadata = new Dictionary<string, object> { [FactFindingMetadata.Id] = "f1" },
                    },
                ],
            };
        }), FindingSource.Facts, ledger, facts, NullLogger<LedgerRecordingReviewer>.Instance);

        var result = await wrapper.ReviewAsync(Context(1, "Bitte geben Sie in der Gruppe Bescheid."), default);

        Assert.Equal("Hint", Assert.Single(result.Findings).Metadata![ReviewFindingMetadata.Disposition]);
        Assert.True(Assert.Single(ledger.ReviewFor(1, FindingSource.Facts)!.Findings).CheckPoint);
    }
}
