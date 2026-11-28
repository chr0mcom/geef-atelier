using Geef.Atelier.Application.Orders;
using Geef.Atelier.Application.Security;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Orders;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Infrastructure.Pipeline.Direct;
using Geef.Atelier.Tests.EndToEnd.Fakes;
using Geef.Atelier.Tests.Persistence;
using Microsoft.Extensions.DependencyInjection;
using static Geef.Atelier.Tests.EndToEnd.ReviewedEndToEnd;

namespace Geef.Atelier.Tests.EndToEnd;

/// <summary>
/// Every role of the path with review rounds fails over the real wiring: no failure becomes a finding, every one that matters is told
/// to the person, a version that was written is always delivered, and the style edit is never used unchecked or skipped without a
/// word.
/// </summary>
[Collection(EndToEndCollection.Name)]
[Trait("Category", "EndToEnd")]
public sealed class ReviewedOutageEndToEndTests(PostgresFixture postgres)
{
    private const string User = "e2e-reviewed-outage";

    private static readonly TimeSpan Short = TimeSpan.FromSeconds(1);

    private static Task<AtelierEndToEndHost> StartAsync(PostgresFixture postgres, Action<IServiceCollection>? configure = null) =>
        ReviewedEndToEnd.StartAsync(postgres, User, configure);

    private static string Shortened(string text) => ScriptedReviewDefaults.Shorten(text);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failed_planning_step_leaves_the_substitute_standard_and_every_round_still_runs(bool hangs)
    {
        await using var host = await StartAsync(postgres, services => services.PostConfigure<ReviewOptions>(o =>
        {
            o.AdvisorTimeout = Short;
            o.AdvisorFallbackTimeout = Short;
        }));
        var answer = hangs ? ScriptedAnswer.Hang() : ScriptedAnswer.Error(502);
        host.Script.Enqueue(ScriptedRole.StrategyAdvisor, answer, answer);

        var (_, run) = await host.OrderAsync(User);

        var strategy = host.Llm.CallsFor(LlmRole.StrategyAdvisor);
        Assert.Equal(2, strategy.Count);
        Assert.Contains("/v1/claude/", strategy[0].Url);
        Assert.Contains("/v1/codex/", strategy[1].Url);
        Assert.Contains(RunWarningCodes.AdvisorPlanFailed, await host.WarningCodesAsync(run.Id));
        Assert.Equal(RubricOrigin.Fallback, run.Report().Review!.Rubric!.Origin);
        Assert.Single(host.Llm.CallsFor(LlmRole.RequirementsReview));
        Assert.Single(host.Llm.CallsOn(HttpClientNames.LlmStyle));
        Assert.Equal(RunStatus.Completed, run.Status);
    }

    [Fact]
    public async Task A_failed_editing_step_passes_only_the_clear_problems_to_the_writer()
    {
        await using var host = await StartAsync(postgres);
        host.Script.Enqueue(ScriptedRole.IterationAdvisor, ScriptedAnswer.Error(502), ScriptedAnswer.Content("no json at all"));

        var (_, run) = await host.OrderAsync(User);

        Assert.Equal(2, host.Llm.CallsFor(LlmRole.IterationAdvisor).Count);
        Assert.Contains(RunWarningCodes.AdvisorEditFailed, await host.WarningCodesAsync(run.Id));
        var revision = host.WriterCalls()[1];
        Assert.Contains("1. [must] The text stops before it gets there. Missing:", revision.UserPrompt);
        Assert.DoesNotContain("What is wrong overall", revision.UserPrompt);
        Assert.Equal((RunOutcome?)RunOutcome.Converged, run.Outcome);
    }

