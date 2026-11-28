using System.Text.Json;
using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Orders;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Tests.EndToEnd.Fakes;
using Geef.Atelier.Tests.Persistence;
using Geef.Atelier.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Geef.Atelier.Tests.EndToEnd.ReviewedEndToEnd;

namespace Geef.Atelier.Tests.EndToEnd;

/// <summary>
/// The path with review rounds over the real wiring (DI, assembler, SDK, orchestrator, event sink, report): what a default run does,
/// call by call, and how the review rounds decide. The models are scripted at the HTTP boundary, so every request the application
/// sends is checked as it leaves.
/// </summary>
[Collection(EndToEndCollection.Name)]
[Trait("Category", "EndToEnd")]
public sealed class ReviewedPathEndToEndTests(PostgresFixture postgres)
{
    private const string User = "e2e-reviewed";

    private const string TimeoutHeader = "x-cli-proxy-timeout-seconds";
    private const string FailoverHeader = "x-cli-proxy-failover";

    [Fact]
    public async Task A_default_run_plans_writes_checks_revises_rechecks_and_ends_with_the_style_edit()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);

        var (orderId, run) = await host.OrderAsync(User);

        var roles = host.Roles();
        Assert.Equal(12, roles.Count);
        Assert.Equal([LlmRole.StrategyAdvisor, LlmRole.Executor], roles.Take(2));
        Assert.Equal(new[] { LlmRole.Other, LlmRole.ReaderReview, LlmRole.RequirementsReview }.Order(), roles.Skip(2).Take(3).Order());
        Assert.Equal([LlmRole.IterationAdvisor, LlmRole.Executor], roles.Skip(5).Take(2));
        Assert.Equal(new[] { LlmRole.Other, LlmRole.ReaderReview, LlmRole.RequirementsReview }.Order(), roles.Skip(7).Take(3).Order());
        Assert.Equal([LlmRole.StyleEditor, LlmRole.Fidelity], roles.Skip(10));
        Assert.Equal(2, host.Llm.Calls.Count(ScriptedLlmEndpoint.IsFactCheckCall));
        Assert.Single(host.Llm.CallsOn(HttpClientNames.LlmStyle));

        var writer = host.WriterCalls();
        Assert.Contains("A copy edit follows that removes filler and stock phrases", writer[0].UserPrompt);
        Assert.Contains("It will be checked against these points:", writer[0].UserPrompt);
        Assert.Contains("an editor decided what to change", writer[1].UserPrompt);
        Assert.Contains("1. [must] Add the missing point of the request in one sentence at the end of the text.", writer[1].UserPrompt);
        Assert.Equal(ScriptedReviewDefaults.ReviewedDraft, writer[1].Document);

        var requirements = host.Llm.CallsFor(LlmRole.RequirementsReview);
        Assert.DoesNotContain("<earlier_findings>", requirements[0].UserPrompt);
        Assert.Contains("<earlier_findings>", requirements[1].UserPrompt);
        Assert.Contains("<changed_passages>", requirements[1].UserPrompt);
        Assert.Contains(ScriptedReviewDefaults.RevisionSentence, requirements[1].UserPrompt);

        Assert.Equal((RunStatus.Completed, (RunOutcome?)RunOutcome.Converged), (run.Status, run.Outcome));
        var iterations = await host.IterationsAsync(run.Id);
        Assert.Equal([("Draft", "first"), ("Revision", "accepted"), ("StylePass", "style_applied")],
            iterations.Select(i => (i.Kind!, i.Decision!)));
        Assert.Equal(ScriptedReviewDefaults.Shorten(iterations[1].ArtifactText), run.FinalText);
        Assert.Equal(iterations[2].ArtifactText, run.FinalText);
        Assert.NotEqual(iterations[1].ArtifactText, run.FinalText);
        Assert.Equal(3, run.DeliveredIteration);
        Assert.Contains("Fireworks", run.ReportJson);

        var report = run.Report();
        Assert.Equal(3, report.SchemaVersion);
        var review = report.Review!;
        Assert.Equal((2, 2, true, ReviewStopReason.Clean), (review.VersionsWritten, review.DeliveredVersion, review.FullyChecked, review.Stop));
        Assert.Equal((StylePassState.Applied, ModelMatrix.StyleEditorModel, "Fireworks", 1),
            (review.Style.State, review.Style.Model, review.Style.Provider!, review.Style.Attempts));
        Assert.True(review.Style.WordsAfter < review.Style.WordsBefore);
        Assert.Empty(review.Open);
        Assert.Equal(12, review.ModelCalls);
        Assert.All(review.Rubric!.Criteria, c => Assert.Equal(CriterionVerdictValues.Met, c.Verdict));
        Assert.Equal(["Automatic checks", "Fact check", "Your rules and the purpose", "A critical first reader"],
            review.Rounds[0].Reviewers.Where(r => r.State == "answered").Select(r => r.Name));

        var result = await host.ResultAsync(orderId, User);
        Assert.Equal(run.FinalText, result.Text);
        Assert.Contains("The text was checked by 4 independent checks; it was revised once and checked again.", result.Checks!.Checked);
        Assert.Contains("2 of 2 points were met by the checked text.", result.Checks.Checked);
        Assert.Contains("Version 2 of 2 was delivered.", result.Checks.Checked);
        Assert.Contains(string.Format(OrderCheckLines.StyleAppliedFormat, review.Style.WordsBefore, review.Style.WordsAfter), result.Checks.Checked);

        var warnings = await host.WarningCodesAsync(run.Id);
        Assert.DoesNotContain(warnings, w => w.StartsWith("style.", StringComparison.Ordinal) || w.StartsWith("advisor.", StringComparison.Ordinal)
            || w.StartsWith("review.", StringComparison.Ordinal));

        var costs = await host.QueryAsync(db => db.IterationActorCosts.AsNoTracking()
            .Where(c => db.Iterations.Any(i => i.Id == c.IterationId && i.RunId == run.Id)).ToListAsync());
        Assert.Equal(3, costs.Count(c => c.ActorType == ActorType.Advisor || c.ActorType == ActorType.StyleEditor));
        Assert.Equal(costs.Sum(c => c.InputTokens + c.OutputTokens), run.TokensTotal);
    }

    [Fact]
    public async Task Every_role_goes_to_its_model_with_its_effort_its_time_limit_and_no_failover_to_another_model()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);

        await host.OrderAsync(User);

        var strategy = Assert.Single(host.Llm.CallsFor(LlmRole.StrategyAdvisor));
        var editor = Assert.Single(host.Llm.CallsFor(LlmRole.IterationAdvisor));
        var requirements = host.Llm.CallsFor(LlmRole.RequirementsReview)[0];
        var reader = host.Llm.CallsFor(LlmRole.ReaderReview)[0];
        var fidelity = Assert.Single(host.Llm.CallsFor(LlmRole.Fidelity));
        var facts = host.Llm.Calls.First(ScriptedLlmEndpoint.IsFactCheckCall);

        void Route(RecordedLlmCall call, ModelSlot slot, string? effort)
        {
            var primary = ModelMatrix.Primary(slot);
            Assert.Equal(primary.Model, call.Model);
            Assert.Contains(primary.Provider == "codex-cli" ? "/v1/codex/" : "/v1/claude/", call.Url);
            Assert.Equal(effort, call.ReasoningEffort());
            Assert.NotNull(call.Header(TimeoutHeader));
            Assert.Equal("same-model", call.Header(FailoverHeader));
        }

        Route(strategy, ModelSlot.StrategicAdvisor, "medium");
        Route(editor, ModelSlot.IterationAdvisor, "medium");
        Route(requirements, ModelSlot.RequirementsReviewer, "low");
        Route(reader, ModelSlot.ReaderReviewer, "low");
        Route(fidelity, ModelSlot.FidelityReviewer, "low");
        Assert.Equal(ModelMatrix.Primary(ModelSlot.FactReviewer).Model, facts.Model);
        Assert.NotNull(facts.Header(TimeoutHeader));
        Assert.Equal("175", strategy.Header(TimeoutHeader));
        Assert.Equal("145", requirements.Header(TimeoutHeader));
    }

    [Fact]
    public async Task Kimi_gets_the_whole_text_with_the_provider_rules_and_nothing_of_the_request_or_the_files()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);
        using var client = await host.CreateSignedInClientAsync(User);
        const string fileMarker = "E2E-REVIEWED-FILE-MARKER-51B2";
        var receipt = await host.UploadSourceAsync(client, "museum-notes.pdf",
            SyntheticDocuments.Pdf(2, page => page == 1 ? $"Opening hours. {fileMarker}" : "More notes."));
        var request = Request + " Internal wish: E2E-REQUEST-MARKER-7734 should never reach the style editor.";

        var submission = await host.SubmitOrderAsync(new SubmitOrderRequest(request, User, OrderEntry.Web,
            [new OrderSourceSelection(receipt.GetProperty("sourceId").GetGuid())]));
        await host.WaitForOrderFinishedAsync(submission.OrderId);
        var run = await host.LatestRunAsync(submission.OrderId);

        Assert.Equal(RunStatus.Completed, run.Status);
        Assert.True(host.Llm.CallsFor(LlmRole.StrategyAdvisor)[0].Carries(fileMarker));
        Assert.True(host.Llm.CallsFor(LlmRole.RequirementsReview)[0].Carries(fileMarker));
        Assert.False(host.Llm.CallsFor(LlmRole.IterationAdvisor)[0].Carries(fileMarker));

        var kimi = Assert.Single(host.Llm.CallsOn(HttpClientNames.LlmStyle));
        Assert.Equal(ModelMatrix.StyleEditorModel, kimi.Model);
        Assert.Equal($"Bearer {ScriptedLlmEndpoint.OpenRouterKey}", kimi.Header("Authorization"));
        var body = kimi.Body();
        Assert.Equal("high", body.GetProperty("reasoning_effort").GetString());
        var provider = body.GetProperty("provider");
        Assert.Equal(new StylePassOptions().EffectiveProviders(), provider.GetProperty("only").EnumerateArray().Select(e => e.GetString()!));
        Assert.True(provider.GetProperty("allow_fallbacks").GetBoolean());
        Assert.True(provider.GetProperty("zdr").GetBoolean());
        Assert.Equal("deny", provider.GetProperty("data_collection").GetString());
        Assert.True(body.GetProperty("usage").GetProperty("include").GetBoolean());
        Assert.InRange(body.GetProperty("max_tokens").GetInt32(), 24_000, 64_000);
        Assert.False(kimi.Carries(fileMarker));
        Assert.False(kimi.Carries("E2E-REQUEST-MARKER-7734"));
        Assert.False(kimi.Carries("museum-notes"));
        var checkedText = (await host.IterationsAsync(run.Id))[^2].ArtifactText;
        Assert.Contains(checkedText.ReplaceLineEndings("\n"), kimi.UserPrompt.ReplaceLineEndings("\n"));
        Assert.Contains("<textsorte>Informationstext</textsorte>", kimi.UserPrompt);
        Assert.StartsWith("# Lektorat", kimi.SystemPrompt);
    }

    [Fact]
    public async Task A_first_version_without_a_finding_is_not_revised_but_still_gets_the_style_edit()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);
        host.Script.Enqueue(ScriptedRole.RequirementsReview, Requirements([Met("C1"), Met("C2")]));

        var (_, run) = await host.OrderAsync(User);

        Assert.Equal(7, host.Llm.Calls.Count);
        Assert.Empty(host.Llm.CallsFor(LlmRole.IterationAdvisor));
        Assert.Equal([("Draft", "first"), ("StylePass", "style_applied")], (await host.IterationsAsync(run.Id)).Select(i => (i.Kind!, i.Decision!)));
        Assert.Equal((RunOutcome?)RunOutcome.Converged, run.Outcome);
        Assert.Contains("The text was checked by 4 independent checks.", (await host.ResultAsync(run.OrderId!.Value, User)).Checks!.Checked);
    }

    [Fact]
    public async Task Notes_alone_lead_to_exactly_one_revision()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);
        host.Script.SetResponder(ScriptedRole.RequirementsReview, _ => Requirements([Met("C1"), Met("C2")]));
        host.Script.Enqueue(ScriptedRole.ReaderReview, ScriptedAnswer.Content(JsonSerializer.Serialize(new ReaderAnswer("partly", "Hm.",
            [new ProposedReaderFinding("gap", FirstSentence, null, "The opening days are not clear.", "Name them.", "medium", null)], []))));

        var (_, run) = await host.OrderAsync(User);

        Assert.Equal(2, host.WriterCalls().Count);
        Assert.Single(host.Llm.CallsFor(LlmRole.IterationAdvisor));
        Assert.Equal((RunOutcome?)RunOutcome.Converged, run.Outcome);
        Assert.Equal(["first", "accepted", "style_applied"], (await host.IterationsAsync(run.Id)).Select(i => i.Decision));
    }

    [Fact]
    public async Task A_note_fixed_only_in_a_version_that_was_not_adopted_stays_listed_as_not_resolved()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);
        host.Script.SetResponder(ScriptedRole.RequirementsReview, _ => Requirements([Met("C1"), Met("C2")]));
        host.Script.SetResponder(ScriptedRole.ReaderReview, call => ScriptedAnswer.Content(JsonSerializer.Serialize(
            call.EarlierIds() is { Count: > 0 } earlier
                ? new ReaderAnswer("partly", "Hm.",
                    [new ProposedReaderFinding("contradiction", ScriptedReviewDefaults.RevisionSentence, FirstSentence, "Both cannot be true.", "Pick one.", "high", null)],
                    [.. earlier.Select(Resolved)])
                : new ReaderAnswer("partly", "Hm.",
                    [new ProposedReaderFinding("gap", FirstSentence, null, "The opening days are not clear.", "Name them.", "medium", null)], []))));

        var (_, run) = await host.OrderAsync(User);

        Assert.Equal(["first", "rejected", "style_applied"], (await host.IterationsAsync(run.Id)).Select(i => i.Decision));
        var review = run.Report().Review!;
        Assert.Contains(review.NotResolved, p => p.Problem == "The opening days are not clear.");
        Assert.NotEqual(OrderCheckLines.ToReviewNothing, (await host.ResultAsync(run.OrderId!.Value, User)).Checks!.ToReview);
    }

    [Fact]
    public async Task A_criterion_with_an_open_blocking_point_is_not_reported_as_met()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);
        host.Script.Enqueue(ScriptedRole.Writer, ScriptedAnswer.Content(ScriptedReviewDefaults.ReviewedDraft),
            ScriptedAnswer.Content(ScriptedReviewDefaults.ReviewedDraft + "\n\n" + ScriptedReviewDefaults.RevisionSentence));
        host.Script.SetResponder(ScriptedRole.RequirementsReview, call => call.UserPrompt.Contains("<changed_passages>", StringComparison.Ordinal)
            ? ScriptedAnswer.Content(JsonSerializer.Serialize(new RequirementsAnswer(
                [Met("C1"), new ProposedVerdict("C2", "violated", null, FirstSentence, null, "It says too little.")], [], [], [])))
            : Requirements([Met("C1"), Met("C2")]));
        host.Script.Enqueue(ScriptedRole.ReaderReview, ScriptedAnswer.Content(JsonSerializer.Serialize(new ReaderAnswer("partly", "Hm.",
            [new ProposedReaderFinding("gap", FirstSentence, null, "The opening days are not clear.", "Name them.", "medium", null)], []))));

        var (_, run) = await host.OrderAsync(User);

        var review = run.Report().Review!;
        Assert.Contains(review.Open, p => p.CriterionId == "C2");
        Assert.Equal(CriterionVerdictValues.Violated, review.Rubric!.Criteria.Single(c => c.Id == "C2").Verdict);
    }

    [Fact]
    public async Task A_revision_that_breaks_a_check_is_repaired_and_the_repair_is_accepted()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);
        const string request = "Write a short information text about the harbour museum for its weekend visitors, at most 60 words. "
            + "Please also cover what visitors should bring for the guided tour.";
        var tooLong = ScriptedReviewDefaults.ReviewedDraft + "\n\n" + string.Join(' ', Enumerable.Repeat("Bring water along.", 12)) + "\n\n"
            + ScriptedReviewDefaults.RevisionSentence;
        var repaired = ScriptedReviewDefaults.ReviewedDraft + "\n\n" + ScriptedReviewDefaults.RevisionSentence;
        host.Script.Enqueue(ScriptedRole.Writer, ScriptedAnswer.Content(ScriptedReviewDefaults.ReviewedDraft),
            ScriptedAnswer.Content(tooLong), ScriptedAnswer.Content(repaired));

        var (_, run) = await host.OrderAsync(User, request);

        var writer = host.WriterCalls();
        Assert.Equal(3, writer.Count);
        Assert.Contains("It fixed some things and broke others.", writer[2].UserPrompt);
        Assert.Equal(tooLong, writer[2].Document);
        Assert.Single(host.Llm.CallsFor(LlmRole.IterationAdvisor));
        Assert.Equal([("Draft", "first"), ("Revision", "repair"), ("Repair", "accepted"), ("StylePass", "style_applied")],
            (await host.IterationsAsync(run.Id)).Select(i => (i.Kind!, i.Decision!)));
        Assert.Equal((RunOutcome?)RunOutcome.Converged, run.Outcome);
        Assert.Equal(3, run.Report().Review!.DeliveredVersion);
    }

    [Fact]
    public async Task A_repair_that_breaks_again_keeps_the_best_version_and_delivers_it_with_open_points_after_the_style_edit()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);
        const string request = "Write a short information text about the harbour museum for its weekend visitors, at most 60 words. "
            + "Please also cover what visitors should bring for the guided tour.";
        string TooLong(string word) => ScriptedReviewDefaults.ReviewedDraft + "\n\n" + string.Join(' ', Enumerable.Repeat($"Bring {word} along.", 12));
        host.Script.Enqueue(ScriptedRole.Writer, ScriptedAnswer.Content(ScriptedReviewDefaults.ReviewedDraft),
            ScriptedAnswer.Content(TooLong("water")), ScriptedAnswer.Content(TooLong("coffee")),
            ScriptedAnswer.Content(ScriptedReviewDefaults.ReviewedDraft), ScriptedAnswer.Content(ScriptedReviewDefaults.ReviewedDraft));
        host.Script.SetResponder(ScriptedRole.RequirementsReview, call => call.EarlierIds() is { Count: > 0 } earlier
            ? Requirements([Met("C1"), Violated("C2", "the closing point")], [.. earlier.Select(id => StillThere(id, "the closing point"))])
            : null);

        var (_, run) = await host.OrderAsync(User, request);

        Assert.Equal(5, host.WriterCalls().Count);
        var iterations = await host.IterationsAsync(run.Id);
        Assert.Equal(["first", "repair", "rejected", "unchanged", "style_applied"], iterations.Select(i => i.Decision));
        Assert.Equal((RunStatus.Failed, (RunOutcome?)RunOutcome.DeliveredWithOpenPoints), (run.Status, run.Outcome));
        Assert.Equal("Some points were still open after the last revision.", run.ErrorMessage);
        Assert.Equal(ScriptedReviewDefaults.Shorten(ScriptedReviewDefaults.ReviewedDraft), run.FinalText);
        Assert.Equal(5, run.DeliveredIteration);
        var review = run.Report().Review!;
        Assert.Equal((ReviewStopReason.MaxVersions, 1, 4), (review.Stop, review.DeliveredVersion, review.VersionsWritten));
        Assert.Contains(review.Open, p => p.CriterionId == "C2");
        var result = await host.ResultAsync(run.OrderId!.Value, User);
        Assert.Contains("1 of 2 points were met by the checked text.", result.Checks!.Checked);
        Assert.Equal(OrderCheckLines.ToReviewReviewOpen, result.Checks.ToReview);
    }

    [Fact]
    public async Task Two_revisions_in_a_row_that_fix_nothing_end_the_rounds_and_the_finalizer_delivers_the_best_version()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);
        host.Script.SetResponder(ScriptedRole.RequirementsReview, call => call.EarlierIds() is { Count: > 0 } earlier
            ? Requirements([Met("C1"), Violated("C2", "the closing point")], [.. earlier.Select(id => StillThere(id, "the closing point"))])
            : null);

        var (_, run) = await host.OrderAsync(User);

        var iterations = await host.IterationsAsync(run.Id);
        Assert.Equal(["first", "rejected", "rejected", "style_applied"], iterations.Select(i => i.Decision));
        Assert.Contains("<last_revision>", host.Llm.CallsFor(LlmRole.IterationAdvisor)[1].UserPrompt);
        Assert.Equal((RunStatus.Failed, (RunOutcome?)RunOutcome.DeliveredWithOpenPoints), (run.Status, run.Outcome));
        Assert.Equal("Two revisions in a row did not improve the text, so the best version so far was kept.", run.ErrorMessage);
        Assert.Equal(ScriptedReviewDefaults.Shorten(iterations[0].ArtifactText), run.FinalText);
        Assert.Equal(4, run.DeliveredIteration);
        Assert.Equal(ReviewStopReason.NoProgress, run.Report().Review!.Stop);
        Assert.DoesNotContain(run.FinalText!, iterations[1].ArtifactText);
    }

    [Fact]
    public async Task A_fact_check_point_in_report_mode_goes_to_the_writer_exactly_once()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);
        const string claim = "Tickets are sold at the small desk next to the entrance.";
        host.Script.SetResponder(ScriptedRole.FactCheck, _ => ScriptedAnswer.Content(FactFindings((claim, "The request names no ticket desk."))));
        host.Script.SetResponder(ScriptedRole.RequirementsReview, _ => Requirements([Met("C1"), Met("C2")]));

        var (_, run) = await host.OrderAsync(User);

        var writer = host.WriterCalls();
        Assert.Equal(2, writer.Count);
        Assert.Contains($"Check this passage against the request and the files: \"{claim}\"", writer[1].UserPrompt);
        Assert.Single(host.Llm.CallsFor(LlmRole.IterationAdvisor));
        Assert.Equal((RunOutcome?)RunOutcome.Converged, run.Outcome);
        Assert.Equal(claim, Assert.Single(run.Report().FactCheck!.Open).TextQuote);
        var kimi = Assert.Single(host.Llm.CallsOn(HttpClientNames.LlmStyle));
        Assert.Contains("Diese Passagen bleiben wörtlich oder entfallen ganz", kimi.UserPrompt);
    }

    [Fact]
    public async Task A_blocking_point_the_editor_thinks_wrong_goes_to_the_writer_to_check_first()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);
        host.Script.Enqueue(ScriptedRole.IterationAdvisor, ScriptedAnswer.Content(JsonSerializer.Serialize(
            new ProposedPlan("Looks fine.", [], [], [new ProposedPlanDiscard("F1", "not_worth_a_change", "It is there.")], "same"))));

        await host.OrderAsync(User);

        Assert.Contains("Check first, then decide:\n- A reviewer says:", host.WriterCalls()[1].UserPrompt.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task Four_versions_are_the_most_a_run_writes()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);
        host.Script.SetResponder(ScriptedRole.RequirementsReview, call =>
        {
            var earlier = call.EarlierIds();
            if (earlier.Count == 0)
                return Requirements([Violated("C1", "the first point"), Violated("C2", "the second point")]);
            var version = call.UserPrompt.Split("closing remark").Length + call.UserPrompt.Split("final remark").Length
                + call.UserPrompt.Split("last remark").Length - 3;
            return version % 2 == 0
                ? Requirements([Violated("C1", "the first point"), Met("C2")], [Resolved(earlier[^1])])
                : Requirements([Met("C1"), Violated("C2", "the second point")], [Resolved(earlier[0])]);
        });

        var (_, run) = await host.OrderAsync(User);

        Assert.Equal(4, host.WriterCalls().Count);
        Assert.Equal((RunOutcome?)RunOutcome.DeliveredWithOpenPoints, run.Outcome);
        Assert.Equal("Some points were still open after the last revision.", run.ErrorMessage);
        var review = run.Report().Review!;
        Assert.Equal((4, ReviewStopReason.MaxVersions), (review.VersionsWritten, review.Stop));
        Assert.Single(host.Llm.CallsOn(HttpClientNames.LlmStyle));
        Assert.True(host.Llm.Calls.Count <= 22, host.Llm.Describe());
    }

    [Fact]
    public async Task The_call_cap_ends_the_revisions_but_keeps_calls_for_the_style_edit()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User,
            services => services.PostConfigure<ReviewOptions>(o => o.MaxModelCalls = 12));

        var (_, run) = await host.OrderAsync(User);

        Assert.Single(host.WriterCalls());
        Assert.Single(host.Llm.CallsOn(HttpClientNames.LlmStyle));
        Assert.Single(host.Llm.CallsFor(LlmRole.Fidelity));
        Assert.Equal((RunOutcome?)RunOutcome.DeliveredWithOpenPoints, run.Outcome);
        Assert.Equal("The time or work limit was reached before all open points were resolved.", run.ErrorMessage);
        Assert.Equal((ReviewStopReason.Budget, StylePassState.Applied), (run.Report().Review!.Stop, run.Report().Review!.Style.State));
    }

    [Fact]
    public async Task The_input_cap_ends_the_revisions_and_still_lets_the_style_edit_run()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User,
            services => services.PostConfigure<ReviewOptions>(o => o.MaxInputCharsPerRun = 20_000));

        var (_, run) = await host.OrderAsync(User);

        Assert.Single(host.WriterCalls());
        Assert.Empty(host.Llm.CallsFor(LlmRole.IterationAdvisor));
        Assert.Single(host.Llm.CallsOn(HttpClientNames.LlmStyle));
        Assert.Single(host.Llm.CallsFor(LlmRole.Fidelity));
        var review = run.Report().Review!;
        Assert.Equal((ReviewStopReason.Budget, StylePassState.Applied), (review.Stop, review.Style.State));
        Assert.True(review.InputChars > 20_000);
    }

    [Fact]
    public async Task A_run_time_limit_without_room_for_a_revision_goes_straight_to_the_style_edit()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User,
            services => services.PostConfigure<ReviewOptions>(o => o.RunTimeLimit = TimeSpan.FromMinutes(21)));

        var (_, run) = await host.OrderAsync(User);

        Assert.Single(host.WriterCalls());
        Assert.Empty(host.Llm.CallsFor(LlmRole.IterationAdvisor));
        Assert.Equal(ReviewStopReason.Budget, run.Report().Review!.Stop);
        Assert.Single(host.Llm.CallsOn(HttpClientNames.LlmStyle));
    }

    [Fact]
    public async Task A_run_converges_only_when_enough_reviewers_answered()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);
        host.Script.SetResponder(ScriptedRole.RequirementsReview, _ => ScriptedAnswer.Error(500));

        var (_, run) = await host.OrderAsync(User);

        Assert.Equal((RunOutcome?)RunOutcome.DeliveredWithOpenPoints, run.Outcome);
        Assert.Equal("Not all checks could be carried out, so this text counts as not fully checked.", run.ErrorMessage);
        Assert.False(run.Report().Review!.FullyChecked);
        var warnings = await host.WarningCodesAsync(run.Id);
        Assert.Contains(RunWarningCodes.ReviewerFailed, warnings);
        Assert.Contains(RunWarningCodes.NotFullyChecked, warnings);
        Assert.Contains(OrderCheckLines.ReviewNotFullyChecked, (await host.ResultAsync(run.OrderId!.Value, User)).Checks!.Checked);
        Assert.Single(host.Llm.CallsOn(HttpClientNames.LlmStyle));
    }
}
