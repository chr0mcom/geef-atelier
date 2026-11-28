using System.Text.Json;
using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Tests.EndToEnd.Fakes;
using Geef.Atelier.Tests.Persistence;
using Microsoft.Extensions.DependencyInjection;
using static Geef.Atelier.Tests.EndToEnd.ReviewedEndToEnd;

namespace Geef.Atelier.Tests.EndToEnd;

/// <summary>
/// The final style edit over the real wiring: sections that fall back, violations of the whole text with a second attempt, an
/// unchanged answer, what the comparison finds, protected passages, a plan with nothing to change and the style edit switched off.
/// </summary>
[Collection(EndToEndCollection.Name)]
[Trait("Category", "EndToEnd")]
public sealed class ReviewedStyleEditEndToEndTests(PostgresFixture postgres)
{
    private const string User = "e2e-reviewed-style";

    private const string TwoSections =
        "## Visiting\n\nThe harbour museum welcomes visitors every weekend morning. It should be noted that the guided tour begins at the old "
        + "lighthouse gate. Needless to say, our volunteers are very happy to answer your questions. Tickets are sold at the small desk "
        + "next to the entrance.\n\n## Prices\n\nIt is worth mentioning that a ticket costs 12 euros.";

    private static Task<AtelierEndToEndHost> StartAsync(PostgresFixture postgres, Action<IServiceCollection>? configure = null) =>
        ReviewedEndToEnd.StartAsync(postgres, User, configure);

    private static void AllMet(AtelierEndToEndHost host) =>
        host.Script.SetResponder(ScriptedRole.RequirementsReview, _ => Requirements([Met("C1"), Met("C2")]));

    private static ScriptedAnswer Edited(string text) => ScriptedAnswer.Content(ScriptedReviewDefaults.StyleResponse(text));

    private static string Difference(int part, string kind, string? original = null, string? edited = null, string? criterion = null,
        string? missing = null) =>
        JsonSerializer.Serialize(new FidelityAnswer(
            [new FidelityDifference(part, kind, original, edited, null, null, criterion, missing, "It differs.")]));

    [Fact]
    public async Task An_edit_just_below_a_stated_range_but_within_its_tolerance_is_not_used()
    {
        await using var host = await StartAsync(postgres);
        AllMet(host);
        var edited = ScriptedReviewDefaults.Shorten(ScriptedReviewDefaults.ReviewedDraft);
        var minimum = DraftCheckEvaluator.CountWords(edited) + 1;
        Assert.True(DraftCheckEvaluator.CountWords(ScriptedReviewDefaults.ReviewedDraft) >= minimum);
        var request = $"Write a short information text for the weekend visitors of the harbour museum, between {minimum} and 90 words. "
            + "Please also cover what visitors should bring for the guided tour.";
        Assert.True(DraftCheckEvaluator.AcceptedBounds(new LengthConstraint(LengthUnit.Words, minimum, 90, "q")).Low < minimum);
        host.Script.Enqueue(ScriptedRole.Writer, ScriptedAnswer.Content(ScriptedReviewDefaults.ReviewedDraft));
        host.Script.Enqueue(ScriptedRole.StyleEditor, Edited(edited), Edited(edited));

        var (_, run) = await host.OrderAsync(User, request);

        Assert.Equal((LengthKind.Range, (int?)minimum), (run.Report().Constraints.Length!.Kind, run.Report().Constraints.Length!.Min));
        var kimi = host.Llm.CallsOn(HttpClientNames.LlmStyle);
        Assert.Equal(2, kimi.Count);
        Assert.Contains($"Der überarbeitete Text hat mindestens {minimum} und höchstens 90. {StylePassEnvelope.LiteralLengthNote}", kimi[0].UserPrompt);
        Assert.Contains($"- Diese Vorgabe bleibt erfüllt: Länge des ganzen Textes: mindestens {minimum} und höchstens 90 Wörter.", kimi[1].UserPrompt);
        Assert.Equal(ScriptedReviewDefaults.ReviewedDraft, run.FinalText);
        Assert.Equal((StylePassState.NotApplied, StylePassReasons.Rejected),
            (run.Report().Review!.Style.State, run.Report().Review!.Style.Reason));
        Assert.Contains(RunWarningCodes.StyleRejected, await host.WarningCodesAsync(run.Id));
    }