    [Theory]
    [InlineData("error")]
    [InlineData("hang")]
    [InlineData("empty")]
    public async Task A_revision_that_cannot_be_written_keeps_the_best_version_which_still_gets_the_style_edit(string how)
    {
        await using var host = await StartAsync(postgres, services => services.PostConfigure<ReviewOptions>(o =>
        {
            if (how == "hang")
                o.WriterRevisionTimeLimit = Short;
        }));
        host.Script.Enqueue(ScriptedRole.Writer, ScriptedAnswer.Content(ScriptedReviewDefaults.ReviewedDraft));
        var failure = how switch
        {
            "error" => ScriptedAnswer.Error(503, LlmApiError.BackendUnavailableCode),
            "hang" => ScriptedAnswer.Hang(),
            _ => ScriptedAnswer.Content(""),
        };
        host.Script.Enqueue(ScriptedRole.Writer, failure, failure);

        var (_, run) = await host.OrderAsync(User);

        Assert.Contains(RunWarningCodes.RevisionFailed, await host.WarningCodesAsync(run.Id));
        Assert.Equal((RunStatus.Failed, (RunOutcome?)RunOutcome.DeliveredWithOpenPoints), (run.Status, run.Outcome));
        Assert.Equal("The time or work limit was reached before all open points were resolved.", run.ErrorMessage);
        Assert.Equal(Shortened(ScriptedReviewDefaults.ReviewedDraft), run.FinalText);
        Assert.Equal(["first", "unchanged", "style_applied"], (await host.IterationsAsync(run.Id)).Select(i => i.Decision));
        Assert.Single(host.Llm.CallsFor(LlmRole.RequirementsReview));
        Assert.Equal(ReviewStopReason.RevisionFailed, run.Report().Review!.Stop);
        Assert.Contains("The text was checked by 4 independent checks.", (await host.ResultAsync(run.OrderId!.Value, User)).Checks!.Checked);
    }

    [Fact]
    public async Task A_first_draft_that_cannot_be_written_fails_the_run_as_before()
    {
        await using var host = await StartAsync(postgres);
        host.Script.Enqueue(ScriptedRole.Writer, ScriptedAnswer.Error(503, LlmApiError.BackendUnavailableCode));

        var (_, run) = await host.OrderAsync(User);

        Assert.Equal((RunStatus.Failed, (RunOutcome?)RunOutcome.Failed), (run.Status, run.Outcome));
        Assert.Equal(DirectPathException.WritingServiceBusy, run.ErrorMessage);
        Assert.Empty(host.Llm.CallsOn(HttpClientNames.LlmStyle));
    }

    [Theory]
    [InlineData("queue")]
    [InlineData("refusal")]
    [InlineData("unusable")]
    public async Task A_reviewer_whose_first_provider_cannot_answer_is_asked_at_the_other_one_once(string how)
    {
        await using var host = await StartAsync(postgres);
        host.Script.Enqueue(ScriptedRole.RequirementsReview, how switch
        {
            "queue" => ScriptedAnswer.QueueTimeout(),
            "refusal" => ScriptedAnswer.Refusal(),
            _ => ScriptedAnswer.Content("{\"verdicts\": 3}"),
        });

        var (_, run) = await host.OrderAsync(User);

        var calls = host.Llm.CallsFor(LlmRole.RequirementsReview);
        Assert.Equal(3, calls.Count);
        Assert.Contains("/v1/codex/", calls[0].Url);
        Assert.Contains("/v1/claude/", calls[1].Url);
        Assert.Equal((RunOutcome?)RunOutcome.Converged, run.Outcome);
        Assert.DoesNotContain(RunWarningCodes.ReviewerFailed, await host.WarningCodesAsync(run.Id));
    }

    [Theory]
    [InlineData("reader")]
    [InlineData("facts")]
    public async Task A_reviewer_that_fails_at_both_providers_is_left_out_and_told_and_the_others_decide(string role)
    {
        await using var host = await StartAsync(postgres);
        var scripted = role == "reader" ? ScriptedRole.ReaderReview : ScriptedRole.FactCheck;
        host.Script.Enqueue(scripted, ScriptedAnswer.Error(502, LlmApiError.BackendUnavailableCode),
            ScriptedAnswer.Error(502, LlmApiError.BackendUnavailableCode));

        var (_, run) = await host.OrderAsync(User);

        Assert.Equal((RunOutcome?)RunOutcome.Converged, run.Outcome);
        Assert.Contains(RunWarningCodes.ReviewerFailed, await host.WarningCodesAsync(run.Id));
        var first = run.Report().Review!.Rounds[0].Reviewers;
        Assert.Equal("failed", first.Single(r => r.Name == (role == "reader" ? "A critical first reader" : "Fact check")).State);
        Assert.DoesNotContain(await host.FindingsAsync(run.Id), f => f.ReviewerName == (role == "reader" ? "reader-review" : "source-fact-check")
            && f.Disposition == "Blocking");
    }