    [Fact]
    public async Task A_section_that_changes_a_figure_falls_back_and_the_rest_of_the_edit_is_used()
    {
        await using var host = await StartAsync(postgres);
        AllMet(host);
        host.Script.Enqueue(ScriptedRole.Writer, ScriptedAnswer.Content(TwoSections));
        host.Script.Enqueue(ScriptedRole.StyleEditor,
            Edited(ScriptedReviewDefaults.Shorten(TwoSections).Replace("12 euros", "13 euros", StringComparison.Ordinal)));

        var (_, run) = await host.OrderAsync(User);

        var shortened = ScriptedReviewDefaults.Shorten(TwoSections);
        var expected = shortened[..shortened.IndexOf("## Prices", StringComparison.Ordinal)]
            + "## Prices\n\nIt is worth mentioning that a ticket costs 12 euros.";
        Assert.Equal(expected.ReplaceLineEndings("\n"), run.FinalText!.ReplaceLineEndings("\n"));
        Assert.Single(host.Llm.CallsOn(HttpClientNames.LlmStyle));
        Assert.Equal(["first", "style_partly"], (await host.IterationsAsync(run.Id)).Select(i => i.Decision));
        Assert.Equal(2, run.DeliveredIteration);
        Assert.Contains("13 euros", (await host.IterationsAsync(run.Id))[1].ArtifactText);
        var report = run.Report();
        Assert.Equal((StylePassState.PartlyApplied, 2, 1),
            (report.Review!.Style.State, report.Review.Style.Sections, report.Review.Style.SectionsReverted));
        Assert.Contains(report.Review.Style.Violations, v => v.Category == StyleViolationCategories.Number);
        Assert.Contains(RunWarningCodes.StylePartlyApplied, await host.WarningCodesAsync(run.Id));
        Assert.Equal((RunOutcome?)RunOutcome.Converged, run.Outcome);
        Assert.Contains(string.Format(OrderCheckLines.StylePartlyAppliedFormat, report.Review.Style.WordsBefore, report.Review.Style.WordsAfter),
            (await host.ResultAsync(run.OrderId!.Value, User)).Checks!.Checked);
    }

    [Fact]
    public async Task A_violation_of_the_whole_text_gets_a_second_attempt_with_its_conditions_and_then_the_edit_is_not_applied()
    {
        await using var host = await StartAsync(postgres);
        AllMet(host);
        const string request = "Write a short information text about the harbour museum for its weekend visitors, at least 40 words. "
            + "Please also cover what visitors should bring for the guided tour.";
        var cut = "The harbour museum welcomes visitors every weekend morning. The guided tour begins at the old lighthouse gate.";
        host.Script.Enqueue(ScriptedRole.Writer, ScriptedAnswer.Content(ScriptedReviewDefaults.ReviewedDraft));
        host.Script.Enqueue(ScriptedRole.StyleEditor, Edited(cut), Edited(cut));

        var (_, run) = await host.OrderWithMarkersAsync(User, request);

        var kimi = host.Llm.CallsOn(HttpClientNames.LlmStyle);
        Assert.Equal(2, kimi.Count);
        host.AssertStyleRequestsArePrivate();
        Assert.Contains("- Länge: Der Text hat jetzt", kimi[0].UserPrompt);
        Assert.Contains("- Diese Vorgabe bleibt erfüllt:", kimi[1].UserPrompt);
        Assert.Equal(["first", "style_not_used", "style_not_used"], (await host.IterationsAsync(run.Id)).Select(i => i.Decision));
        Assert.Equal(ScriptedReviewDefaults.ReviewedDraft, run.FinalText);
        Assert.Equal(1, run.DeliveredIteration);
        Assert.Equal((StylePassState.NotApplied, StylePassReasons.Rejected),
            (run.Report().Review!.Style.State, run.Report().Review!.Style.Reason));
        Assert.Contains(RunWarningCodes.StyleRejected, await host.WarningCodesAsync(run.Id));
    }