    [Fact]
    public async Task A_reviewer_that_fails_in_the_recheck_gets_a_third_attempt_and_the_revision_stays_unconfirmed_without_it()
    {
        await using var host = await StartAsync(postgres);
        host.Script.Enqueue(ScriptedRole.RequirementsReview, ScriptedAnswer.Content(ScriptedReviewDefaults.Requirements(
            "<criteria>\nC1 [asked for] a\nC2 [asked for] b\n</criteria>\n<text>\n" + ScriptedReviewDefaults.ReviewedDraft + "\n</text>")),
            ScriptedAnswer.Error(500), ScriptedAnswer.Error(500), ScriptedAnswer.Error(500));

        var (_, run) = await host.OrderAsync(User);

        var calls = host.Llm.CallsFor(LlmRole.RequirementsReview);
        Assert.Equal(4, calls.Count);
        Assert.Equal(["codex", "codex", "claude", "codex"], calls.Select(c => c.Url.Contains("/codex/") ? "codex" : "claude"));
        Assert.Equal(["first", "unconfirmed", "style_applied"], (await host.IterationsAsync(run.Id)).Select(i => i.Decision));
        Assert.Contains(RunWarningCodes.NotRechecked, await host.WarningCodesAsync(run.Id));
        Assert.Equal((RunOutcome?)RunOutcome.DeliveredWithOpenPoints, run.Outcome);
        Assert.Equal("Not all checks could be carried out, so this text counts as not fully checked.", run.ErrorMessage);
        Assert.Equal(Shortened(ScriptedReviewDefaults.ReviewedDraft), run.FinalText);
        var result = await host.ResultAsync(run.OrderId!.Value, User);
        Assert.Contains("The text was checked by 4 independent checks; it was revised once.", result.Checks!.Checked);
        Assert.Contains("Version 1 of 2 was delivered.", result.Checks.Checked);
    }

    [Fact]
    public async Task A_third_attempt_that_answers_lets_the_revision_be_accepted()
    {
        await using var host = await StartAsync(postgres);
        var calls = 0;
        host.Script.SetResponder(ScriptedRole.RequirementsReview, _ => Interlocked.Increment(ref calls) is 2 or 3
            ? ScriptedAnswer.Error(500)
            : null);

        var (_, run) = await host.OrderAsync(User);

        Assert.Equal(4, host.Llm.CallsFor(LlmRole.RequirementsReview).Count);
        Assert.Equal(["first", "accepted", "style_applied"], (await host.IterationsAsync(run.Id)).Select(i => i.Decision));
        Assert.Equal((RunOutcome?)RunOutcome.Converged, run.Outcome);
        Assert.DoesNotContain(RunWarningCodes.ReviewerFailed, await host.WarningCodesAsync(run.Id));
    }

    [Fact]
    public async Task An_edit_that_cannot_be_compared_is_not_used()
    {
        await using var host = await StartAsync(postgres);
        host.Script.Enqueue(ScriptedRole.Fidelity, ScriptedAnswer.Error(502), ScriptedAnswer.Error(502));

        var (_, run) = await host.OrderAsync(User);

        Assert.Equal(2, host.Llm.CallsFor(LlmRole.Fidelity).Count);
        Assert.Single(host.Llm.CallsOn(HttpClientNames.LlmStyle));
        await AssertStyleNotApplied(host, run, StylePassReasons.Unverified, RunWarningCodes.StyleUnverified, OrderCheckLines.StyleReasonUnverified);
    }

    [Theory]
    [InlineData("down")]
    [InlineData("unreadable")]
    [InlineData("hang")]
    public async Task OpenRouter_without_a_usable_answer_gets_exactly_one_request_per_attempt_and_the_edit_is_not_applied(string how)
    {
        await using var host = await StartAsync(postgres, services => services.PostConfigure<StylePassOptions>(o =>
        {
            if (how != "hang")
                return;
            o.BaseTimeout = Short;
            o.TimeoutPer1000Chars = TimeSpan.Zero;
            o.MaxTimeout = Short;
        }));
        var answer = how switch
        {
            "down" => ScriptedAnswer.Error(503, "no_provider"),
            "unreadable" => ScriptedAnswer.Content("Here is the edited text without the expected form."),
            _ => ScriptedAnswer.Hang(),
        };
        host.Script.Enqueue(ScriptedRole.StyleEditor, answer, answer);

        var (_, run) = await host.OrderAsync(User);

        Assert.Equal(2, host.Llm.CallsOn(HttpClientNames.LlmStyle).Count);
        Assert.Empty(host.Llm.CallsFor(LlmRole.Fidelity));
        Assert.Equal(["first", "accepted", "style_not_used", "style_not_used"], (await host.IterationsAsync(run.Id)).Select(i => i.Decision));
        await AssertStyleNotApplied(host, run, StylePassReasons.Service, RunWarningCodes.StyleNotApplied, OrderCheckLines.StyleReasonService);
    }