    [Fact]
    public async Task An_unchanged_answer_is_said_to_be_unchanged_and_needs_no_comparison()
    {
        await using var host = await StartAsync(postgres);
        AllMet(host);
        host.Script.SetResponder(ScriptedRole.StyleEditor, _ => Edited(ScriptedReviewDefaults.ReviewedDraft));

        var (_, run) = await host.OrderAsync(User);

        Assert.Empty(host.Llm.CallsFor(LlmRole.Fidelity));
        Assert.Equal(["first", "style_no_change"], (await host.IterationsAsync(run.Id)).Select(i => i.Decision));
        Assert.Equal((ScriptedReviewDefaults.ReviewedDraft, (int?)1), (run.FinalText, run.DeliveredIteration));
        Assert.Contains(OrderCheckLines.StyleUnchanged, (await host.ResultAsync(run.OrderId!.Value, User)).Checks!.Checked);
        Assert.DoesNotContain(await host.WarningCodesAsync(run.Id), w => w.StartsWith("style.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("requirement_broken")]
    public async Task What_the_comparison_finds_leads_to_a_second_attempt_that_can_succeed(string kind)
    {
        await using var host = await StartAsync(postgres);
        AllMet(host);
        host.Script.Enqueue(ScriptedRole.Fidelity, ScriptedAnswer.Content(kind == "changed"
            ? Difference(1, "changed", "It should be noted that the guided tour begins at the old lighthouse gate.",
                "The guided tour begins at the old lighthouse gate.")
            : Difference(0, "requirement_broken", criterion: "C1", missing: "the opening point")));

        var (_, run) = await host.OrderAsync(User);

        var kimi = host.Llm.CallsOn(HttpClientNames.LlmStyle);
        Assert.Equal(2, kimi.Count);
        Assert.Contains(kind == "changed" ? "- Im vorigen Durchgang verändert und jetzt beizubehalten:" : "- Diese Vorgabe bleibt erfüllt:",
            kimi[1].UserPrompt);
        Assert.Equal(2, host.Llm.CallsFor(LlmRole.Fidelity).Count);
        var style = run.Report().Review!.Style;
        Assert.Equal((StylePassState.Applied, 2), (style.State, style.Attempts));
        Assert.Contains(style.Violations, v => v.Attempt == 1);
        Assert.Equal((await host.IterationsAsync(run.Id)).Last().IterationNumber, run.DeliveredIteration);
    }

    [Fact]
    public async Task A_fact_passage_the_edit_removed_is_listed_as_removed_and_never_as_corrected()
    {
        await using var host = await StartAsync(postgres);
        const string claim = "Tickets are sold at the small desk next to the entrance.";
        host.Script.SetResponder(ScriptedRole.FactCheck, _ => ScriptedAnswer.Content(FactFindings((claim, "The request names no ticket desk."))));
        host.Script.SetResponder(ScriptedRole.StyleEditor, call => Edited(ScriptedReviewDefaults.Shorten(
            call.UserPrompt[(call.UserPrompt.LastIndexOf("<text>", StringComparison.Ordinal) + 6)..call.UserPrompt.LastIndexOf("</text>", StringComparison.Ordinal)]
                .Trim()).Replace(" " + claim, string.Empty, StringComparison.Ordinal)));

        var (_, run) = await host.OrderAsync(User);

        Assert.DoesNotContain(claim, run.FinalText);
        var report = run.Report();
        Assert.Equal(StylePassState.Applied, report.Review!.Style.State);
        Assert.Equal(claim, Assert.Single(report.Review.Style.FactsRemovedByEdit));
        Assert.Empty(report.FactCheck!.Open);
        Assert.DoesNotContain(report.FactCheck.Corrected, f => f.TextQuote == claim);
        Assert.DoesNotContain(report.Corrections ?? [], c => c.QuoteBefore == claim);
        Assert.Equal(report.Review.Style.State == StylePassState.Applied ? run.DeliveredIteration : null,
            (await host.IterationsAsync(run.Id)).Last().IterationNumber);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_plan_with_nothing_to_change_ends_the_rounds_without_a_writer_call(bool styleOn)
    {
        await using var host = await StartAsync(postgres, services => services.PostConfigure<StylePassOptions>(o =>
            o.Mode = styleOn ? StylePassMode.On : StylePassMode.Off));
        AllMet(host);
        host.Script.Enqueue(ScriptedRole.Writer, ScriptedAnswer.Content(ScriptedReviewDefaults.ReviewedDraft));
        host.Script.Enqueue(ScriptedRole.ReaderReview, ScriptedAnswer.Content(JsonSerializer.Serialize(new ReaderAnswer("partly", "Hm.",
            [new ProposedReaderFinding("gap", FirstSentence, null, "The opening days are not clear.", "Name them.", "high", null)], []))));
        host.Script.Enqueue(ScriptedRole.IterationAdvisor, ScriptedAnswer.Content(JsonSerializer.Serialize(
            new ProposedPlan("The opening days are named in the second line.", [], [], [], "same"))));

        var (_, run) = await host.OrderAsync(User);

        Assert.Single(host.WriterCalls());
        Assert.Single(host.Llm.CallsFor(LlmRole.IterationAdvisor));
        Assert.Equal(styleOn ? ["first", "style_applied"] : ["first", "unchanged"],
            (await host.IterationsAsync(run.Id)).Select(i => i.Decision));
        Assert.Equal((RunOutcome?)RunOutcome.Converged, run.Outcome);
        var review = run.Report().Review!;
        Assert.Equal(ReviewStopReason.Clean, review.Stop);
        var notFollowed = Assert.Single(review.NotFollowed);
        Assert.Equal("The opening days are named in the second line.", notFollowed.Reason);
        Assert.Equal(1, review.VersionsWritten);
    }

    [Fact]
    public async Task With_the_style_edit_switched_off_every_review_round_still_runs_and_the_report_says_it_was_switched_off()
    {
        await using var host = await StartAsync(postgres,
            services => services.PostConfigure<StylePassOptions>(o => o.Mode = StylePassMode.Off));

        var (_, run) = await host.OrderAsync(User);

        Assert.Empty(host.Llm.CallsOn(HttpClientNames.LlmStyle));
        Assert.Empty(host.Llm.CallsFor(LlmRole.Fidelity));
        Assert.Equal(2, host.WriterCalls().Count);
        Assert.Equal(2, host.Llm.CallsFor(LlmRole.RequirementsReview).Count);
        Assert.DoesNotContain("A copy edit follows", host.WriterCalls()[0].UserPrompt);
        Assert.Equal(["first", "accepted"], (await host.IterationsAsync(run.Id)).Select(i => i.Decision));
        Assert.Equal((RunStatus.Completed, (int?)2), (run.Status, run.DeliveredIteration));
        Assert.Equal((StylePassState.NotApplied, StylePassReasons.SwitchedOff),
            (run.Report().Review!.Style.State, run.Report().Review!.Style.Reason));
        Assert.DoesNotContain(await host.WarningCodesAsync(run.Id), w => w.StartsWith("style.", StringComparison.Ordinal));
        Assert.Contains(string.Format(OrderCheckLines.StyleNotUsedFormat, OrderCheckLines.StyleReasonSwitchedOff),
            (await host.ResultAsync(run.OrderId!.Value, User)).Checks!.Checked);
    }
}