    [Fact]
    public async Task A_second_attempt_after_a_service_failure_can_still_apply_the_edit()
    {
        await using var host = await StartAsync(postgres);
        host.Script.Enqueue(ScriptedRole.StyleEditor, ScriptedAnswer.Error(502));

        var (_, run) = await host.OrderAsync(User);

        var kimi = host.Llm.CallsOn(HttpClientNames.LlmStyle);
        Assert.Equal(2, kimi.Count);
        Assert.Equal(kimi[0].UserPrompt, kimi[1].UserPrompt);
        Assert.Equal(StylePassState.Applied, run.Report().Review!.Style.State);
        Assert.DoesNotContain(await host.WarningCodesAsync(run.Id), w => w.StartsWith("style.", StringComparison.Ordinal));
        Assert.Equal(4, run.DeliveredIteration);
    }

    [Fact]
    public async Task Without_credit_there_is_no_second_attempt_and_the_person_is_told()
    {
        await using var host = await StartAsync(postgres);
        host.Script.Enqueue(ScriptedRole.StyleEditor, ScriptedAnswer.PaymentRequired());

        var (_, run) = await host.OrderAsync(User);

        Assert.Single(host.Llm.CallsOn(HttpClientNames.LlmStyle));
        await AssertStyleNotApplied(host, run, StylePassReasons.Credit, RunWarningCodes.StyleNoCredit, OrderCheckLines.StyleReasonCredit);
    }

    [Fact]
    public async Task Without_the_key_the_run_ends_after_the_checks_and_says_so()
    {
        await using var host = await StartAsync(postgres, services => services.AddSingleton<IEnvReferencePolicy>(new NoOpenRouterKey()));

        var (_, run) = await host.OrderAsync(User);

        Assert.Empty(host.Llm.CallsOn(HttpClientNames.LlmStyle));
        Assert.Empty(host.Llm.CallsFor(LlmRole.Fidelity));
        Assert.DoesNotContain("A copy edit follows", host.WriterCalls()[0].UserPrompt);
        Assert.Equal(2, host.WriterCalls().Count);
        Assert.Equal(["first", "accepted"], (await host.IterationsAsync(run.Id)).Select(i => i.Decision));
        await AssertStyleNotApplied(host, run, StylePassReasons.NotConfigured, RunWarningCodes.StyleNotConfigured,
            OrderCheckLines.StyleReasonNotConfigured);
    }

    private static async Task AssertStyleNotApplied(AtelierEndToEndHost host, RunEntity run, string reason, string warning, string sentence)
    {
        var style = run.Report().Review!.Style;
        Assert.Equal((StylePassState.NotApplied, reason), (style.State, style.Reason));
        Assert.Contains(warning, await host.WarningCodesAsync(run.Id));
        Assert.Equal((RunStatus.Completed, (RunOutcome?)RunOutcome.Converged), (run.Status, run.Outcome));
        var checkedText = (await host.IterationsAsync(run.Id)).Last(i => i.Decision is "first" or "accepted");
        Assert.Equal(checkedText.ArtifactText, run.FinalText);
        Assert.Equal(checkedText.IterationNumber, run.DeliveredIteration);
        var result = await host.ResultAsync(run.OrderId!.Value, User);
        Assert.Contains(string.Format(OrderCheckLines.StyleNotUsedFormat, sentence), result.Checks!.Checked);
    }

    private sealed class NoOpenRouterKey : IEnvReferencePolicy
    {
        public bool IsAllowed(string? name) => true;

        public void EnsureAllowed(string? name, string field)
        {
        }

        public string? Read(string? name, string usage) => null;
    }
}
